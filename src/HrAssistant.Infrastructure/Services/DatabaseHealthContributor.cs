using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Infrastructure.Persistence;

namespace HrAssistant.Infrastructure.Services;

public class DatabaseHealthContributor : IHealthContributor
{
    private readonly AppDbContext _db;

    public DatabaseHealthContributor(AppDbContext db) => _db = db;

    public string Name => "database";

    public async Task<HealthCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _db.Database.CanConnectAsync(cancellationToken)
                ? new HealthCheckResult(HealthState.Healthy, "SQL Server reachable")
                : new HealthCheckResult(HealthState.Unhealthy, "Cannot connect to SQL Server");
        }
        catch (Exception ex)
        {
            return new HealthCheckResult(HealthState.Unhealthy, ex.Message);
        }
    }
}
