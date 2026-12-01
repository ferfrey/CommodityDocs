using CommodityDocs.Api.Errors;
using CommodityDocs.Api.Repositories;
using Microsoft.Extensions.AI;
using Pgvector;
using System.Security.Cryptography;

namespace CommodityDocs.Api.Services;

public interface IIngestionService
{
    Task<IngestionResult> IngestAsync(Stream pdf, string fileName, CancellationToken ct);
}

public sealed record IngestionResult(Guid DocumentId, bool AlreadyIndexed, int? ChunkCount = null);

/// <summary>
/// Orchestrate ingestion: PDF -> text -> chunks -> embeddings -> database
/// </summary>
public sealed class IngestionService(
    IDocumentsRepository documentsRepository,
    IPdfTextExtractor extractor,
    ITextChunker chunker,
    IEmbeddingGenerator<string, Embedding<float>> embeddings) : IIngestionService
{
    private const int EmbeddingBatchSize = 64;

    public async Task<IngestionResult> IngestAsync(Stream pdf, string fileName, CancellationToken ct)
    {
        // read pdf bytes
        using var ms = new MemoryStream();
        await pdf.CopyToAsync(ms, ct);
        var pdfBytes = ms.ToArray();

        // convert to hash, verify is not already ingested, return AlreadyIndexed = true if so
        var contentHash = Convert.ToHexString(SHA256.HashData(pdfBytes));
        var documentId = await documentsRepository.GetByHashAsync(contentHash, ct);
        if (documentId is not null)
        {
            return new IngestionResult(documentId.Value, true);
        }

        // extract text from pdf
        var pageTexts = extractor.Extract(pdfBytes);
        if (pageTexts.Count == 0)
        {
            throw new UnprocessableDocumentException("No extractable text has been found.");
        }

        var chunks = chunker.Chunk(pageTexts);
        if (chunks.Count == 0)
        {
            throw new UnprocessableDocumentException("No extractable text has been found.");
        }

        var documentChunks = new List<DocumentChunk>();
        foreach (var batch in chunks.Chunk(EmbeddingBatchSize))
        {
            var generated = await embeddings.GenerateAsync(batch.Select(b => b.Text), cancellationToken: ct);
            if (generated.Count != batch.Length)
            {
                throw new InvalidOperationException($"Expected {batch.Length} embeddings but got {generated.Count}.");
            }

            documentChunks.AddRange(
                batch.Zip(
                    generated,
                    (chunk, e) => new DocumentChunk(chunk.Index, chunk.PageNumber, chunk.Text, new Vector(e.Vector)))
            );
        }

        var title = Path.GetFileNameWithoutExtension(fileName);
        var document = new Document(title, contentHash, documentChunks);
        var id = await documentsRepository.InsertDocumentAsync(document, ct);

        return new IngestionResult(id, false, chunks.Count);
    }
}