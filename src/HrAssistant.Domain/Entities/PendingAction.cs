namespace HrAssistant.Domain.Entities;

/// <summary>
/// A consequential action proposed by the AI agent (e.g. CreateLeaveRequest) that must be
/// explicitly confirmed by the user before it is executed.
/// </summary>
public class PendingAction
{
    public const string CreateLeaveRequestType = "CreateLeaveRequest";

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public Guid ConversationId { get; set; }
    public ChatConversation? Conversation { get; set; }
    public string ActionType { get; set; } = CreateLeaveRequestType;
    public string PayloadJson { get; set; } = "{}";
    public string Summary { get; set; } = string.Empty;
    public PendingActionStatus Status { get; set; } = PendingActionStatus.Pending;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public string? ResultJson { get; set; }
}
