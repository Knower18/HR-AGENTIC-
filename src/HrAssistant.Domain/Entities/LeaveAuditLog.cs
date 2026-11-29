namespace HrAssistant.Domain.Entities;

public class LeaveAuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LeaveRequestId { get; set; }
    public LeaveRequest? LeaveRequest { get; set; }
    public LeaveAuditAction Action { get; set; }
    public LeaveStatus? OldStatus { get; set; }
    public LeaveStatus NewStatus { get; set; }
    public Guid PerformedByUserId { get; set; }
    public User? PerformedBy { get; set; }
    public DateTime Timestamp { get; set; }
    /// <summary>Free-form JSON with extra context (comment, balance before/after, ...).</summary>
    public string? Details { get; set; }
}
