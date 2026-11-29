using HrAssistant.Domain;

namespace HrAssistant.Application.Documents.Ports;

/// <summary>One embedded chunk plus the payload that lets the store filter by document and role.</summary>
public record VectorPoint(
    Guid PointId,
    float[] Vector,
    Guid DocumentId,
    string DocumentName,
    string Category,
    string Confidentiality,
    IReadOnlyList<string> AllowedRoles,
    int ChunkIndex,
    int? PageNumber,
    string Text);

/// <summary>
/// Retrieval filter evaluated INSIDE the vector store: only points of the given documents, and for non-HR
/// callers only points whose payload lists the caller's role. HR roles see every authorised document.
/// </summary>
public record VectorSearchFilter(IReadOnlyCollection<Guid> DocumentIds, Role Role)
{
    public bool RequiresRoleMatch => Role is not (Role.Admin or Role.HrManager);
}

public record VectorHit(
    Guid PointId,
    Guid DocumentId,
    string DocumentName,
    int ChunkIndex,
    int? PageNumber,
    string Text,
    float Score);

/// <summary>Port to the vector database. Implementations throw <c>DependencyUnavailableException("Vector store")</c> when unreachable.</summary>
public interface IVectorStore
{
    Task EnsureCollectionAsync(CancellationToken ct = default);

    Task UpsertAsync(IReadOnlyList<VectorPoint> points, CancellationToken ct = default);

    Task<IReadOnlyList<VectorHit>> SearchAsync(float[] vector, VectorSearchFilter filter, int topK, CancellationToken ct = default);

    Task DeleteByDocumentAsync(Guid documentId, CancellationToken ct = default);

    Task<bool> IsAvailableAsync(CancellationToken ct = default);
}
