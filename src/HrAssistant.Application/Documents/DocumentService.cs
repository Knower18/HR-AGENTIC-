using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Common.Validation;
using HrAssistant.Application.Documents.Ports;
using HrAssistant.Domain;
using HrAssistant.Domain.Entities;
using HrAssistant.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HrAssistant.Application.Documents;

/// <summary>
/// HR document use cases. Authorization lives here (not in controllers) so REST and AI tools share it:
/// writes need an HR role, reads are limited to documents whose AllowedRoles include the caller's role.
/// </summary>
public class DocumentService
{
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".txt"] = "text/plain",
    };

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly DocumentAuthorizationService _authorization;
    private readonly IDocumentStorage _storage;
    private readonly IVectorStore _vectorStore;
    private readonly IDocumentIngestionQueue _queue;
    private readonly IDateTimeProvider _clock;
    private readonly StorageOptions _options;

    public DocumentService(
        IAppDbContext db,
        ICurrentUser currentUser,
        DocumentAuthorizationService authorization,
        IDocumentStorage storage,
        IVectorStore vectorStore,
        IDocumentIngestionQueue queue,
        IDateTimeProvider clock,
        IOptions<StorageOptions> options)
    {
        _db = db;
        _currentUser = currentUser;
        _authorization = authorization;
        _storage = storage;
        _vectorStore = vectorStore;
        _queue = queue;
        _clock = clock;
        _options = options.Value;
    }

    // ---------- Queries ----------

    /// <summary>HR sees every document (any status); employees only Ready documents they are allowed to read.</summary>
    public async Task<List<HrDocumentDto>> ListAsync(CancellationToken ct = default)
    {
        var documents = await _db.HrDocuments
            .Include(d => d.UploadedBy).ThenInclude(u => u!.Employee)
            .AsNoTracking()
            .OrderBy(d => d.Name)
            .ToListAsync(ct);

        if (!_currentUser.IsHr)
        {
            documents = documents
                .Where(d => d.Status == DocumentStatus.Ready && _authorization.CanAccess(d))
                .ToList();
        }

        return documents.Select(HrDocumentDto.FromEntity).ToList();
    }

    public async Task<HrDocumentDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var document = await LoadAsync(id, track: false, ct);
        EnsureCanRead(document);
        return HrDocumentDto.FromEntity(document);
    }

    public async Task<DocumentDownload> DownloadAsync(Guid id, CancellationToken ct = default)
    {
        var document = await LoadAsync(id, track: false, ct);
        EnsureCanRead(document);
        return new DocumentDownload(_storage.OpenRead(document.StoragePath), document.ContentType, document.FileName);
    }

    public async Task<List<DocumentChunkDto>> GetChunksAsync(Guid id, CancellationToken ct = default)
    {
        RequireHr();
        _ = await LoadAsync(id, track: false, ct);

        return await _db.DocumentChunks.AsNoTracking()
            .Where(c => c.DocumentId == id)
            .OrderBy(c => c.ChunkIndex)
            .Select(c => new DocumentChunkDto(c.ChunkIndex, c.PageNumber, c.Text))
            .ToListAsync(ct);
    }

    // ---------- Commands (HrOnly) ----------

    /// <summary>Stores the file, creates the Pending row and hands it to the background ingestion worker.</summary>
    public async Task<HrDocumentDto> UploadAsync(UploadDocumentRequest request, UploadedFile? file, CancellationToken ct = default)
    {
        RequireHr();

        var roles = ParseRoles(request.AllowedRoles);
        var extension = Path.GetExtension(file?.FileName ?? string.Empty);
        var maxBytes = _options.MaxUploadMb * 1024L * 1024L;

        new Validator()
            .RequireNotEmpty("name", request.Name)
            .Require("category", request.Category.HasValue, "category is required.")
            .Require("confidentialityLevel", request.ConfidentialityLevel.HasValue, "confidentialityLevel is required.")
            .Require("allowedRoles", roles.Count > 0, "allowedRoles must contain at least one valid role (Admin, HrManager, Employee).")
            .Require("file", file is not null && file.SizeBytes > 0, "file is required.")
            .Require("file", file is null || ContentTypes.ContainsKey(extension), "file must be a .pdf, .docx or .txt document.")
            .Require("file", file is null || file.SizeBytes <= maxBytes, $"file must be at most {_options.MaxUploadMb} MB.")
            .ThrowIfInvalid();

        var document = new HrDocument
        {
            Name = request.Name!.Trim(),
            Category = request.Category!.Value,
            ConfidentialityLevel = request.ConfidentialityLevel!.Value,
            FileName = Path.GetFileName(file!.FileName),
            ContentType = ContentTypes[extension],
            SizeBytes = file.SizeBytes,
            UploadedByUserId = _currentUser.UserId,
            UploadDate = _clock.UtcNow,
            Status = DocumentStatus.Pending
        };
        document.SetAllowedRoles(roles);

        await using (var content = file.OpenRead())
        {
            document.StoragePath = await _storage.SaveAsync(content, $"documents/{document.Id}{extension.ToLowerInvariant()}", ct);
        }

        _db.HrDocuments.Add(document);
        await _db.SaveChangesAsync(ct);

        // Build the response BEFORE enqueuing: the background worker may otherwise finish ingestion (fast with
        // small files) between the enqueue and the reload, and the 202 would report "Ready" instead of "Pending".
        var dto = HrDocumentDto.FromEntity(await LoadAsync(document.Id, track: false, ct));
        _queue.Enqueue(document.Id);
        return dto;
    }

    public async Task ReindexAsync(Guid id, CancellationToken ct = default)
    {
        RequireHr();

        var document = await LoadAsync(id, track: true, ct);
        document.Status = DocumentStatus.Pending;
        document.ErrorMessage = null;
        await _db.SaveChangesAsync(ct);

        _queue.Enqueue(document.Id);
    }

    /// <summary>Removes vectors, chunk rows (cascade), the stored file and the document row.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        RequireHr();

        var document = await LoadAsync(id, track: true, ct);

        await _vectorStore.DeleteByDocumentAsync(document.Id, ct);
        _db.HrDocuments.Remove(document);
        await _db.SaveChangesAsync(ct);
        _storage.Delete(document.StoragePath);
    }

    // ---------- Helpers ----------

    /// <summary>Accepts repeated values and/or comma lists; unknown names are ignored.</summary>
    internal static List<Role> ParseRoles(IEnumerable<string>? values) =>
        (values ?? [])
            .SelectMany(v => (v ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(s => Enum.TryParse<Role>(s, ignoreCase: true, out var r) ? r : (Role?)null)
            .Where(r => r.HasValue)
            .Select(r => r!.Value)
            .Distinct()
            .ToList();

    private void RequireHr()
    {
        if (!_currentUser.IsHr) throw new ForbiddenException("This action requires the HR Manager or Admin role.");
    }

    private void EnsureCanRead(HrDocument document)
    {
        if (!_authorization.CanAccess(document))
            throw new ForbiddenException("You are not allowed to access this document.");
    }

    private async Task<HrDocument> LoadAsync(Guid id, bool track, CancellationToken ct)
    {
        var query = _db.HrDocuments.Include(d => d.UploadedBy).ThenInclude(u => u!.Employee);
        var document = track
            ? await query.FirstOrDefaultAsync(d => d.Id == id, ct)
            : await query.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct);
        return document ?? throw new NotFoundException("Document", id);
    }
}
