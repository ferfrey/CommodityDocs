using FastEndpoints;

namespace CommodityDocs.Api.Endpoints;

public sealed record ChatRequest(string Question);
public sealed record ChatResponse(string Answer, IReadOnlyList<Source> Sources, bool Answered);
public sealed record Source(int Id, string DocumentTitle, int PageNumber, double Similarity);

public class ChatEndpoint : Ep.Req<ChatRequest>.Res<ChatResponse>
{
    public override void Configure()
    {
        Post("/api/chat");
        AllowAnonymous();
        Summary(s => s.Summary = "Ask the assistant a question about the indexed documents");
    }

    public override async Task HandleAsync(ChatRequest req, CancellationToken ct)
    {
        // TODO: implement AI answers to questions about the documents:
        // embed the question -> search -> threshold -> prompt -> model
        await Send.OkAsync(new ChatResponse("", [], true), ct);
    }
}