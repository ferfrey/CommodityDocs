using CommodityDocs.Api.Errors;
using CommodityDocs.Api.Repositories;
using CommodityDocs.Api.Services;
using FluentAssertions;
using Microsoft.Extensions.AI;
using NSubstitute;
using System.Text;

namespace CommodityDocs.Tests.Services;

public class IngestionServiceTests
{
    private static readonly CancellationToken CancellationToken = TestContext.Current.CancellationToken;
    private static readonly string PdfFileName = "Grain - 2026 Q4.pdf";
    private static readonly byte[] PdfBytes = Encoding.ASCII.GetBytes("abc");
    private const string PdfHash = "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD";
    private readonly IDocumentsRepository _documentsRepository = Substitute.For<IDocumentsRepository>();
    private readonly IPdfTextExtractor _extractor = Substitute.For<IPdfTextExtractor>();
    private readonly ITextChunker _chunker = Substitute.For<ITextChunker>();

    private readonly IEmbeddingGenerator<string, Embedding<float>> _embeddings =
        Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();

    private readonly IngestionService _target;

    public IngestionServiceTests()
    {
        _embeddings
            .GenerateAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<EmbeddingGenerationOptions?>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var texts = ci.Arg<IEnumerable<string>>().ToList();

                return [.. texts.Select(t => new Embedding<float>(new[] { (float)t.Length }))];
            });

        _target = new IngestionService(
            _documentsRepository,
            _extractor,
            _chunker,
            _embeddings);
    }

    [Fact]
    public async Task AlreadyIndexedDocument_ReturnsExistingDocumentId_AndSkipsPipeline()
    {
        var storedDocumentId = Guid.NewGuid();
        _documentsRepository.GetByHashAsync(PdfHash, Arg.Any<CancellationToken>())
            .Returns(storedDocumentId);

        var result = await _target.IngestAsync(new MemoryStream(PdfBytes), PdfFileName, CancellationToken);

        result.DocumentId.Should().Be(storedDocumentId);
        result.AlreadyIndexed.Should().BeTrue();
        result.ChunkCount.Should().BeNull();
        _extractor.ReceivedCalls().Should().BeEmpty();
        _chunker.ReceivedCalls().Should().BeEmpty();
        _embeddings.ReceivedCalls().Should().BeEmpty();
        await _documentsRepository.DidNotReceiveWithAnyArgs().InsertDocumentAsync(default!, CancellationToken);
    }

    [Fact]
    public async Task PassesPdfBytes_ToExtractor()
    {
        GivenNoStoredDocument();
        GivenExtractedPageTexts([CreatePageText()]);
        GivenChunks([CreateChunk()]);

        await _target.IngestAsync(new MemoryStream(PdfBytes), PdfFileName, CancellationToken);

        _extractor.Received(1).Extract(Arg.Is<byte[]>(b => b.SequenceEqual(PdfBytes)));
    }

    [Fact]
    public async Task NoPagesInPdf_ThrowsUnprocessableDocumentException_AndSkipsChunks()
    {
        GivenNoStoredDocument();
        GivenExtractedPageTexts([]);

        var act = () => _target.IngestAsync(new MemoryStream(PdfBytes), PdfFileName, CancellationToken);

        await act.Should().ThrowAsync<UnprocessableDocumentException>();
        _chunker.ReceivedCalls().Should().BeEmpty();
        _embeddings.ReceivedCalls().Should().BeEmpty();
        await _documentsRepository.DidNotReceiveWithAnyArgs().InsertDocumentAsync(default!, CancellationToken);
    }

    [Fact]
    public async Task NoChunks_ThrowsUnprocessableDocumentException_AndSkipsEmbeddings()
    {
        GivenNoStoredDocument();
        GivenExtractedPageTexts([CreatePageText()]);
        GivenChunks([]);

        var act = () => _target.IngestAsync(new MemoryStream(PdfBytes), PdfFileName, CancellationToken);

        await act.Should().ThrowAsync<UnprocessableDocumentException>();
        _embeddings.ReceivedCalls().Should().BeEmpty();
        await _documentsRepository.DidNotReceiveWithAnyArgs().InsertDocumentAsync(default!, CancellationToken);
    }

    [Fact]
    public async Task NewDocument_InsertsDocument_AndReturnsChunksCount()
    {
        var insertedId = Guid.NewGuid();
        GivenNoStoredDocument();
        GivenExtractedPageTexts([CreatePageText()]);
        var chunk1 = CreateChunk(0, 1, "corn");
        var chunk2 = CreateChunk(1, 2, "wheat");
        GivenChunks([chunk1, chunk2]);
        Document? insertedDocument = null;
        _documentsRepository.InsertDocumentAsync(Arg.Do<Document>(d => insertedDocument = d), Arg.Any<CancellationToken>())
            .Returns(insertedId);

        var result = await _target.IngestAsync(new MemoryStream(PdfBytes), PdfFileName, CancellationToken);

        result.DocumentId.Should().Be(insertedId);
        result.AlreadyIndexed.Should().BeFalse();
        result.ChunkCount.Should().Be(2);
        insertedDocument.Should().NotBeNull();
        insertedDocument.Title.Should().Be(Path.GetFileNameWithoutExtension(PdfFileName));
        insertedDocument.Chunks.Should().HaveCount(2);
        insertedDocument.ContentHash.Should().Be(PdfHash);
        AssertDocumentChunk(insertedDocument.Chunks[0], chunk1);
        AssertDocumentChunk(insertedDocument.Chunks[1], chunk2);

        static void AssertDocumentChunk(DocumentChunk documentChunk, TextChunk chunk)
        {
            documentChunk.PageNumber.Should().Be(chunk.PageNumber);
            documentChunk.Index.Should().Be(chunk.Index);
            documentChunk.Content.Should().Be(chunk.Text);
            documentChunk.Embedding.Memory.ToArray()[0].Should().Be(chunk.Text.Length);
        }
    }

    [Theory]
    [InlineData("grain.pdf", "grain")]
    [InlineData("grain.v2.pdf", "grain.v2")]
    [InlineData("docs/grain.pdf", "grain")]
    public async Task Title_IsFileNameWithoutExtension(string fileName, string expectedTitle)
    {
        GivenNoStoredDocument();
        GivenExtractedPageTexts([CreatePageText()]);
        GivenChunks([CreateChunk()]);
        Document? insertedDocument = null;
        _documentsRepository.InsertDocumentAsync(Arg.Do<Document>(d => insertedDocument = d), Arg.Any<CancellationToken>())
            .Returns(Guid.NewGuid());

        await _target.IngestAsync(new MemoryStream(PdfBytes), fileName, CancellationToken);

        insertedDocument.Should().NotBeNull();
        insertedDocument.Title.Should().Be(expectedTitle);
    }

    [Fact]
    public async Task MoreThan64Chunks_EmbedsInBatches_KeepingOrder()
    {
        var chunkRange = Enumerable.Range(0, 65);
        var chunks = chunkRange
            .Select(i => CreateChunk(i, 1, new string('x', i + 1))) // each with a string with diff length
            .ToArray();
        GivenNoStoredDocument();
        GivenExtractedPageTexts([CreatePageText()]);
        GivenChunks(chunks);
        Document? insertedDocument = null;
        _documentsRepository.InsertDocumentAsync(Arg.Do<Document>(d => insertedDocument = d), Arg.Any<CancellationToken>())
            .Returns(Guid.NewGuid());

        await _target.IngestAsync(new MemoryStream(PdfBytes), PdfFileName, CancellationToken);

        insertedDocument.Should().NotBeNull();
        insertedDocument.Chunks.Select(c => c.Index).Should().Equal(chunkRange);
        insertedDocument.Chunks.Select(c => c.Embedding.Memory.ToArray()[0])
            .Should().Equal(Enumerable.Range(1, 65).Select(i => (float)i));
        var embeddingsReceivedCallsArg0 = _embeddings.ReceivedCalls()
            .Select(rc => rc.GetArguments()[0]);
        embeddingsReceivedCallsArg0.Select(rc => rc.As<IEnumerable<string>>().Count())
            .Should().BeEqualTo(64, 1);
    }

    [Fact]
    public async Task EmbeddingGeneratesLessEmbeddings_ThrowsInvalidOperationException()
    {
        GivenNoStoredDocument();
        GivenExtractedPageTexts([CreatePageText()]);
        GivenChunks([CreateChunk(), CreateChunk()]);
        float[] vectorOf1 = [1f];
        _embeddings
          .GenerateAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<EmbeddingGenerationOptions?>(), Arg.Any<CancellationToken>())
          .Returns([new Embedding<float>(vectorOf1)]);

        var act = () => _target.IngestAsync(new MemoryStream(PdfBytes), PdfFileName, CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>();
        await _documentsRepository.DidNotReceiveWithAnyArgs().InsertDocumentAsync(default!, CancellationToken);
    }

    [Fact]
    public async Task PropagatesCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;
        GivenNoStoredDocument();
        GivenExtractedPageTexts([CreatePageText()]);
        GivenChunks([CreateChunk()]);
        _documentsRepository.InsertDocumentAsync(Arg.Any<Document>(), Arg.Any<CancellationToken>())
            .Returns(Guid.NewGuid());

        await _target.IngestAsync(new MemoryStream(PdfBytes), PdfFileName, ct);

        await _documentsRepository.Received(1).GetByHashAsync(Arg.Any<string>(), ct);
        await _embeddings.Received(1).GenerateAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<EmbeddingGenerationOptions?>(), ct);
        await _documentsRepository.Received(1).InsertDocumentAsync(Arg.Any<Document>(), ct);
    }

    private void GivenNoStoredDocument() =>
        _documentsRepository.GetByHashAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((Guid?)null);

    private void GivenExtractedPageTexts(params PageText[] pageTexts) =>
        _extractor.Extract(Arg.Any<byte[]>()).Returns(pageTexts);

    private void GivenChunks(params TextChunk[] chunks) =>
        _chunker.Chunk(Arg.Any<IReadOnlyList<PageText>>()).Returns(chunks);

    private static PageText CreatePageText() => new(1, "corn wheat");

    private static TextChunk CreateChunk(int index = 0, int pageNumber = 1, string text = "corn") =>
        new(index, pageNumber, text);
}