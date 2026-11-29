using HrAssistant.Application.Common.Models;
using HrAssistant.Application.Employees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrAssistant.Api.Controllers;

/// <summary>
/// Role policies on the write/list endpoints give fast 403s; the service re-checks everything
/// (including the "own record only" rule) so AI tools get identical enforcement.
/// </summary>
[ApiController]
[Route("api/employees")]
public class EmployeesController : ControllerBase
{
    private readonly EmployeeService _employees;

    public EmployeesController(EmployeeService employees) => _employees = employees;

    [HttpGet]
    [Authorize(Policy = AuthPolicies.HrOnly)]
    [ProducesResponseType<PagedResult<EmployeeDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<EmployeeDto>>> List(
        [FromQuery] string? search, [FromQuery] string? department,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await _employees.ListAsync(search, department, page, pageSize, ct));

    [HttpGet("me")]
    [ProducesResponseType<EmployeeDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<EmployeeDto>> Me(CancellationToken ct) =>
        Ok(await _employees.GetMyProfileAsync(ct));

    [HttpGet("departments")]
    [ProducesResponseType<List<string>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<string>>> Departments(CancellationToken ct) =>
        Ok(await _employees.GetDepartmentsAsync(ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<EmployeeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EmployeeDto>> GetById(Guid id, CancellationToken ct) =>
        Ok(await _employees.GetByIdAsync(id, ct));

    [HttpPost]
    [Authorize(Policy = AuthPolicies.HrOnly)]
    [ProducesResponseType<EmployeeDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<EmployeeDto>> Create([FromBody] CreateEmployeeRequest request, CancellationToken ct)
    {
        var created = await _employees.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AuthPolicies.HrOnly)]
    [ProducesResponseType<EmployeeDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<EmployeeDto>> Update(Guid id, [FromBody] UpdateEmployeeRequest request, CancellationToken ct) =>
        Ok(await _employees.UpdateAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = AuthPolicies.HrOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await _employees.DeleteAsync(id, ct);
        return NoContent();
    }
}
