namespace CommodityDocs.Api.Options;

public sealed class RagOptions
{
    public const string Key = "RAG";

    public int TopK { get; init; } = 5;

    public double MinSimilarity { get; init; } = 0.3;
}