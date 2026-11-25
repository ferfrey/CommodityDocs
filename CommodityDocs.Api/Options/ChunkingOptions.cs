namespace CommodityDocs.Api.Options;

public sealed class ChunkingOptions
{
    public const string Key = "Chunking";

    public int MaxChars { get; init; } = 1500;

    public int OverlapChars { get; init; } = 200;
}