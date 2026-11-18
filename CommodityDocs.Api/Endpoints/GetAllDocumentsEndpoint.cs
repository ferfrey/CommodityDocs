using FastEndpoints;

namespace CommodityDocs.Api.Endpoints;

public sealed record GetAllDocumentsResponse(DocumentDto[] Documents);
public sealed record DocumentDto(Guid Id, string Title, DateTime CreatedAt, int ChunkCount);

public class GetAllDocumentsEndpoint : Ep.NoReq.Res<GetAllDocumentsResponse>
{
    public override void Configure()
    {
        Get("/api/documents");
        AllowAnonymous();
        Summary(s => s.Summary = "Get all indexed documents");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        await Send.OkAsync(new GetAllDocumentsResponse([]), ct);
    }
}