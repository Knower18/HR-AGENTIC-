using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using HrAssistant.Application.Documents.Ports;

namespace HrAssistant.Infrastructure.Documents;

/// <summary>
/// DOCX → paragraphs joined by blank lines. Explicit page breaks (w:br type="page") and Word's rendered page
/// breaks (w:lastRenderedPageBreak) split pages; a document without either becomes a single page with no number.
/// </summary>
public class OpenXmlTextExtractor : ITextExtractor
{
    private const string DocxContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    public bool Supports(string fileName, string? contentType) =>
        fileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(contentType, DocxContentType, StringComparison.OrdinalIgnoreCase);

    public Task<ExtractedDocument> ExtractAsync(Stream content, string fileName, string? contentType, CancellationToken ct = default)
    {
        using var document = WordprocessingDocument.Open(content, isEditable: false);
        var body = document.MainDocumentPart?.Document?.Body
            ?? throw new InvalidOperationException("The DOCX file has no document body.");

        var pages = new List<StringBuilder> { new() };

        foreach (var paragraph in body.Descendants<Paragraph>())
        {
            ct.ThrowIfCancellationRequested();

            var line = new StringBuilder();
            foreach (var element in paragraph.Descendants())
            {
                switch (element)
                {
                    case Text text:
                        line.Append(text.Text);
                        break;
                    case TabChar:
                        line.Append('\t');
                        break;
                    case Break br when br.Type?.Value == BreakValues.Page:
                    case LastRenderedPageBreak:
                        AppendParagraph(pages[^1], line);
                        pages.Add(new StringBuilder());
                        break;
                    case Break:
                        line.Append('\n');
                        break;
                }
            }

            AppendParagraph(pages[^1], line);
        }

        var nonEmpty = pages.Select(p => p.ToString().Trim()).Where(t => t.Length > 0).ToList();
        var result = nonEmpty.Count <= 1
            ? [new ExtractedPage(null, nonEmpty.FirstOrDefault() ?? string.Empty)]
            : nonEmpty.Select((text, i) => new ExtractedPage(i + 1, text)).ToList();

        return Task.FromResult(new ExtractedDocument(result));
    }

    private static void AppendParagraph(StringBuilder page, StringBuilder line)
    {
        if (line.Length == 0) return;
        page.Append(line).Append("\n\n");
        line.Clear();
    }
}
