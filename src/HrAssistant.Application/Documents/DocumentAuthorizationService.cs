using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Domain;
using HrAssistant.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HrAssistant.Application.Documents;

/// <summary>
/// Decides which documents the caller may read. The result is computed in SQL BEFORE any vector search
/// and used to constrain the search; the LLM never participates in this decision.
/// </summary>
public class DocumentAuthorizationService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public DocumentAuthorizationService(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    /// <summary>Ids of Ready documents the caller may read: HR roles → all; Employee → AllowedRoles contains "Employee".</summary>
    public async Task<IReadOnlySet<Guid>> GetAuthorizedDocumentIdsAsync(CancellationToken ct = default)
    {
        var role = _currentUser.Role;
        var query = _db.HrDocuments.AsNoTracking().Where(d => d.Status == DocumentStatus.Ready);

        if (!_currentUser.IsHr)
        {
            // Cheap SQL pre-filter on the comma list ("Admin,HrManager,Employee" LIKE '%Employee%'), ...
            var roleName = role.ToString();
            query = query.Where(d => d.AllowedRoles.Contains(roleName));
        }

        var documents = await query.ToListAsync(ct);

        // ... then the exact domain rule in memory (handles partial matches and the HR override).
        return documents.Where(d => d.IsAccessibleBy(role)).Select(d => d.Id).ToHashSet();
    }

    /// <summary>True when the caller may read the given document (regardless of its ingestion status).</summary>
    public bool CanAccess(HrDocument document) => _currentUser.IsHr || document.IsAccessibleBy(_currentUser.Role);

    public async Task<bool> CanAccessAsync(Guid documentId, CancellationToken ct = default)
    {
        var document = await _db.HrDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentId, ct);
        return document is not null && CanAccess(document);
    }
}
