using HrAssistant.Domain;

namespace HrAssistant.Application.Common.Models;

public record HrDashboardDto(int Employees, int PendingLeaveRequests, int Documents, int DocumentsReady, int ApprovedThisMonth);

public record EmployeeDashboardDto(
    decimal AnnualLeaveBalance,
    decimal SickLeaveBalance,
    int PendingRequests,
    int ApprovedRequests,
    int UnreadNotifications);

/// <summary>Role-aware summary: exactly one of <see cref="Hr"/> / <see cref="Employee"/> is populated.</summary>
public record DashboardSummaryDto(Role Role, HrDashboardDto? Hr, EmployeeDashboardDto? Employee);
