namespace CommodityDocs.Api.Options;

public sealed class RagOptions
{
    public const string Key = "RAG";

    public int TopK { get; init; } = 5;

    public double MinSimilarity { get; init; } = 0.3;

    public float Temperature { get; init; } = 0.2f;
 
    public int MaxOutputTokens { get; init; } = 800;
}