using System.Collections.Concurrent;
using HrAssistant.Application.Documents.Ports;

namespace HrAssistant.Tests.Fakes;

/// <summary>
/// In-memory vector store with the SAME filter semantics as the Qdrant adapter: a hit must belong to one of the
/// authorised documents and, for non-HR roles, its allowedRoles payload must contain the caller's role.
/// Score = cosine similarity of the fake embeddings.
/// </summary>
public class FakeVectorStore : IVectorStore
{
    private readonly ConcurrentDictionary<Guid, VectorPoint> _points = new();

    public int Count => _points.Count;

    public Task EnsureCollectionAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task UpsertAsync(IReadOnlyList<VectorPoint> points, CancellationToken ct = default)
    {
        foreach (var point in points) _points[point.PointId] = point;
        return Task.CompletedTask;
    }

    /// <summary>When true, every search behaves like an unreachable Qdrant (scenario 10: vector store outage).</summary>
    public bool SimulateOutage { get; set; }

    public Task<IReadOnlyList<VectorHit>> SearchAsync(float[] vector, VectorSearchFilter filter, int topK, CancellationToken ct = default)
    {
        if (SimulateOutage)
            throw new HrAssistant.Domain.Exceptions.DependencyUnavailableException("Vector store", new InvalidOperationException("simulated outage"));

        var allowed = filter.DocumentIds.ToHashSet();
        var role = filter.Role.ToString();

        var hits = _points.Values
            .Where(p => allowed.Contains(p.DocumentId))
            .Where(p => !filter.RequiresRoleMatch || p.AllowedRoles.Contains(role, StringComparer.OrdinalIgnoreCase))
            .Select(p => new VectorHit(p.PointId, p.DocumentId, p.DocumentName, p.ChunkIndex, p.PageNumber, p.Text, Cosine(vector, p.Vector)))
            .Where(h => h.Score > 0)
            .OrderByDescending(h => h.Score)
            .Take(topK)
            .ToList();

        return Task.FromResult<IReadOnlyList<VectorHit>>(hits);
    }

    public Task DeleteByDocumentAsync(Guid documentId, CancellationToken ct = default)
    {
        foreach (var id in _points.Where(kv => kv.Value.DocumentId == documentId).Select(kv => kv.Key).ToList())
            _points.TryRemove(id, out _);
        return Task.CompletedTask;
    }

    public Task<bool> IsAvailableAsync(CancellationToken ct = default) => Task.FromResult(true);

    private static float Cosine(float[] a, float[] b)
    {
        float dot = 0, na = 0, nb = 0;
        for (var i = 0; i < a.Length && i < b.Length; i++)
        {
            dot += a[i] * b[i];
            na += a[i] * a[i];
            nb += b[i] * b[i];
        }
        return na == 0 || nb == 0 ? 0 : dot / MathF.Sqrt(na * nb);
    }
}
