using CommodityDocs.Api.Options;
using CommodityDocs.Api.Services;
using FluentAssertions;
using Microsoft.Extensions.Options;

namespace CommodityDocs.Tests.Services;

public class TextChunkerTests
{
    private static readonly IOptions<ChunkingOptions> ChunkingOptions =
        Options.Create(new ChunkingOptions { MaxChars = 200, OverlapChars = 40 });

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(100, -1)]
    [InlineData(100, 150)]
    public void Constructor_InvalidOptionsThrowsException(int maxChars, int overlapChars)
    {
        var options = Options.Create(new ChunkingOptions { MaxChars = maxChars, OverlapChars = overlapChars });

        var act = () => new TextChunker(options);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void EmptyInput_ReturnsNoChunks()
    {
        var chunks = CreateChunker().Chunk([]);

        chunks.Should().BeEmpty();
    }

    [Fact]
    public void EmptyAndWhitespacePages_ReturnNoChunks()
    {
        var chunks = CreateChunker()
            .Chunk([new PageText(1, ""), new PageText(2, "   \n\t  ")]);

        chunks.Should().BeEmpty();
    }

    [Fact]
    public void FirstChunk_UsesFirstPageWithText()
    {
        var chunks = CreateChunker()
            .Chunk([new PageText(1, "  "), new PageText(2, "corn wheat rice")]);

        chunks.Should().ContainSingle()
            .Which.PageNumber.Should().Be(2);
    }

    [Fact]
    public void LongText_EveryChunkRespectsMaxChars()
    {
        var chunks = CreateChunker()
            .Chunk([new PageText(1, GenerateWords(300))]);

        chunks.Should().HaveCountGreaterThan(1);
        chunks.Should().AllSatisfy(c => c.Text.Length.Should().BeLessThanOrEqualTo(ChunkingOptions.Value.MaxChars));
    }

    [Fact]
    public void LongText_NeverSplitsWords()
    {
        var input = GenerateWords(300);
        var inputWords = SplitWords(input).ToHashSet();

        var chunks = CreateChunker()
            .Chunk([new PageText(1, input)]);

        chunks.SelectMany(c => SplitWords(c.Text))
            .Should().OnlyContain(word => inputWords.Contains(word), "every chunk word must come from the input (no word may be split)");
    }

    [Fact]
    public void LongText_CoversEveryWord()
    {
        var input = GenerateWords(300);

        var chunks = CreateChunker()
            .Chunk([new PageText(1, input)]);

        var covered = chunks.SelectMany(c => SplitWords(c.Text));
        covered.Should().Contain(SplitWords(input));
    }

    [Fact]
    public void ConsecutiveChunks_Overlap()
    {
        var chunks = CreateChunker()
            .Chunk([new PageText(1, GenerateWords(300))]);

        for (int i = 1; i < chunks.Count; i++)
        {
            var firstWordOfCurrent = SplitWords(chunks[i].Text)[0];

            SplitWords(chunks[i - 1].Text).Should().Contain(
                firstWordOfCurrent,
                "chunk {0} should repeat text from the end of chunk {1}", i, i - 1);
        }
    }

    [Fact]
    public void Indexes_AreSequentialFromZero()
    {
        var chunks = CreateChunker()
            .Chunk([new PageText(1, GenerateWords(300))]);

        chunks.Select(c => c.Index).Should().Equal(Enumerable.Range(0, chunks.Count));
    }

    [Fact]
    public void ShortPage_ReturnsSingleChunkWithAllWords()
    {
        var text = "Argentina soybean exports are forecast higher.";

        var chunks = CreateChunker().Chunk([new PageText(1, text)]);

        var chunk = chunks.Should().ContainSingle().Which;
        chunk.Index.Should().Be(0);
        chunk.PageNumber.Should().Be(1);
        SplitWords(chunk.Text).Should().BeEqualTo(SplitWords(text));
    }

    [Fact]
    public void MultiplePages_PageNumbersAreValidAndNonDecreasing()
    {
        var pages = new[]
        {
            new PageText(1, GenerateWords(80, "a")),
            new PageText(2, GenerateWords(80, "b")),
            new PageText(3, GenerateWords(80, "c")),
        };

        var chunks = CreateChunker().Chunk(pages);

        chunks.Should().NotBeEmpty()
            .And
            .AllSatisfy(c => c.PageNumber.Should().BeInRange(1, 3));
        chunks.Select(c => c.PageNumber)
            .Should().BeInAscendingOrder();
        chunks.SelectMany(c => SplitWords(c.Text))
            .Should().Contain("c079");
    }

    // conversions tests
    [Fact]
    public void Paragraphs_JoinedWithNewLine()
    {
        var input = "p one\n\np two";
        var chunks = CreateChunker()
            .Chunk([new PageText(1, input)]);

        chunks.Should().ContainSingle()
            .Which.Text.Should().Be("p one\np two");
    }

    [Fact]
    public void NewLine_BecomesSpace()
    {
        var input = "corn\nwheat";
        var chunks = CreateChunker()
            .Chunk([new PageText(1, input)]);

        chunks.Should().ContainSingle()
            .Which.Text.Should().Be("corn wheat");
    }

    [Fact]
    public void HypenatedLineBreaks_AreJoined()
    {
        var input = "commo-\ndity";
        var chunks = CreateChunker()
            .Chunk([new PageText(1, input)]);

        chunks.Should().ContainSingle()
            .Which.Text.Should().Be("commodity");
    }

    [Fact]
    public void CrlfParagrapsh_AreSplit()
    {
        var input = "p1\r\n\r\np2";
        var chunks = CreateChunker()
            .Chunk([new PageText(1, input)]);

        chunks.Should().ContainSingle()
            .Which.Text.Should().Be("p1\np2");
    }

    private static TextChunker CreateChunker() => new(ChunkingOptions);

    private static string GenerateWords(int count, string prefix = "w") =>
        string.Join(' ', Enumerable.Range(0, count).Select(i => $"{prefix}{i:D3}"));

    private static string[] SplitWords(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}