using CommodityDocs.Api.Options;
using CommodityDocs.Api.Repositories;
using CommodityDocs.Api.Services;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using NSubstitute;
using Pgvector;

namespace CommodityDocs.Tests.Services;

public class ChatServiceTests
{
    private static readonly ReadOnlyMemory<float> QuestionVector = new[] { 0.1f, 0.2f, 0.3f };
    private static readonly CancellationToken CancellationToken = CancellationToken.None;
    private static readonly string Question = "What's the wheat forecast for 2025/26?";

    private readonly IEmbeddingGenerator<string, Embedding<float>> _embeddings =
        Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();

    private readonly IChunkRepository _chunkRepository = Substitute.For<IChunkRepository>();
    private readonly IPromptBuilder _promptBuilder = Substitute.For<IPromptBuilder>();
    private readonly IChatClient _chatClient = Substitute.For<IChatClient>();
    private readonly IReadOnlyList<ChatMessage> _messages = [new(ChatRole.User, "prompt")];
    private readonly ChatService _chatService;

    private readonly RagOptions _ragOptions = new()
    {
        TopK = 5,
        MinSimilarity = 0.3,
        Temperature = 0.2f,
        MaxOutputTokens = 800,
    };

    public ChatServiceTests()
    {
        _embeddings.GenerateAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<EmbeddingGenerationOptions?>(), Arg.Any<CancellationToken>())
            .Returns(new GeneratedEmbeddings<Embedding<float>>([new Embedding<float>(QuestionVector)]));

        _promptBuilder.Build(Arg.Any<string>(), Arg.Any<IReadOnlyList<Chunk>>())
            .Returns(_messages);

        _chatService = new ChatService(_embeddings, _chunkRepository, _promptBuilder, Options.Create(_ragOptions), _chatClient);
    }

    [Fact]
    public async Task NoRelevantQuestion_ReturnsNoInformation_AndDoesNotCallModel()
    {
        var irrelevantChunk = CreateChunk(0.1);
        GivenChunks(irrelevantChunk);

        var result = await _chatService.AskAsync(Question, CancellationToken);

        result.Answer.Should().Be(PromptBuilder.NoInformationAnswer);
        result.Sources.Should().BeEmpty();
        result.Answered.Should().BeFalse();

        _promptBuilder.ReceivedCalls().Should().BeEmpty();
        _chatClient.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Search_WithQuestionVectorAndTopK()
    {
        var irrelevantChunk = CreateChunk(0.1);
        GivenChunks(irrelevantChunk);

        await _chatService.AskAsync(Question, CancellationToken);

        await _chunkRepository.Received(1).SearchSimilarAsync(
            Arg.Is<Vector>(v => v.Memory.ToArray().SequenceEqual(QuestionVector.ToArray())),
            _ragOptions.TopK,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RelevantChunks_ArePassedToPromptBuilder()
    {
        var irrelevantChunk = CreateChunk(0.1);
        var relevantChunk1 = CreateChunk(0.3);
        var relevantChunk2 = CreateChunk(0.4);
        GivenChunks(irrelevantChunk, relevantChunk1, relevantChunk2);
        GivenModelAnswer();

        await _chatService.AskAsync(Question, CancellationToken);

        _promptBuilder.Received(1).Build(
            Question,
            Arg.Is<IReadOnlyList<Chunk>>(chunk => chunk.Count == 2 &&
                chunk.Contains(relevantChunk1) && chunk.Contains(relevantChunk2)));
    }

    [Fact]
    public async Task CallsModel_WithBuiltMessages_AndOptions()
    {
        GivenChunks(CreateChunk(similarity: 0.8));
        GivenModelAnswer();

        await _chatService.AskAsync(Question, CancellationToken);

        await _chatClient.Received(1).GetResponseAsync(
            _messages,
            Arg.Is<ChatOptions>(co => co.Temperature == _ragOptions.Temperature && co.MaxOutputTokens == _ragOptions.MaxOutputTokens),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ModelAnswersWithNoInformation_ReturnsNotAnswered_WithNoSources()
    {
        GivenChunks(CreateChunk(similarity: 0.8));
        GivenModelAnswer(PromptBuilder.NoInformationAnswer);

        var result = await _chatService.AskAsync(Question, CancellationToken);

        result.Answered.Should().BeFalse();
        result.Sources.Should().BeEmpty();
    }

    [Fact]
    public async Task ReturnsAnswer_WithNumberedSources()
    {
        var modelAnswer = "Wheat exports are going up [1][2].";
        var documentTitle = "Grain Exports";
        var chunk1 = CreateChunk(0.81234, documentTitle, 3);
        var chunk2 = CreateChunk(0.5, documentTitle, 7);
        GivenChunks(chunk1, chunk2);
        GivenModelAnswer(modelAnswer);

        var result = await _chatService.AskAsync(Question, CancellationToken);

        result.Answer.Should().Be(modelAnswer);
        result.Sources.Should().BeEqualTo(
            new Source(1, chunk1.DocumentTitle, chunk1.PageNumber, Math.Round(chunk1.Similarity, 3)),
            new Source(2, chunk2.DocumentTitle, chunk2.PageNumber, Math.Round(chunk2.Similarity, 3)));
        result.Answered.Should().BeTrue();
    }

    [Fact]
    public async Task PropagatesCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;
        GivenChunks(CreateChunk(0.4));
        GivenModelAnswer();

        await _chatService.AskAsync(Question, ct);

        await _embeddings.Received(1).GenerateAsync(
            Arg.Any<IEnumerable<string>>(),
            Arg.Any<EmbeddingGenerationOptions>(),
            ct);
        await _chunkRepository.Received(1).SearchSimilarAsync(
            Arg.Any<Vector>(),
            Arg.Any<int>(),
            ct);
        await _chatClient.Received(1).GetResponseAsync(
            Arg.Any<IEnumerable<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            ct);
    }

    private void GivenChunks(params Chunk[] chunks) =>
        _chunkRepository.SearchSimilarAsync(Arg.Any<Vector>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
           .Returns(chunks);

    private void GivenModelAnswer(string answer = "Answer") =>
        _chatClient.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions>(), Arg.Any<CancellationToken>())
        .Returns(new ChatResponse([new ChatMessage(ChatRole.Assistant, answer)]));

    private static Chunk CreateChunk(double similarity, string title = "Grain", int page = 1) =>
        new(Guid.NewGuid(), Guid.NewGuid(), title, page, "text", similarity);
}