namespace HrAssistant.Application.Documents.Ports;

/// <summary>One page of extracted text. <see cref="PageNumber"/> is null when the format has no page concept (DOCX without page breaks).</summary>
public record ExtractedPage(int? PageNumber, string Text);

public record ExtractedDocument(IReadOnlyList<ExtractedPage> Pages)
{
    /// <summary>Number of pages when every page is numbered; otherwise null (unknown).</summary>
    public int? PageCount => Pages.Count > 0 && Pages.All(p => p.PageNumber.HasValue) ? Pages.Count : null;
}

/// <summary>Turns an uploaded file (PDF / DOCX / TXT) into page-level text.</summary>
public interface ITextExtractor
{
    bool Supports(string fileName, string? contentType);

    Task<ExtractedDocument> ExtractAsync(Stream content, string fileName, string? contentType, CancellationToken ct = default);
}
