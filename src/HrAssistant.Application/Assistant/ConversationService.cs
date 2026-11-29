using System.Text.Json;
using HrAssistant.Application.Assistant.Tools;
using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Domain;
using HrAssistant.Domain.Entities;
using HrAssistant.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HrAssistant.Application.Assistant;

/// <summary>
/// Conversation persistence for the agent. Everything is scoped to the current user: another user's conversation
/// id yields 404 so neither the API nor the model can read someone else's history.
/// </summary>
public class ConversationService
{
    public const int TitleLength = 60;
    public const int DefaultHistoryLength = 20;

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _clock;

    public ConversationService(IAppDbContext db, ICurrentUser currentUser, IDateTimeProvider clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    /// <summary>Loads the caller's conversation, or starts a new one titled after the first message.</summary>
    public async Task<ChatConversation> GetOrCreateAsync(Guid? conversationId, string firstMessage, CancellationToken ct = default)
    {
        if (conversationId is { } id)
            return await LoadOwnAsync(id, ct);

        var now = _clock.UtcNow;
        var conversation = new ChatConversation
        {
            UserId = _currentUser.UserId,
            Title = firstMessage.Length <= TitleLength ? firstMessage : firstMessage[..TitleLength].TrimEnd() + "…",
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.ChatConversations.Add(conversation);
        await _db.SaveChangesAsync(ct);
        return conversation;
    }

    public async Task<ChatMessage> AppendMessageAsync(ChatConversation conversation, ChatRole role, string content, DateTime at,
        IReadOnlyList<Citation>? citations = null, IReadOnlyList<ToolCallInfo>? toolCalls = null, CancellationToken ct = default)
    {
        var message = new ChatMessage
        {
            ConversationId = conversation.Id,
            Role = role,
            Content = content,
            CitationsJson = citations is { Count: > 0 } ? JsonSerializer.Serialize(citations, ToolJson.Options) : null,
            ToolCallsJson = toolCalls is { Count: > 0 } ? JsonSerializer.Serialize(toolCalls, ToolJson.Options) : null,
            CreatedAt = at
        };
        _db.ChatMessages.Add(message);
        conversation.UpdatedAt = at;
        await _db.SaveChangesAsync(ct);
        return message;
    }

    /// <summary>The last N user/assistant messages, oldest first, as model context.</summary>
    public async Task<List<AgentMessage>> GetHistoryAsync(Guid conversationId, int maxMessages = DefaultHistoryLength, CancellationToken ct = default)
    {
        var recent = await _db.ChatMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.Conversation!.UserId == _currentUser.UserId)
            .Where(m => m.Role == ChatRole.user || m.Role == ChatRole.assistant)
            .OrderByDescending(m => m.CreatedAt)
            .Take(maxMessages)
            .ToListAsync(ct);

        return recent
            .OrderBy(m => m.CreatedAt)
            .Select(m => new AgentMessage(m.Role == ChatRole.user ? AgentRole.User : AgentRole.Assistant, m.Content))
            .ToList();
    }

    public async Task<List<ConversationDto>> ListAsync(CancellationToken ct = default) =>
        await _db.ChatConversations.AsNoTracking()
            .Where(c => c.UserId == _currentUser.UserId)
            .OrderByDescending(c => c.UpdatedAt)
            .Select(c => new ConversationDto(c.Id, c.Title, c.CreatedAt, c.UpdatedAt))
            .ToListAsync(ct);

    public async Task<ConversationDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var conversation = await LoadOwnAsync(id, ct);
        var messages = await _db.ChatMessages.AsNoTracking()
            .Where(m => m.ConversationId == id && (m.Role == ChatRole.user || m.Role == ChatRole.assistant))
            .OrderBy(m => m.CreatedAt)
            .ToListAsync(ct);

        return new ConversationDetailDto(
            ConversationDto.FromEntity(conversation),
            messages.Select(m => new ChatMessageDto(m.Id, m.Role, m.Content, ParseCitations(m.CitationsJson), m.CreatedAt)).ToList());
    }

    private async Task<ChatConversation> LoadOwnAsync(Guid id, CancellationToken ct) =>
        await _db.ChatConversations.FirstOrDefaultAsync(c => c.Id == id && c.UserId == _currentUser.UserId, ct)
        ?? throw new NotFoundException("Conversation", id);

    private static IReadOnlyList<Citation> ParseCitations(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<Citation>>(json, ToolJson.Options) ?? []; }
        catch (JsonException) { return []; }
    }
}
