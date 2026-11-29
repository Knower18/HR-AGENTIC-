using HrAssistant.Application.Common.Models;
using HrAssistant.Application.Leave;
using HrAssistant.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrAssistant.Api.Controllers;

/// <summary>
/// Leave requests. The HrOnly policy gives fast 403s on the review/list-all endpoints; LeaveService re-checks the
/// role and enforces "own requests only" for employees, so AI tools calling the service get identical rules.
/// </summary>
[ApiController]
[Route("api/leave-requests")]
public class LeaveRequestsController : ControllerBase
{
    private readonly LeaveService _leave;

    public LeaveRequestsController(LeaveService leave) => _leave = leave;

    /// <summary>My leave requests, newest first.</summary>
    [HttpGet]
    [ProducesResponseType<List<LeaveRequestDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<LeaveRequestDto>>> ListMine(CancellationToken ct) =>
        Ok(await _leave.ListMineAsync(ct));

    [HttpGet("balance")]
    [ProducesResponseType<LeaveBalanceDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<LeaveBalanceDto>> Balance(CancellationToken ct) =>
        Ok(await _leave.GetBalanceAsync(ct));

    [HttpPost]
    [ProducesResponseType<LeaveRequestDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<LeaveRequestDto>> Create([FromBody] CreateLeaveRequest request, CancellationToken ct)
    {
        var created = await _leave.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Own request or HR; anyone else gets 404.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<LeaveRequestDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LeaveRequestDto>> GetById(Guid id, CancellationToken ct) =>
        Ok(await _leave.GetAsync(id, ct));

    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType<LeaveRequestDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LeaveRequestDto>> Cancel(Guid id, CancellationToken ct) =>
        Ok(await _leave.CancelAsync(id, ct));

    [HttpGet("all")]
    [Authorize(Policy = AuthPolicies.HrOnly)]
    [ProducesResponseType<PagedResult<LeaveRequestDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<LeaveRequestDto>>> ListAll(
        [FromQuery] LeaveStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await _leave.ListAllAsync(status, page, pageSize, ct));

    [HttpPost("{id:guid}/approve")]
    [Authorize(Policy = AuthPolicies.HrOnly)]
    [ProducesResponseType<LeaveRequestDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<LeaveRequestDto>> Approve(Guid id, [FromBody] ReviewLeaveRequest? review, CancellationToken ct) =>
        Ok(await _leave.ApproveAsync(id, review, ct));

    [HttpPost("{id:guid}/reject")]
    [Authorize(Policy = AuthPolicies.HrOnly)]
    [ProducesResponseType<LeaveRequestDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LeaveRequestDto>> Reject(Guid id, [FromBody] ReviewLeaveRequest? review, CancellationToken ct) =>
        Ok(await _leave.RejectAsync(id, review, ct));

    /// <summary>Audit trail (Created / Approved / Rejected / Cancelled). Owner or HR.</summary>
    [HttpGet("{id:guid}/audit")]
    [ProducesResponseType<List<LeaveAuditDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<LeaveAuditDto>>> Audit(Guid id, CancellationToken ct) =>
        Ok(await _leave.GetAuditAsync(id, ct));
}
