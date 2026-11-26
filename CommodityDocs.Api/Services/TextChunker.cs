using CommodityDocs.Api.Options;
using Microsoft.Extensions.Options;
using System.Text.RegularExpressions;

namespace CommodityDocs.Api.Services;

public interface ITextChunker
{
    IReadOnlyList<TextChunk> Chunk(IReadOnlyList<PageText> pages);
}

public sealed record TextChunk(int Index, int PageNumber, string Text);

/// <summary>
/// Splits page text into chunks for embeddings.
/// </summary>
public sealed partial class TextChunker : ITextChunker
{
    private static readonly char[] Separators = [' ', '\n'];
    private readonly ChunkingOptions _options;

    public TextChunker(IOptions<ChunkingOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options.Value);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Value.MaxChars);
        ArgumentOutOfRangeException.ThrowIfNegative(options.Value.OverlapChars);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(options.Value.OverlapChars, options.Value.MaxChars);

        _options = options.Value;
    }

    public IReadOnlyList<TextChunk> Chunk(IReadOnlyList<PageText> pages)
    {
        var result = new List<TextChunk>();
        foreach (var pageText in pages)
        {
            var paragraphs = GetCleanedParagraphs(pageText.Text);
            var text = string.Join("\n", paragraphs);
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            var start = 0;

            while (start < text.Length)
            {
                var end = GetEnd(start, text);
                result.Add(new TextChunk(result.Count, pageText.PageNumber, text[start..end]));

                if (end == text.Length)
                {
                    break;
                }

                start = GetNextStart(start, end, text);
            }
        }

        return result;
    }

    private int GetEnd(int start, string text)
    {
        var end = Math.Min(text.Length, start + _options.MaxChars);
        if (end == text.Length)
        {
            return end;
        }

        // find separator from last char, backwards
        var separator = text.LastIndexOfAny(Separators, end, end - start);

        return separator > start ? separator : end;
    }

    private int GetNextStart(int start, int end, string text)
    {
        var nextStart = Math.Max(end - _options.OverlapChars, start + 1);
        if (Separators.Contains(text[nextStart - 1]))
        {
            // nextStart starts in a whole word
            return nextStart;
        }

        var separator = text.IndexOfAny(Separators, nextStart);
        if (separator == -1 || separator >= end)
        {
            // no whole word fits in the overlap
            return Separators.Contains(text[end]) ? end + 1 : end;
        }

        return separator + 1;
    }

    private static IEnumerable<string> GetCleanedParagraphs(string text) =>
        ParagraphRegex().Split(text)
                        .Select(p => HyphenatedNewLineRegex().Replace(p, "")) // "commo-\ndity" -> "commodity"
                        .Select(p => NewLineRegex().Replace(p, " ").Trim()) // "\n" -> " "
                        .Where(p => !string.IsNullOrWhiteSpace(p));

    [GeneratedRegex(@"\r?\n\r?\n")]
    private static partial Regex ParagraphRegex();

    [GeneratedRegex(@"\r?\n")]
    private static partial Regex NewLineRegex();

    [GeneratedRegex(@"-\r?\n")]
    private static partial Regex HyphenatedNewLineRegex();
}