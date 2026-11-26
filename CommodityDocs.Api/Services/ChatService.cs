using CommodityDocs.Api.Options;
using CommodityDocs.Api.Repositories;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Pgvector;

namespace CommodityDocs.Api.Services;

public interface IChatService
{
    Task<AskResult> AskAsync(string question, CancellationToken ct);
}

public sealed record AskResult(string Answer, IReadOnlyList<Source> Sources, bool Answered);
public sealed record Source(int Number, string DocumentTitle, int PageNumber, double Similarity);

/// <summary>
/// Orchestrates a question: first embed the question -> search -> threshold -> then prompt the model
/// </summary>
public sealed class ChatService(
    IEmbeddingGenerator<string, Embedding<float>> embeddings,
    IChunkRepository chunkRepository,
    IPromptBuilder promptBuilder,
    IOptions<RagOptions> options,
    IChatClient chatClient) : IChatService
{
    public async Task<AskResult> AskAsync(string question, CancellationToken ct)
    {
        var questionEmbeddings = await embeddings.GenerateVectorAsync(question, cancellationToken: ct);

        var candidates = await chunkRepository.SearchSimilarAsync(new Vector(questionEmbeddings), options.Value.TopK, ct);

        var relevant = candidates.Where(c => c.Similarity >= options.Value.MinSimilarity).ToList();
        if (relevant.Count == 0)
        {
            return new AskResult(PromptBuilder.NoInformationAnswer, [], false);
        }

        var chatMessages = promptBuilder.Build(question, relevant);
        var response = await chatClient.GetResponseAsync(
            chatMessages,
            new ChatOptions
            {
                Temperature = options.Value.Temperature,
                MaxOutputTokens = options.Value.MaxOutputTokens,
            }, ct);

        var sources = relevant
            .Select((c, i) => new Source(i + 1, c.DocumentTitle, c.PageNumber, Math.Round(c.Similarity, 3)))
            .ToArray();
        
        if (response.Text.Contains(PromptBuilder.NoInformationAnswer))
        {
            return new AskResult(PromptBuilder.NoInformationAnswer, [], false);
        }

        return new AskResult(response.Text, sources, true);
    }
}