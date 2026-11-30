using CommodityDocs.Api.Repositories;
using CommodityDocs.Api.Services;
using FluentAssertions;
using Microsoft.Extensions.AI;

namespace CommodityDocs.Tests.Services;

public class PromptBuilderTests
{
    private const string Question = "Why were Argentina corn exports revised?";

    private static readonly Chunk[] Chunks =
    [
        new(Guid.NewGuid(), Guid.NewGuid(), "Grain: World Markets and Trade - October 2026", 3,
            "Argentina corn exports are raised on strong demand from Asian buyers.", 0.82),
        new(Guid.NewGuid(), Guid.NewGuid(), "Grain: World Markets and Trade - October 2026", 7,
            "Global corn trade is forecast slightly higher for the marketing year.", 0.71),
    ];

    private static IReadOnlyList<ChatMessage> Build() => new PromptBuilder().Build(Question, Chunks);

    [Fact]
    public void Returns_SystemThenUser()
    {
        var messages = Build();

        messages.Should().HaveCount(2);
        messages[0].Role.Should().Be(ChatRole.System);
        messages[1].Role.Should().Be(ChatRole.User);
    }

    [Fact]
    public void SystemMessage_DoesNotContainUntrustedContent()
    {
        var systemMessage = Build()[0].Text;

        systemMessage.Should().NotContain(Question)
            .And.NotContainAny(Chunks.Select(c => c.Text));
    }

    [Fact]
    public void SystemMessage_IsNotEmpty()
    {
        var systemMessage = Build()[0].Text;

        systemMessage.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void UserMessage_ContainsEveryChunkWithItsSource()
    {
        var userMessage = Build()[1].Text;

        userMessage.Should().Contain("<context>")
            .And.Contain("[1]")
            .And.Contain("[2]")
            .And.Contain("</context>")
            .And.ContainAll(Chunks.Select(c => c.Text));
    }

    [Fact]
    public void UserMessage_EndsWithTheQuestion()
    {
        var userMessage = Build()[1].Text;

        userMessage.Should().Contain("<question>")
            .And.Contain(Question)
            .And.Contain("</question>");

        userMessage.IndexOf("<question>")
            .Should().BeGreaterThan(userMessage.IndexOf("<context>"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyQuestion_Throws(string question)
    {
        var act = () => new PromptBuilder().Build(question, Chunks);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void NoChunks_Throws()
    {
        var act = () => new PromptBuilder().Build(Question, []);

        act.Should().Throw<ArgumentException>();
    }
}