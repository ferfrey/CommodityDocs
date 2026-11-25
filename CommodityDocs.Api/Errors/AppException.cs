namespace CommodityDocs.Api.Errors;

/// <summary>
/// Base type for application exceptions.
/// </summary>
public abstract class AppException(string message, int statusCode, string title)
    : Exception(message)
{
    public string Title { get; } = title;
    public int StatusCode { get; } = statusCode;
}

public sealed class NotFoundException(string message)
    : AppException(message, StatusCodes.Status404NotFound, "Not Found");

public sealed class UnprocessableDocumentException(string message)
    : AppException(message, StatusCodes.Status422UnprocessableEntity, "Unprocessable document");