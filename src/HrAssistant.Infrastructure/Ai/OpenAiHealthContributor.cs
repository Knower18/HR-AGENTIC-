using System.ClientModel;
using HrAssistant.Application.Common.Interfaces;

namespace HrAssistant.Infrastructure.Ai;

/// <summary>
/// Verifies the key is configured and that the embedding model is visible via GET /v1/models/{model}
/// (no tokens consumed). The result is cached for 60 seconds so health polling cannot hammer OpenAI.
/// </summary>
public class OpenAiHealthContributor : IHealthContributor
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(60);

    private readonly OpenAiClientProvider _provider;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private HealthCheckResult? _cached;
    private DateTime _cachedAt;

    public OpenAiHealthContributor(OpenAiClientProvider provider) => _provider = provider;

    public string Name => "openai";

    public async Task<HealthCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        if (!_provider.Options.IsConfigured)
            return new HealthCheckResult(HealthState.Unhealthy, "OPENAI_API_KEY is not configured");

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_cached is not null && DateTime.UtcNow - _cachedAt < CacheDuration)
                return _cached;

            _cached = await ProbeAsync(cancellationToken);
            _cachedAt = DateTime.UtcNow;
            return _cached;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<HealthCheckResult> ProbeAsync(CancellationToken ct)
    {
        var model = _provider.Options.EmbeddingModel;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));

            var result = await _provider.Client.GetOpenAIModelClient().GetModelAsync(model, timeout.Token);
            return new HealthCheckResult(HealthState.Healthy, $"OpenAI reachable; model '{result.Value.Id}' available");
        }
        catch (ClientResultException ex)
        {
            return new HealthCheckResult(HealthState.Unhealthy, $"OpenAI returned HTTP {ex.Status}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return new HealthCheckResult(HealthState.Unhealthy, $"OpenAI unreachable: {ex.GetType().Name}");
        }
    }
}
