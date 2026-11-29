namespace HrAssistant.Domain.Entities;

public class LeaveRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public LeaveType LeaveType { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public decimal DaysRequested { get; set; }
    public string? Reason { get; set; }
    public LeaveStatus Status { get; set; } = LeaveStatus.Pending;
    public DateTime CreatedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public User? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewerComment { get; set; }

    /// <summary>SQL Server rowversion; used for optimistic concurrency on approve/reject.</summary>
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public ICollection<LeaveAuditLog> AuditLogs { get; set; } = new List<LeaveAuditLog>();
}
