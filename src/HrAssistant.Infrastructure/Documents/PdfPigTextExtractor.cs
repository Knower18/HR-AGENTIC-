using HrAssistant.Application.Documents.Ports;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace HrAssistant.Infrastructure.Documents;

/// <summary>PDF → one <see cref="ExtractedPage"/> per page, using PdfPig's reading-order extractor.</summary>
public class PdfPigTextExtractor : ITextExtractor
{
    public bool Supports(string fileName, string? contentType) =>
        fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(contentType, "application/pdf", StringComparison.OrdinalIgnoreCase);

    public Task<ExtractedDocument> ExtractAsync(Stream content, string fileName, string? contentType, CancellationToken ct = default)
    {
        // PdfPig is synchronous and CPU-bound; it runs on the worker thread that called us.
        var pages = new List<ExtractedPage>();
        using var pdf = PdfDocument.Open(content);
        foreach (var page in pdf.GetPages())
        {
            ct.ThrowIfCancellationRequested();
            // addDoubleNewline separates paragraphs with a blank line, which the chunker uses as a boundary.
            var text = ContentOrderTextExtractor.GetText(page, addDoubleNewline: true);
            pages.Add(new ExtractedPage(page.Number, text));
        }

        return Task.FromResult(new ExtractedDocument(pages));
    }
}
