using HrAssistant.Application.Common.Interfaces;

namespace HrAssistant.Tests.Fakes;

public class FakeHealthContributor : IHealthContributor
{
    public FakeHealthContributor(string name) => Name = name;

    public string Name { get; }

    public Task<HealthCheckResult> CheckAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new HealthCheckResult(HealthState.Healthy, "fake (integration tests)"));
}
