using FastEndpoints;

namespace CommodityDocs.Api.Endpoints;

public sealed record UploadDocumentResponse(Guid DocumentId, int ChunkCount, bool AlreadyIndexed);

public class UploadDocumentEndpoint : Ep.NoReq.Res<UploadDocumentResponse>
{
    private const long MaxUploadBytes = 20 * 1024 * 1024; // 20 MB

    public override void Configure()
    {
        Post("/api/documents");
        AllowAnonymous();
        AllowFileUploads();
        Summary(s => s.Summary = "Uploads a new document");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        if (Files.Count != 1)
        {
            ThrowError("One file must be updated.");
        }

        var file = Files[0];
        if (file.Length == 0 || file.Length > MaxUploadBytes)
        {
            AddError("File must be a PDF of up to 20MB.");
        }

        if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            AddError("Only pdfs are supported.");
        }

        ThrowIfAnyErrors();

        // TODO: implement ingestion functionality:
        // PDF -> text -> chunks -> embeddings -> database
        // if same file is uploaded before, return AlreadyIndexed = true
        await Send.OkAsync(new UploadDocumentResponse(Guid.Empty, 0, false), ct);
    }
}