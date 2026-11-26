using CommodityDocs.Api.Repositories;
using FastEndpoints;

namespace CommodityDocs.Api.Endpoints;

public sealed record GetAllDocumentsResponse(IReadOnlyList<DocumentSummary> Documents);

public class GetAllDocumentsEndpoint(IDocumentsRepository documentsRepository) : Ep.NoReq.Res<GetAllDocumentsResponse>
{
    public override void Configure()
    {
        Get("/api/documents");
        AllowAnonymous();
        Summary(s => s.Summary = "Get all indexed documents");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var documents = await documentsRepository.GetAllAsync(ct);

        await Send.OkAsync(new GetAllDocumentsResponse(documents), ct);
    }
}