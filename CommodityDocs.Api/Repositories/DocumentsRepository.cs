using Dapper;
using Npgsql;
using Pgvector;

namespace CommodityDocs.Api.Repositories;

public interface IDocumentsRepository
{
    Task<Guid?> GetByHashAsync(string contentHash, CancellationToken ct);

    Task<IReadOnlyList<DocumentSummary>> GetAllAsync(CancellationToken ct);

    Task<Guid> InsertDocumentAsync(Document document, CancellationToken ct);
}

public sealed record DocumentSummary(Guid Id, string Title, DateTime CreatedAt, int ChunkCount);

public sealed record Document(string Title, string ContentHash, IReadOnlyList<DocumentChunk> Chunks);

public sealed record DocumentChunk(int Index, int PageNumber, string Content, Vector Embedding);

public sealed class DocumentsRepository(NpgsqlDataSource dataSource) : IDocumentsRepository
{
    public async Task<IReadOnlyList<DocumentSummary>> GetAllAsync(CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        var result = await conn.QueryAsync<DocumentSummary>(
            new CommandDefinition(@"
                SELECT d.id, d.title, d.created_at AS CreatedAt, COUNT(c.id)::int AS ChunkCount
                FROM   documents d
                 LEFT JOIN chunks c ON c.document_id = d.id
                GROUP BY d.id, d.title, d.created_at
                ORDER BY d.title
            ",
            cancellationToken: ct));

        return result.ToList();
    }

    public async Task<Guid?> GetByHashAsync(string contentHash, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);

        var result = await conn.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            @"
                SELECT d.id
                FROM   documents d
                WHERE  d.content_hash = @contentHash
            ",
            new
            {
                contentHash
            },
            cancellationToken: ct));

        return result;
    }

    public async Task<Guid> InsertDocumentAsync(Document document, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await conn.BeginTransactionAsync(ct);

        var documentId = Guid.NewGuid();

        // insert document
        await conn.ExecuteAsync(new CommandDefinition(
            @"
                INSERT INTO documents
                (id, title, content_hash)
                VALUES
                (@documentId, @Title, @ContentHash)
            ",
            new
            {
                documentId,
                document.Title,
                document.ContentHash,
            },
            transaction,
            cancellationToken: ct));

        // insert chunks
        await conn.ExecuteAsync(new CommandDefinition(
            @"
                INSERT INTO chunks
                (id, document_id, chunk_index, page_number, content, embedding)
                VALUES
                (@Id, @DocumentId, @ChunkIndex, @PageNumber, @Content, @Embedding)
            ",
            document.Chunks.Select(c => new
            {
                Id = Guid.NewGuid(),
                DocumentId = documentId,
                ChunkIndex = c.Index,
                c.PageNumber,
                c.Content,
                c.Embedding
            }),
            transaction,
            cancellationToken: ct));

        await transaction.CommitAsync(ct);

        return documentId;
    }
}