namespace HrAssistant.Application.Common.Interfaces;

public enum HealthState { Healthy, Degraded, Unhealthy, Unknown }

public record HealthCheckResult(HealthState Status, string Description);

/// <summary>
/// One entry in GET /api/health "checks". Infrastructure registers a contributor per dependency
/// (database now; qdrant and openai in later phases).
/// </summary>
public interface IHealthContributor
{
    /// <summary>Key in the health response, e.g. "database", "qdrant", "openai".</summary>
    string Name { get; }
    Task<HealthCheckResult> CheckAsync(CancellationToken cancellationToken = default);
}
