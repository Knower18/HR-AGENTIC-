using System.Text.Json;
using HrAssistant.Application.Employees;
using HrAssistant.Application.Leave;
using HrAssistant.Domain.Exceptions;

namespace HrAssistant.Application.Assistant.Tools;

/// <summary>Own profile, or (HR only) another employee's by code. RBAC is enforced by EmployeeService, not here.</summary>
public sealed class GetEmployeeProfileTool : IAgentTool
{
    private readonly EmployeeService _employees;

    public GetEmployeeProfileTool(EmployeeService employees) => _employees = employees;

    public string Name => "get_employee_profile";
    public string Description => "Returns an employee profile: code, name, department, job title, joining date, leave balances and confidential compensation (salary band 1-5 and monthly salary in NWD). HR roles may pass an employeeCode (e.g. EMP-1001) or null for themselves; employees can only view their own profile and are refused for anyone else. Use this for questions like 'what is Sara Ahmed's salary' (find her code with search_employees first if needed).";
    public bool IsConsequential => false;

    public string ParametersSchema => """
        {
          "type": "object",
          "properties": {
            "employeeCode": { "type": ["string", "null"], "description": "Employee code such as EMP-1002, or null for the signed-in user's own profile." }
          },
          "required": ["employeeCode"],
          "additionalProperties": false
        }
        """;

    public async Task<ToolResult> ExecuteAsync(JsonElement args, AgentContext ctx, CancellationToken ct)
    {
        var code = ToolJson.GetString(args, "employeeCode");
        try
        {
            var profile = string.IsNullOrWhiteSpace(code)
                ? await _employees.GetMyProfileAsync(ct)
                : await _employees.GetByCodeAsync(code, ct);

            return ToolResult.Ok(new
            {
                profile.EmployeeCode,
                profile.FullName,
                profile.Email,
                profile.Department,
                profile.JobTitle,
                profile.JoiningDate,
                profile.EmploymentStatus,
                profile.AnnualLeaveBalance,
                profile.SickLeaveBalance,
                // Confidential compensation: EmployeeService only returns another person's record to HR roles.
                profile.SalaryBand,
                profile.MonthlySalary,
                salaryCurrency = "NWD per month"
            });
        }
        catch (ForbiddenException)
        {
            return ToolResult.Error("not_authorized", "You can only view your own profile.");
        }
    }
}

public sealed class GetLeaveBalanceTool : IAgentTool
{
    private readonly LeaveService _leave;

    public GetLeaveBalanceTool(LeaveService leave) => _leave = leave;

    public string Name => "get_leave_balance";
    public string Description => "Returns the signed-in user's REMAINING annual and sick leave balances in days, plus the annual days already reserved by pending requests. This is the current balance, not the policy entitlement: for questions about how many days employees are entitled to, use search_hr_policies.";
    public bool IsConsequential => false;
    public string ParametersSchema => ToolJson.NoParameters;

    public async Task<ToolResult> ExecuteAsync(JsonElement args, AgentContext ctx, CancellationToken ct)
    {
        var balance = await _leave.GetBalanceAsync(ct);
        return ToolResult.Ok(new
        {
            balance.EmployeeCode,
            balance.FullName,
            balance.AnnualLeaveBalance,
            balance.SickLeaveBalance,
            balance.PendingAnnualDays,
            availableAnnualDays = balance.AnnualLeaveBalance - balance.PendingAnnualDays
        });
    }
}
