namespace HrAssistant.Domain.Entities;

public class HrDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public DocumentCategory Category { get; set; } = DocumentCategory.Other;
    public ConfidentialityLevel ConfidentialityLevel { get; set; } = ConfidentialityLevel.Internal;

    /// <summary>Comma-separated list of <see cref="Role"/> names, e.g. "Admin,HrManager,Employee". Use the helpers below.</summary>
    public string AllowedRoles { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public string StoragePath { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public Guid UploadedByUserId { get; set; }
    public User? UploadedBy { get; set; }
    public DateTime UploadDate { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Pending;
    public int? PageCount { get; set; }
    public int ChunkCount { get; set; }
    public string? ErrorMessage { get; set; }

    public ICollection<DocumentChunk> Chunks { get; set; } = new List<DocumentChunk>();

    public IReadOnlyList<Role> GetAllowedRoles() =>
        AllowedRoles
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Enum.TryParse<Role>(s, ignoreCase: true, out var r) ? r : (Role?)null)
            .Where(r => r.HasValue)
            .Select(r => r!.Value)
            .Distinct()
            .ToList();

    public void SetAllowedRoles(IEnumerable<Role> roles) =>
        AllowedRoles = string.Join(",", roles.Distinct().OrderBy(r => r).Select(r => r.ToString()));

    /// <summary>Admin and HrManager can always access a document; Employees only when explicitly listed.</summary>
    public bool IsAccessibleBy(Role role) =>
        role is Role.Admin or Role.HrManager || GetAllowedRoles().Contains(role);
}
