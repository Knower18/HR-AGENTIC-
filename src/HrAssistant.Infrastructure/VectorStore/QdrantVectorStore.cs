using Grpc.Core;
using HrAssistant.Application.Documents.Ports;
using HrAssistant.Domain;
using HrAssistant.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Qdrant.Client;
using Qdrant.Client.Grpc;

namespace HrAssistant.Infrastructure.VectorStore;

/// <summary>
/// Qdrant adapter. Payload keys: documentId, documentName, category, confidentiality, allowedRoles[], chunkIndex,
/// page (-1 when unknown), text. Keyword indexes on documentId and allowedRoles make the authorization filter cheap.
/// </summary>
public class QdrantVectorStore : IVectorStore
{
    private const string DocumentIdKey = "documentId";
    private const string DocumentNameKey = "documentName";
    private const string CategoryKey = "category";
    private const string ConfidentialityKey = "confidentiality";
    private const string AllowedRolesKey = "allowedRoles";
    private const string ChunkIndexKey = "chunkIndex";
    private const string PageKey = "page";
    private const string TextKey = "text";
    private const int UnknownPage = -1;

    private readonly QdrantClient _client;
    private readonly QdrantOptions _options;
    private readonly ILogger<QdrantVectorStore> _logger;
    private readonly SemaphoreSlim _collectionGate = new(1, 1);
    private bool _collectionReady;

    public QdrantVectorStore(QdrantClient client, IOptions<QdrantOptions> options, ILogger<QdrantVectorStore> logger)
    {
        _client = client;
        _options = options.Value;
        _logger = logger;
    }

    public async Task EnsureCollectionAsync(CancellationToken ct = default)
    {
        if (_collectionReady) return;

        await _collectionGate.WaitAsync(ct);
        try
        {
            if (_collectionReady) return;

            await Guard(async () =>
            {
                if (!await _client.CollectionExistsAsync(_options.Collection, ct))
                {
                    await _client.CreateCollectionAsync(
                        _options.Collection,
                        new VectorParams { Size = (ulong)_options.VectorSize, Distance = Distance.Cosine },
                        cancellationToken: ct);
                    _logger.LogInformation("Created Qdrant collection {Collection} ({Size} dims, cosine)", _options.Collection, _options.VectorSize);
                }

                // Idempotent: Qdrant accepts re-creating an existing index.
                await _client.CreatePayloadIndexAsync(_options.Collection, DocumentIdKey, PayloadSchemaType.Keyword, cancellationToken: ct);
                await _client.CreatePayloadIndexAsync(_options.Collection, AllowedRolesKey, PayloadSchemaType.Keyword, cancellationToken: ct);
                return true;
            });

            _collectionReady = true;
        }
        finally
        {
            _collectionGate.Release();
        }
    }

    public Task UpsertAsync(IReadOnlyList<VectorPoint> points, CancellationToken ct = default)
    {
        if (points.Count == 0) return Task.CompletedTask;

        var structs = points.Select(p =>
        {
            var point = new PointStruct { Id = p.PointId, Vectors = p.Vector };
            point.Payload[DocumentIdKey] = p.DocumentId.ToString();
            point.Payload[DocumentNameKey] = p.DocumentName;
            point.Payload[CategoryKey] = p.Category;
            point.Payload[ConfidentialityKey] = p.Confidentiality;
            point.Payload[AllowedRolesKey] = p.AllowedRoles.ToArray();
            point.Payload[ChunkIndexKey] = (long)p.ChunkIndex;
            point.Payload[PageKey] = (long)(p.PageNumber ?? UnknownPage);
            point.Payload[TextKey] = p.Text;
            return point;
        }).ToList();

        return Guard(() => _client.UpsertAsync(_options.Collection, structs, wait: true, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<VectorHit>> SearchAsync(float[] vector, VectorSearchFilter filter, int topK, CancellationToken ct = default)
    {
        if (filter.DocumentIds.Count == 0) return [];

        // must: documentId ∈ authorised ids; and for non-HR callers: allowedRoles ∋ role.
        var qdrantFilter = new Filter
        {
            Must = { Conditions.Match(DocumentIdKey, filter.DocumentIds.Select(id => id.ToString()).ToList()) }
        };
        if (filter.RequiresRoleMatch)
            qdrantFilter.Must.Add(Conditions.Match(AllowedRolesKey, new List<string> { filter.Role.ToString() }));

        try
        {
            var results = await _client.QueryAsync(
                _options.Collection,
                query: vector,
                filter: qdrantFilter,
                limit: (ulong)Math.Max(1, topK),
                payloadSelector: true,
                cancellationToken: ct);

            return results.Select(ToHit).ToList();
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            // Nothing ingested yet: the collection does not exist.
            return [];
        }
        catch (RpcException ex)
        {
            throw Unavailable(ex);
        }
    }

    public Task DeleteByDocumentAsync(Guid documentId, CancellationToken ct = default) =>
        Guard(async () =>
        {
            if (!await _client.CollectionExistsAsync(_options.Collection, ct)) return true;
            await _client.DeleteAsync(_options.Collection, new Filter { Must = { Conditions.MatchKeyword(DocumentIdKey, documentId.ToString()) } }, wait: true, cancellationToken: ct);
            return true;
        });

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            await _client.HealthAsync(ct);
            return true;
        }
        catch (RpcException)
        {
            return false;
        }
    }

    private static VectorHit ToHit(ScoredPoint point)
    {
        var payload = point.Payload;
        var page = payload.TryGetValue(PageKey, out var pageValue) ? (int)pageValue.IntegerValue : UnknownPage;

        return new VectorHit(
            PointId: Guid.TryParse(point.Id.Uuid, out var id) ? id : Guid.Empty,
            DocumentId: Guid.Parse(payload[DocumentIdKey].StringValue),
            DocumentName: payload.TryGetValue(DocumentNameKey, out var name) ? name.StringValue : string.Empty,
            ChunkIndex: payload.TryGetValue(ChunkIndexKey, out var index) ? (int)index.IntegerValue : 0,
            PageNumber: page == UnknownPage ? null : page,
            Text: payload.TryGetValue(TextKey, out var text) ? text.StringValue : string.Empty,
            Score: point.Score);
    }

    private static async Task<T> Guard<T>(Func<Task<T>> call)
    {
        try { return await call(); }
        catch (RpcException ex) { throw Unavailable(ex); }
    }

    private async Task Guard(Func<Task> call)
    {
        try { await call(); }
        catch (RpcException ex) { throw Unavailable(ex); }
    }

    private static DependencyUnavailableException Unavailable(RpcException ex) =>
        new("Vector store", new InvalidOperationException($"Qdrant gRPC error {ex.StatusCode}: {ex.Status.Detail}"));
}
