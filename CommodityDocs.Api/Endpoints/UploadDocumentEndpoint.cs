using CommodityDocs.Api.Services;
using FastEndpoints;

namespace CommodityDocs.Api.Endpoints;

public sealed record UploadDocumentResponse(Guid DocumentId, bool AlreadyIndexed, int? ChunkCount);

public class UploadDocumentEndpoint(IIngestionService ingestionService) : Ep.NoReq.Res<UploadDocumentResponse>
{
    private const long MaxUploadBytes = 20 * 1024 * 1024; // 20 MB

    public override void Configure()
    {
        Post("/api/documents");
        AllowAnonymous();
        AllowFileUploads();
        Summary(s => s.Summary = "Upload a new PDF document");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        if (Files.Count != 1)
        {
            ThrowError("One file must be uploaded.");
        }

        var file = Files[0];
        if (file.Length == 0 || file.Length > MaxUploadBytes)
        {
            AddError("File must not be empty and must be 20MB or smaller.");
        }

        if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            AddError("Only PDF files are supported.");
        }

        ThrowIfAnyErrors();

        await using var stream = file.OpenReadStream();
        var result = await ingestionService.IngestAsync(stream, file.FileName, ct);

        await Send.OkAsync(
            new UploadDocumentResponse(result.DocumentId, result.AlreadyIndexed, result.ChunkCount),
            ct
        );
    }
}