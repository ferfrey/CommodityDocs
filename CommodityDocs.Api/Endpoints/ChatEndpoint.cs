using CommodityDocs.Api.Services;
using FastEndpoints;
using Source = CommodityDocs.Api.Services.Source;

namespace CommodityDocs.Api.Endpoints;

public sealed record ChatRequest(string Question);
public sealed record ChatResponse(string Answer, IReadOnlyList<Source> Sources, bool Answered);

public class ChatEndpoint(IChatService chatService) : Ep.Req<ChatRequest>.Res<ChatResponse>
{
    public override void Configure()
    {
        Post("/api/chat");
        AllowAnonymous();
        Summary(s => s.Summary = "Ask the assistant a question about the indexed documents");
    }

    public override async Task HandleAsync(ChatRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Question) || req.Question.Length > 1000)
        {
            ThrowError("Questions must be between 1 and 1000 characters.");
        }

        // embed the question -> search -> threshold -> prompt -> model
        var result = await chatService.AskAsync(req.Question, ct);

        await Send.OkAsync(new ChatResponse(result.Answer, result.Sources, result.Answered), ct);
    }
}