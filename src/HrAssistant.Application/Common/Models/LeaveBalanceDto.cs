namespace HrAssistant.Application.Common.Models;

public record LeaveBalanceDto(
    decimal AnnualLeaveBalance,
    decimal SickLeaveBalance,
    decimal PendingAnnualDays,
    string EmployeeCode,
    string FullName);
