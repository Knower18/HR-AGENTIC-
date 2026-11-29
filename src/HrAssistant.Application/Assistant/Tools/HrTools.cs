using System.Text.Json;
using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Dashboard;
using HrAssistant.Application.Employees;
using HrAssistant.Application.Leave;
using HrAssistant.Domain;
using HrAssistant.Domain.Exceptions;

namespace HrAssistant.Application.Assistant.Tools;

/// <summary>
/// HR-manager tools. Authorization is NOT decided here: every call goes through the same application services the
/// REST controllers use, which throw ForbiddenException for non-HR callers; the agent relays that as "not_authorized".
/// </summary>
public sealed class SearchEmployeesTool : IAgentTool
{
    private const int MaxResults = 25;
    private readonly EmployeeService _employees;

    public SearchEmployeesTool(EmployeeService employees) => _employees = employees;

    public string Name => "search_employees";
    public string Description => "HR roles only: lists employees (code, name, email, department, job title, status, leave balances, confidential salary band and monthly salary in NWD) with the total headcount. Use it for 'how many employees do we have', 'who works in Finance', 'find Omar' or 'what is Omar's salary'. Optional free-text search (name/email/code) and department filter. Employees are not allowed to use it.";
    public bool IsConsequential => false;

    public string ParametersSchema => """
        {
          "type": "object",
          "properties": {
            "search": { "type": ["string", "null"], "description": "Free text matched against name, email or employee code; null for all employees." },
            "department": { "type": ["string", "null"], "description": "Exact department name such as Engineering, Finance, HR, Sales, Operations; null for all." }
          },
          "required": ["search", "department"],
          "additionalProperties": false
        }
        """;

    public async Task<ToolResult> ExecuteAsync(JsonElement args, AgentContext ctx, CancellationToken ct)
    {
        try
        {
            var page = await _employees.ListAsync(ToolJson.GetString(args, "search"), ToolJson.GetString(args, "department"), 1, MaxResults, ct);
            return ToolResult.Ok(new
            {
                totalEmployees = page.Total,
                returned = page.Items.Count,
                salaryCurrency = "NWD per month",
                employees = page.Items.Select(e => new
                {
                    e.EmployeeCode, e.FullName, e.Email, e.Department, e.JobTitle, e.EmploymentStatus, e.JoiningDate,
                    e.AnnualLeaveBalance, e.SickLeaveBalance, e.SalaryBand, e.MonthlySalary
                })
            });
        }
        catch (ForbiddenException)
        {
            return ToolResult.Error("not_authorized", "Only HR Managers and Administrators can search the employee directory.");
        }
    }
}

public sealed class ListPendingLeaveRequestsTool : IAgentTool
{
    private const int MaxResults = 25;
    private readonly LeaveService _leave;

    public ListPendingLeaveRequestsTool(LeaveService leave) => _leave = leave;

    public string Name => "list_leave_requests_for_review";
    public string Description => "HR roles only: lists leave requests across all employees, by status (Pending by default), with employee name/code, dates, days and reason. Use it for 'which requests are waiting for approval' or 'who is on leave'. It cannot approve or reject anything; approvals happen in the Leave approvals page.";
    public bool IsConsequential => false;

    public string ParametersSchema => """
        {
          "type": "object",
          "properties": {
            "status": { "type": ["string", "null"], "enum": ["Pending", "Approved", "Rejected", "Cancelled", null], "description": "Status filter; null means Pending." }
          },
          "required": ["status"],
          "additionalProperties": false
        }
        """;

    public async Task<ToolResult> ExecuteAsync(JsonElement args, AgentContext ctx, CancellationToken ct)
    {
        var statusText = ToolJson.GetString(args, "status");
        var status = Enum.TryParse<LeaveStatus>(statusText, ignoreCase: true, out var parsed) ? parsed : LeaveStatus.Pending;
        try
        {
            var page = await _leave.ListAllAsync(status, 1, MaxResults, ct);
            return ToolResult.Ok(new
            {
                status = status.ToString(),
                total = page.Total,
                requests = page.Items.Select(r => new
                {
                    r.Id, r.EmployeeCode, r.EmployeeName, r.LeaveType, r.StartDate, r.EndDate, r.DaysRequested, r.Reason, r.Status, r.CreatedAt
                })
            });
        }
        catch (ForbiddenException)
        {
            return ToolResult.Error("not_authorized", "Only HR Managers and Administrators can view other employees' leave requests.");
        }
    }
}

public sealed class GetHrSummaryTool : IAgentTool
{
    private readonly DashboardService _dashboard;
    private readonly ICurrentUser _currentUser;

    public GetHrSummaryTool(DashboardService dashboard, ICurrentUser currentUser)
    {
        _dashboard = dashboard;
        _currentUser = currentUser;
    }

    public string Name => "get_hr_summary";
    public string Description => "HR roles only: company-wide numbers — total employees, pending leave requests, HR documents indexed, approvals this month. Use it for 'how many employees', 'how many requests are pending' or an overview. Employees are not allowed to use it.";
    public bool IsConsequential => false;
    public string ParametersSchema => ToolJson.NoParameters;

    public async Task<ToolResult> ExecuteAsync(JsonElement args, AgentContext ctx, CancellationToken ct)
    {
        if (!_currentUser.IsHr)
            return ToolResult.Error("not_authorized", "Only HR Managers and Administrators can view company-wide HR numbers.");

        var summary = await _dashboard.GetSummaryAsync(ct);
        if (summary.Hr is null)
            return ToolResult.Error("not_authorized", "Only HR Managers and Administrators can view company-wide HR numbers.");

        return ToolResult.Ok(new
        {
            totalEmployees = summary.Hr.Employees,
            pendingLeaveRequests = summary.Hr.PendingLeaveRequests,
            hrDocuments = summary.Hr.Documents,
            hrDocumentsReadyForSearch = summary.Hr.DocumentsReady,
            leaveRequestsApprovedThisMonth = summary.Hr.ApprovedThisMonth
        });
    }
}
