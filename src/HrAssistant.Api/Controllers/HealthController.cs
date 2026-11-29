using HrAssistant.Application.Common.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrAssistant.Api.Controllers;

[ApiController]
[Route("api/health")]
public class HealthController : ControllerBase
{
    private const string DatabaseCheck = "database";

    private readonly IEnumerable<IHealthContributor> _contributors;

    public HealthController(IEnumerable<IHealthContributor> contributors) => _contributors = contributors;

    public record HealthEntry(string Status, string Description);
    public record HealthResponse(string Status, Dictionary<string, HealthEntry> Checks);

    /// <summary>
    /// Aggregates every registered IHealthContributor. The database is required: when it is down the overall
    /// status is Unhealthy and the response is 503. A failing AI/vector-store check only degrades the status
    /// (200 Degraded) because the traditional HR features keep working without them.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<HealthResponse>> Get(CancellationToken ct)
    {
        var checks = new Dictionary<string, HealthEntry>();
        var overall = HealthState.Healthy;

        foreach (var contributor in _contributors)
        {
            var result = await contributor.CheckAsync(ct);
            checks[contributor.Name] = new HealthEntry(result.Status.ToString(), result.Description);

            var isRequired = contributor.Name == DatabaseCheck;
            if (result.Status == HealthState.Unhealthy && isRequired)
                overall = HealthState.Unhealthy;
            else if (result.Status is HealthState.Unhealthy or HealthState.Degraded && overall != HealthState.Unhealthy)
                overall = HealthState.Degraded;
            // Unknown never changes the overall status.
        }

        var response = new HealthResponse(overall.ToString(), checks);
        return overall == HealthState.Unhealthy
            ? StatusCode(StatusCodes.Status503ServiceUnavailable, response)
            : Ok(response);
    }
}
