using HrAssistant.Domain;
using HrAssistant.Domain.Entities;

namespace HrAssistant.Application.Leave;

public record LeaveRequestDto(
    Guid Id,
    Guid EmployeeId,
    string EmployeeName,
    string EmployeeCode,
    LeaveType LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal DaysRequested,
    string? Reason,
    LeaveStatus Status,
    DateTime CreatedAt,
    string? ReviewedBy,
    DateTime? ReviewedAt,
    string? ReviewerComment)
{
    /// <summary>Requires <see cref="LeaveRequest.Employee"/> and (when set) <see cref="LeaveRequest.ReviewedBy"/> + its Employee to be loaded.</summary>
    public static LeaveRequestDto FromEntity(LeaveRequest r) => new(
        r.Id,
        r.EmployeeId,
        r.Employee?.FullName ?? string.Empty,
        r.Employee?.EmployeeCode ?? string.Empty,
        r.LeaveType,
        r.StartDate,
        r.EndDate,
        r.DaysRequested,
        r.Reason,
        r.Status,
        r.CreatedAt,
        ReviewedBy: r.ReviewedBy is null ? null : r.ReviewedBy.Employee?.FullName ?? r.ReviewedBy.Email,
        r.ReviewedAt,
        r.ReviewerComment);
}

public class CreateLeaveRequest
{
    public LeaveType? LeaveType { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string? Reason { get; set; }
}

public class ReviewLeaveRequest
{
    public string? Comment { get; set; }
}

public record LeaveAuditDto(
    Guid Id,
    LeaveAuditAction Action,
    LeaveStatus? OldStatus,
    LeaveStatus NewStatus,
    string PerformedBy,
    DateTime Timestamp,
    string? Details)
{
    /// <summary>Requires <see cref="LeaveAuditLog.PerformedBy"/> (+ its Employee) to be loaded.</summary>
    public static LeaveAuditDto FromEntity(LeaveAuditLog a) => new(
        a.Id,
        a.Action,
        a.OldStatus,
        a.NewStatus,
        a.PerformedBy is null ? string.Empty : a.PerformedBy.Employee?.FullName ?? a.PerformedBy.Email,
        a.Timestamp,
        a.Details);
}

/// <summary>Which HTTP outcome a failed validation maps to when the request is actually created.</summary>
public enum LeaveValidationFailure
{
    None,
    /// <summary>Malformed input (missing fields, reason too long) → 400.</summary>
    InvalidInput,
    /// <summary>Date or balance rule violated → 422.</summary>
    RuleViolation,
    /// <summary>Overlaps an existing Pending/Approved request → 409.</summary>
    Overlap
}

/// <summary>
/// Outcome of <see cref="LeaveService.ValidateAsync"/>. The AI agent uses it to pre-validate a request before asking
/// the user to confirm; <see cref="Errors"/> are human-readable and safe to show.
/// <see cref="AvailableBalance"/> is the balance the request draws on: annual balance minus pending annual days,
/// the sick balance, or 0 for unpaid leave.
/// </summary>
public sealed record LeaveValidationResult(
    bool IsValid,
    decimal WorkingDays,
    decimal AvailableBalance,
    IReadOnlyList<string> Errors,
    LeaveValidationFailure Failure)
{
    public static LeaveValidationResult Valid(decimal workingDays, decimal availableBalance) =>
        new(true, workingDays, availableBalance, Array.Empty<string>(), LeaveValidationFailure.None);
}
