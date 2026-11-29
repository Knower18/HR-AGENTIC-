using System.Text.Json;
using HrAssistant.Application.Leave;
using HrAssistant.Domain;
using HrAssistant.Domain.Entities;

namespace HrAssistant.Application.Assistant;

// ---- POST /assistant/chat ----

public record ChatRequest(string? Message, Guid? ConversationId);

/// <summary>One tool invocation made by the model during a chat turn (the raw result is truncated for the client).</summary>
public record ToolCallInfo(string Name, string Arguments, string Result, bool Succeeded);

public record ChatResponse(
    Guid ConversationId,
    Guid MessageId,
    string Reply,
    IReadOnlyList<Citation> Citations,
    PendingActionDto? PendingAction,
    IReadOnlyList<ToolCallInfo> ToolCalls,
    IReadOnlyList<SecurityFlag> SecurityFlags);

// ---- Pending actions ----

public record PendingActionDto(
    Guid Id,
    string ActionType,
    string Summary,
    JsonElement Payload,
    PendingActionStatus Status,
    DateTime ExpiresAt)
{
    public static PendingActionDto FromEntity(PendingAction a) => new(
        a.Id, a.ActionType, a.Summary, ParsePayload(a.PayloadJson), a.Status, a.ExpiresAt);

    private static JsonElement ParsePayload(string json)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
        return doc.RootElement.Clone();
    }
}

public record ConfirmActionResponse(PendingActionDto PendingAction, LeaveRequestDto? LeaveRequest, string Message);

// ---- Conversations ----

public record ConversationDto(Guid Id, string Title, DateTime CreatedAt, DateTime UpdatedAt)
{
    public static ConversationDto FromEntity(ChatConversation c) => new(c.Id, c.Title, c.CreatedAt, c.UpdatedAt);
}

public record ChatMessageDto(Guid Id, ChatRole Role, string Content, IReadOnlyList<Citation> Citations, DateTime CreatedAt);

public record ConversationDetailDto(ConversationDto Conversation, IReadOnlyList<ChatMessageDto> Messages);

// ---- GET /assistant/tools (demo / HR) ----

public record AgentToolDescriptorDto(string Name, string Description, bool IsConsequential);
