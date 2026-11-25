using CommodityDocs.Api.Errors;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace CommodityDocs.Api.Services;

public interface IPdfTextExtractor
{
    IReadOnlyList<PageText> Extract(byte[] pdf);
}

public sealed record PageText(int PageNumber, string Text);

/// <summary>
/// Extract text per page from a PDF.
/// In the future, this can be improved by:
/// - removing header/footer
/// - extracting charts/tables data
/// </summary>
public sealed class PdfPigTextExtractor : IPdfTextExtractor
{
    public IReadOnlyList<PageText> Extract(byte[] pdf)
    {
        PdfDocument document;
        try
        {
            document = PdfDocument.Open(pdf);
        }
        catch (PdfDocumentFormatException ex)
        {
            throw new UnprocessableDocumentException($"The file is not a valid PDF: {ex.Message}");
        }

        using (document)
        {
            var result = new List<PageText>(document.NumberOfPages);

            foreach (var page in document.GetPages())
            {
                var text = ContentOrderTextExtractor.GetText(page, true);
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                result.Add(new PageText(page.Number, text));
            }

            return result;
        }
    }
}