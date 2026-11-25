namespace CommodityDocs.Api.Options;

public sealed class AiOptions
{
    public const string Key = "AI";

    public string Endpoint { get; init; } = "";

    public string ApiKey { get; init; } = "";

    public string ChatDeployment { get; init; } = "gpt-4.1-mini";

    public string EmbeddingDeployment { get; init; } = "text-embedding-3-small";
}