using System.Text;
using System.Text.RegularExpressions;
using HrAssistant.Application.Documents.Ports;

namespace HrAssistant.Infrastructure.Documents;

/// <summary>TXT → pages split on "--- Page N ---" marker lines when present, otherwise one unnumbered page.</summary>
public partial class PlainTextExtractor : ITextExtractor
{
    [GeneratedRegex(@"^[ \t]*--- Page (\d+) ---[ \t]*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex PageMarker();

    public bool Supports(string fileName, string? contentType) =>
        fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(contentType, "text/plain", StringComparison.OrdinalIgnoreCase);

    public async Task<ExtractedDocument> ExtractAsync(Stream content, string fileName, string? contentType, CancellationToken ct = default)
    {
        using var reader = new StreamReader(content, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var text = (await reader.ReadToEndAsync(ct)).Replace("\r\n", "\n");

        var markers = PageMarker().Matches(text);
        if (markers.Count == 0)
            return new ExtractedDocument([new ExtractedPage(null, text.Trim())]);

        var pages = new List<ExtractedPage>();
        var head = text[..markers[0].Index].Trim();
        if (head.Length > 0)
            pages.Add(new ExtractedPage(1, head));

        for (var i = 0; i < markers.Count; i++)
        {
            var start = markers[i].Index + markers[i].Length;
            var end = i + 1 < markers.Count ? markers[i + 1].Index : text.Length;
            var body = text[start..end].Trim();
            if (body.Length > 0)
                pages.Add(new ExtractedPage(int.Parse(markers[i].Groups[1].Value), body));
        }

        return new ExtractedDocument(pages);
    }
}
