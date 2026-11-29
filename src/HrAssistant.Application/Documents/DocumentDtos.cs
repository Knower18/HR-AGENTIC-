using HrAssistant.Domain;
using HrAssistant.Domain.Entities;

namespace HrAssistant.Application.Documents;

public record HrDocumentDto(
    Guid Id,
    string Name,
    DocumentCategory Category,
    ConfidentialityLevel ConfidentialityLevel,
    IReadOnlyList<Role> AllowedRoles,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTime UploadDate,
    string UploadedBy,
    DocumentStatus Status,
    int? PageCount,
    int ChunkCount,
    string? ErrorMessage)
{
    public static HrDocumentDto FromEntity(HrDocument d) => new(
        d.Id,
        d.Name,
        d.Category,
        d.ConfidentialityLevel,
        d.GetAllowedRoles(),
        d.FileName,
        d.ContentType,
        d.SizeBytes,
        d.UploadDate,
        d.UploadedBy?.Employee?.FullName ?? d.UploadedBy?.Email ?? string.Empty,
        d.Status,
        d.PageCount,
        d.ChunkCount,
        d.ErrorMessage);
}

/// <summary>Multipart form fields of POST /api/documents (the file itself is passed separately).</summary>
public class UploadDocumentRequest
{
    public string? Name { get; set; }
    public DocumentCategory? Category { get; set; }
    public ConfidentialityLevel? ConfidentialityLevel { get; set; }
    /// <summary>Repeatable form field or a single comma-separated value ("Admin,HrManager,Employee").</summary>
    public List<string> AllowedRoles { get; set; } = [];
}

/// <summary>The uploaded file as seen by the service (keeps the Application layer free of IFormFile).</summary>
public record UploadedFile(string FileName, long SizeBytes, Func<Stream> OpenRead);

public record DocumentChunkDto(int ChunkIndex, int? PageNumber, string Text);

public record DocumentDownload(Stream Content, string ContentType, string FileName);
