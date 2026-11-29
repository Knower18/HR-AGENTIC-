using HrAssistant.Application.Common.Models;
using HrAssistant.Application.Dashboard;
using Microsoft.AspNetCore.Mvc;

namespace HrAssistant.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
public class DashboardController : ControllerBase
{
    private readonly DashboardService _dashboard;

    public DashboardController(DashboardService dashboard) => _dashboard = dashboard;

    /// <summary>Role-aware summary: HR roles get company-wide counters, employees get their own.</summary>
    [HttpGet("summary")]
    [ProducesResponseType<DashboardSummaryDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DashboardSummaryDto>> Summary(CancellationToken ct) =>
        Ok(await _dashboard.GetSummaryAsync(ct));
}
