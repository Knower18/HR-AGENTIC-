using HrAssistant.Application.Assistant;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrAssistant.Api.Controllers;

/// <summary>
/// AI assistant: the pure RAG endpoint (Phase 3) and the tool-calling agent with conversations and the explicit
/// confirmation flow for consequential actions (Phase 4). All services act as the authenticated caller.
/// </summary>
[ApiController]
[Route("api/assistant")]
public class AssistantController : ControllerBase
{
    private readonly RagService _rag;
    private readonly AgentService _agent;
    private readonly ConversationService _conversations;
    private readonly PendingActionService _pendingActions;

    public AssistantController(RagService rag, AgentService agent, ConversationService conversations, PendingActionService pendingActions)
    {
        _rag = rag;
        _agent = agent;
        _conversations = conversations;
        _pendingActions = pendingActions;
    }

    /// <summary>Question → grounded answer with citations, limited to the documents the caller may read.</summary>
    [HttpPost("ask")]
    [ProducesResponseType<AskResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AskResponse>> Ask([FromBody] AskRequest request, CancellationToken ct) =>
        Ok(await _rag.AskAsync(request, ct));

    /// <summary>One agent turn: reply + citations + tool calls; a consequential action comes back as a pendingAction to confirm.</summary>
    [HttpPost("chat")]
    [ProducesResponseType<ChatResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ChatResponse>> Chat([FromBody] ChatRequest request, CancellationToken ct) =>
        Ok(await _agent.ChatAsync(request, ct));

    [HttpGet("conversations")]
    [ProducesResponseType<List<ConversationDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<ConversationDto>>> ListConversations(CancellationToken ct) =>
        Ok(await _conversations.ListAsync(ct));

    [HttpGet("conversations/{id:guid}")]
    [ProducesResponseType<ConversationDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ConversationDetailDto>> GetConversation(Guid id, CancellationToken ct) =>
        Ok(await _conversations.GetAsync(id, ct));

    /// <summary>Executes a proposed action (creates the leave request through LeaveService). Owner only; 409 if not pending/expired.</summary>
    [HttpPost("actions/{id:guid}/confirm")]
    [ProducesResponseType<ConfirmActionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ConfirmActionResponse>> ConfirmAction(Guid id, CancellationToken ct) =>
        Ok(await _pendingActions.ConfirmAsync(id, ct));

    [HttpPost("actions/{id:guid}/cancel")]
    [ProducesResponseType<PendingActionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PendingActionDto>> CancelAction(Guid id, CancellationToken ct) =>
        Ok(await _pendingActions.CancelAsync(id, ct));

    /// <summary>The tools the agent can call (name, description, whether it needs confirmation). For demos/audits.</summary>
    [HttpGet("tools")]
    [Authorize(Policy = AuthPolicies.HrOnly)]
    [ProducesResponseType<List<AgentToolDescriptorDto>>(StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<AgentToolDescriptorDto>> Tools() => Ok(_agent.DescribeTools());
}
