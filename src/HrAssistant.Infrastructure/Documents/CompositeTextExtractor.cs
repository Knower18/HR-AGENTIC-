using HrAssistant.Application.Documents.Ports;

namespace HrAssistant.Infrastructure.Documents;

/// <summary>Picks the first extractor that supports the file's extension / content type.</summary>
public class CompositeTextExtractor : ITextExtractor
{
    private readonly IReadOnlyList<ITextExtractor> _extractors;

    public CompositeTextExtractor(IReadOnlyList<ITextExtractor> extractors) => _extractors = extractors;

    public static CompositeTextExtractor CreateDefault() =>
        new([new PdfPigTextExtractor(), new OpenXmlTextExtractor(), new PlainTextExtractor()]);

    public bool Supports(string fileName, string? contentType) => _extractors.Any(e => e.Supports(fileName, contentType));

    public Task<ExtractedDocument> ExtractAsync(Stream content, string fileName, string? contentType, CancellationToken ct = default)
    {
        var extractor = _extractors.FirstOrDefault(e => e.Supports(fileName, contentType))
            ?? throw new NotSupportedException($"No text extractor supports '{fileName}' ({contentType}). Supported: .pdf, .docx, .txt.");

        return extractor.ExtractAsync(content, fileName, contentType, ct);
    }
}
