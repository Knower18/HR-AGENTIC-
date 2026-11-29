using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Common.Models;
using HrAssistant.Domain;
using Microsoft.EntityFrameworkCore;

namespace HrAssistant.Application.Dashboard;

public class DashboardService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _clock;

    public DashboardService(IAppDbContext db, ICurrentUser currentUser, IDateTimeProvider clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct = default)
    {
        return _currentUser.IsHr
            ? new DashboardSummaryDto(_currentUser.Role, await HrSummaryAsync(ct), null)
            : new DashboardSummaryDto(_currentUser.Role, null, await EmployeeSummaryAsync(ct));
    }

    private async Task<HrDashboardDto> HrSummaryAsync(CancellationToken ct)
    {
        var now = _clock.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        return new HrDashboardDto(
            Employees: await _db.Employees.CountAsync(e => e.EmploymentStatus != EmploymentStatus.Terminated, ct),
            PendingLeaveRequests: await _db.LeaveRequests.CountAsync(l => l.Status == LeaveStatus.Pending, ct),
            Documents: await _db.HrDocuments.CountAsync(ct),
            DocumentsReady: await _db.HrDocuments.CountAsync(d => d.Status == DocumentStatus.Ready, ct),
            ApprovedThisMonth: await _db.LeaveRequests.CountAsync(
                l => l.Status == LeaveStatus.Approved && l.ReviewedAt != null && l.ReviewedAt >= monthStart, ct));
    }

    private async Task<EmployeeDashboardDto> EmployeeSummaryAsync(CancellationToken ct)
    {
        var employeeId = _currentUser.EmployeeId;
        var employee = employeeId is null
            ? null
            : await _db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == employeeId, ct);

        var pending = 0;
        var approved = 0;
        if (employeeId is not null)
        {
            pending = await _db.LeaveRequests.CountAsync(l => l.EmployeeId == employeeId && l.Status == LeaveStatus.Pending, ct);
            approved = await _db.LeaveRequests.CountAsync(l => l.EmployeeId == employeeId && l.Status == LeaveStatus.Approved, ct);
        }

        var unread = await _db.Notifications.CountAsync(n => n.UserId == _currentUser.UserId && !n.IsRead, ct);

        return new EmployeeDashboardDto(
            AnnualLeaveBalance: employee?.AnnualLeaveBalance ?? 0,
            SickLeaveBalance: employee?.SickLeaveBalance ?? 0,
            PendingRequests: pending,
            ApprovedRequests: approved,
            UnreadNotifications: unread);
    }
}
