using HrAssistant.Application.Common.Interfaces;
using Microsoft.Extensions.Options;
using Qdrant.Client;

namespace HrAssistant.Infrastructure.VectorStore;

public class QdrantHealthContributor : IHealthContributor
{
    private readonly QdrantClient _client;
    private readonly QdrantOptions _options;

    public QdrantHealthContributor(QdrantClient client, IOptions<QdrantOptions> options)
    {
        _client = client;
        _options = options.Value;
    }

    public string Name => "qdrant";

    public async Task<HealthCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));

            var reply = await _client.HealthAsync(timeout.Token);
            var collections = await _client.ListCollectionsAsync(timeout.Token);
            var hasCollection = collections.Contains(_options.Collection);

            return new HealthCheckResult(HealthState.Healthy,
                $"Qdrant {reply.Version} at {_options.Host}:{_options.GrpcPort}; collection '{_options.Collection}' {(hasCollection ? "present" : "not created yet")}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new HealthCheckResult(HealthState.Unhealthy, $"Qdrant unreachable at {_options.Host}:{_options.GrpcPort} ({ex.GetType().Name})");
        }
    }
}
