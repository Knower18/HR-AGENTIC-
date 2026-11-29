using System.Text.Json;
using HrAssistant.Application.Assistant.Security;
using HrAssistant.Application.Assistant.Tools;
using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Common.Validation;
using HrAssistant.Application.Employees;
using HrAssistant.Domain;
using HrAssistant.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace HrAssistant.Application.Assistant;

/// <summary>
/// One chat turn of the HR agent. The orchestration (which tools exist, the system prompt, history, security flags,
/// persistence, what reaches the client) lives here; the provider-specific tool-calling loop is behind
/// <see cref="IAgentChatClient"/>. Tools are executed through <see cref="ExecuteToolAsync"/>, which turns every
/// domain failure into a structured result for the model — the LLM never sees exceptions and never decides authorization.
/// </summary>
public class AgentService
{
    private const int ToolResultPreviewLength = 1000;

    private readonly IAgentChatClient _client;
    private readonly IReadOnlyList<IAgentTool> _tools;
    private readonly ConversationService _conversations;
    private readonly PendingActionService _pendingActions;
    private readonly EmployeeService _employees;
    private readonly PromptInjectionDetector _detector;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<AgentService> _logger;

    public AgentService(
        IAgentChatClient client,
        IEnumerable<IAgentTool> tools,
        ConversationService conversations,
        PendingActionService pendingActions,
        EmployeeService employees,
        PromptInjectionDetector detector,
        ICurrentUser currentUser,
        IDateTimeProvider clock,
        ILogger<AgentService> logger)
    {
        _client = client;
        _tools = tools.ToList();
        _conversations = conversations;
        _pendingActions = pendingActions;
        _employees = employees;
        _detector = detector;
        _currentUser = currentUser;
        _clock = clock;
        _logger = logger;
    }

    public IReadOnlyList<AgentToolDescriptorDto> DescribeTools() =>
        _tools.Select(t => new AgentToolDescriptorDto(t.Name, t.Description, t.IsConsequential)).ToList();

    public async Task<ChatResponse> ChatAsync(ChatRequest request, CancellationToken ct = default)
    {
        // 1. Sanitize + heuristic flags. The message is still processed: flags inform the client/logs, the
        //    server-side prompt and the service-level authorization are what actually constrain the agent.
        var message = PromptInjectionDetector.Sanitize(request.Message);
        if (message.Length == 0)
            throw new ValidationException("message", "message is required.");

        var profile = await TryGetProfileAsync(ct);
        var flags = _detector.Detect(message, _currentUser.Role).ToList();
        if (_detector.DetectCrossUserAccess(message, _currentUser.Role, profile?.EmployeeCode) is { } crossUser)
            flags.Add(crossUser);
        foreach (var flag in flags)
            _logger.LogWarning("Security flag {FlagType} for user {UserId} ({Role}): {Detail}", flag.Type, _currentUser.UserId, _currentUser.Role, flag.Detail);

        // 2. Conversation + persist the user message before anything else happens
        var conversation = await _conversations.GetOrCreateAsync(request.ConversationId, message, ct);
        var userAt = _clock.UtcNow;
        await _conversations.AppendMessageAsync(conversation, ChatRole.user, message, userAt, ct: ct);

        // 3. Model context: fixed system prompt (+ pending-action note) + recent history (which already ends with this message)
        var systemPrompt = AgentPrompts.BuildSystemPrompt(
            _clock.Today,
            profile?.FullName ?? _currentUser.Email,
            _currentUser.Role,
            profile?.EmployeeCode);

        var pending = await _pendingActions.GetPendingForConversationAsync(conversation.Id, ct);
        if (pending is not null)
            systemPrompt += AgentPrompts.PendingActionNote(pending.Id, pending.Summary, pending.ExpiresAt);

        var messages = new List<AgentMessage> { new(AgentRole.System, systemPrompt) };
        messages.AddRange(await _conversations.GetHistoryAsync(conversation.Id, ct: ct));

        // 4. Run the model loop; tools execute through our callback under the current user
        var context = new AgentContext(conversation.Id);
        var turn = await GuardAi(() => _client.CompleteAsync(
            messages, _tools, (tool, args, token) => ExecuteToolAsync(tool, args, context, token), AgentPrompts.MaxToolRounds, ct));

        // 5. Collect what the client gets from the typed tool results (never from the model's text)
        var toolCalls = turn.ToolCalls
            .Select(c => new ToolCallInfo(c.Name, c.Arguments, Truncate(c.Result.ResultJson), c.Result.Succeeded))
            .ToList();

        var citations = turn.ToolCalls
            .Where(c => c.Result.Citations is not null)
            .SelectMany(c => c.Result.Citations!)
            .GroupBy(c => (c.DocumentId, c.PageNumber, c.Snippet))
            .Select(g => g.First())
            .Select((c, i) => c with { SourceIndex = i + 1 })
            .ToList();

        var pendingAction = turn.ToolCalls.LastOrDefault(c => c.Result.PendingAction is not null)?.Result.PendingAction;

        var reply = turn.ToolRoundLimitReached
            ? AgentPrompts.ToolRoundLimitReply
            : string.IsNullOrWhiteSpace(turn.Reply) ? AgentPrompts.EmptyReply : turn.Reply.Trim();

        // 6. Persist the assistant message (strictly after the user message so history ordering is stable)
        var assistantAt = _clock.UtcNow;
        if (assistantAt <= userAt) assistantAt = userAt.AddMilliseconds(1);
        var saved = await _conversations.AppendMessageAsync(conversation, ChatRole.assistant, reply, assistantAt, citations, toolCalls, ct);

        _logger.LogInformation("Agent turn for user {UserId} in conversation {ConversationId}: {ToolCount} tool call(s) [{Tools}], pendingAction={PendingActionId}",
            _currentUser.UserId, conversation.Id, toolCalls.Count, string.Join(",", toolCalls.Select(t => t.Name)), pendingAction?.Id);

        return new ChatResponse(conversation.Id, saved.Id, reply, citations, pendingAction, toolCalls, flags);
    }

    /// <summary>
    /// Runs a tool and converts every domain outcome into a structured result the model relays. Authorization and
    /// business rules are decided inside the services the tool calls; a 503-class failure propagates to the API.
    /// </summary>
    private async Task<ToolResult> ExecuteToolAsync(IAgentTool tool, JsonElement args, AgentContext ctx, CancellationToken ct)
    {
        _logger.LogInformation("Agent tool {Tool} called by user {UserId} with {Args}", tool.Name, _currentUser.UserId, args.GetRawText());
        try
        {
            return await tool.ExecuteAsync(args, ctx, ct);
        }
        catch (ForbiddenException ex) { return ToolResult.Error("not_authorized", ex.Message); }
        catch (NotFoundException ex) { return ToolResult.Error("not_found", ex.Message); }
        catch (ConflictException ex) { return ToolResult.Error("conflict", ex.Message); }
        catch (BusinessRuleException ex) { return ToolResult.Error("business_rule_violation", ex.Message); }
        catch (ValidationException ex) { return ToolResult.Error("validation_failed", string.Join(" ", ex.Errors.SelectMany(e => e.Value))); }
    }

    private async Task<Common.Models.EmployeeDto?> TryGetProfileAsync(CancellationToken ct)
    {
        try { return await _employees.GetMyProfileAsync(ct); }
        catch (NotFoundException) { return null; }   // account without an employee record (still allowed to chat)
    }

    private static string Truncate(string text) =>
        text.Length <= ToolResultPreviewLength ? text : text[..ToolResultPreviewLength] + "…";

    /// <summary>Anything unexpected from the model adapter is reported as a 503 "AI service unavailable", never a 500.</summary>
    private static async Task<T> GuardAi<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (Exception ex) when (ex is not DomainException and not OperationCanceledException)
        {
            throw new DependencyUnavailableException("AI service", ex);
        }
    }
}
