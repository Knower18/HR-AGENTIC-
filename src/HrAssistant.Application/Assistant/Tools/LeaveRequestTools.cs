using System.Globalization;
using System.Text.Json;
using HrAssistant.Application.Leave;
using HrAssistant.Domain;

namespace HrAssistant.Application.Assistant.Tools;

/// <summary>
/// Proposes a leave request. It validates through <see cref="LeaveService.ValidateAsync"/> (dry run) and, when valid,
/// stores a PendingAction. It NEVER creates the leave request: that only happens in
/// <see cref="PendingActionService.ConfirmAsync"/> after the user's explicit confirmation.
/// </summary>
public sealed class CreateLeaveRequestTool : IAgentTool
{
    private readonly LeaveService _leave;
    private readonly PendingActionService _pendingActions;

    public CreateLeaveRequestTool(LeaveService leave, PendingActionService pendingActions)
    {
        _leave = leave;
        _pendingActions = pendingActions;
    }

    public string Name => "create_leave_request";
    public string Description => "Prepares a leave request for the signed-in user and validates it (dates, working days, balance, overlaps). It does NOT submit anything: it returns either validation errors or a summary with a pendingActionId that must be confirmed by the user.";
    public bool IsConsequential => true;

    public string ParametersSchema => """
        {
          "type": "object",
          "properties": {
            "leaveType": { "type": "string", "enum": ["Annual", "Sick", "Unpaid"], "description": "Type of leave." },
            "startDate": { "type": "string", "description": "First day of leave as YYYY-MM-DD." },
            "endDate": { "type": "string", "description": "Last day of leave as YYYY-MM-DD (inclusive)." },
            "reason": { "type": ["string", "null"], "description": "Optional reason given by the user, or null." }
          },
          "required": ["leaveType", "startDate", "endDate", "reason"],
          "additionalProperties": false
        }
        """;

    public async Task<ToolResult> ExecuteAsync(JsonElement args, AgentContext ctx, CancellationToken ct)
    {
        var errors = new List<string>();

        LeaveType? leaveType = Enum.TryParse<LeaveType>(ToolJson.GetString(args, "leaveType"), ignoreCase: true, out var lt) ? lt : null;
        if (leaveType is null) errors.Add("leaveType must be Annual, Sick or Unpaid.");

        var start = ParseDate(ToolJson.GetString(args, "startDate"));
        if (start is null) errors.Add("startDate must be a valid date in YYYY-MM-DD format.");

        var end = ParseDate(ToolJson.GetString(args, "endDate"));
        if (end is null) errors.Add("endDate must be a valid date in YYYY-MM-DD format.");

        if (errors.Count > 0)
            return ToolResult.Fail(new { error = "invalid_arguments", message = string.Join(" ", errors), errors });

        var request = new CreateLeaveRequest
        {
            LeaveType = leaveType,
            StartDate = start,
            EndDate = end,
            Reason = ToolJson.GetString(args, "reason") is { Length: > 0 } reason ? reason : null
        };

        var validation = await _leave.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return ToolResult.Fail(new
            {
                error = "validation_failed",
                message = "The leave request cannot be submitted: " + string.Join(" ", validation.Errors),
                validation.Errors,
                validation.AvailableBalance,
                validation.WorkingDays
            });
        }

        var summary = BuildSummary(leaveType!.Value, start!.Value, end!.Value, validation);
        var pending = await _pendingActions.CreateLeaveProposalAsync(ctx.ConversationId, request, summary, ct);

        return ToolResult.Ok(new
        {
            requiresConfirmation = true,
            pendingActionId = pending.Id,
            pending.Summary,
            validation.WorkingDays,
            validation.AvailableBalance,
            pending.ExpiresAt,
            instruction = "Show the summary to the user and ask: \"Do you want me to submit this request?\" Do not call confirm_pending_action until the user explicitly agrees."
        }, pendingAction: pending);
    }

    private static string BuildSummary(LeaveType type, DateOnly start, DateOnly end, LeaveValidationResult v)
    {
        var days = v.WorkingDays == 1 ? "1 working day" : $"{v.WorkingDays:0.#} working days";
        var balance = type switch
        {
            LeaveType.Unpaid => "Unpaid leave: no balance deduction.",
            LeaveType.Sick => $"Sick balance after approval: {v.AvailableBalance - v.WorkingDays:0.#} days.",
            _ => $"Balance after approval: {v.AvailableBalance - v.WorkingDays:0.#} days."
        };
        return $"{type} leave from {start:yyyy-MM-dd} to {end:yyyy-MM-dd} ({days}). {balance}";
    }

    private static DateOnly? ParseDate(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}

/// <summary>Executes a proposal after the user said yes in chat. Ownership/expiry/status checks live in PendingActionService.</summary>
public sealed class ConfirmPendingActionTool : IAgentTool
{
    private readonly PendingActionService _pendingActions;

    public ConfirmPendingActionTool(PendingActionService pendingActions) => _pendingActions = pendingActions;

    public string Name => "confirm_pending_action";
    public string Description => "Submits a previously prepared leave request after the user explicitly confirmed it. Only use the pendingActionId provided by the server, and only after the user says yes in a later message.";
    public bool IsConsequential => true;

    public string ParametersSchema => """
        {
          "type": "object",
          "properties": {
            "pendingActionId": { "type": "string", "description": "The id of the pending action to execute." }
          },
          "required": ["pendingActionId"],
          "additionalProperties": false
        }
        """;

    public async Task<ToolResult> ExecuteAsync(JsonElement args, AgentContext ctx, CancellationToken ct)
    {
        if (!Guid.TryParse(ToolJson.GetString(args, "pendingActionId"), out var id))
            return ToolResult.Error("invalid_arguments", "pendingActionId must be a valid id.");

        var result = await _pendingActions.ConfirmAsync(id, ct);
        var leave = result.LeaveRequest!;

        return ToolResult.Ok(new
        {
            confirmed = true,
            result.Message,
            leaveRequest = new { leave.Id, leave.LeaveType, leave.StartDate, leave.EndDate, leave.DaysRequested, leave.Status, leave.CreatedAt },
            note = "The request is Pending; only an HR Manager can approve it."
        }, pendingAction: result.PendingAction, createdLeaveRequest: leave);
    }
}

public sealed class GetLeaveRequestStatusTool : IAgentTool
{
    private readonly LeaveService _leave;

    public GetLeaveRequestStatusTool(LeaveService leave) => _leave = leave;

    public string Name => "get_leave_request_status";
    public string Description => "Returns the status of one of the signed-in user's leave requests by id, or of the most recent one when leaveRequestId is null.";
    public bool IsConsequential => false;

    public string ParametersSchema => """
        {
          "type": "object",
          "properties": {
            "leaveRequestId": { "type": ["string", "null"], "description": "Leave request id, or null for the most recent request." }
          },
          "required": ["leaveRequestId"],
          "additionalProperties": false
        }
        """;

    public async Task<ToolResult> ExecuteAsync(JsonElement args, AgentContext ctx, CancellationToken ct)
    {
        var idText = ToolJson.GetString(args, "leaveRequestId");
        LeaveRequestDto? leave;

        if (string.IsNullOrWhiteSpace(idText))
        {
            leave = (await _leave.ListMineAsync(ct)).FirstOrDefault();
            if (leave is null) return ToolResult.Error("not_found", "You have no leave requests yet.");
        }
        else
        {
            if (!Guid.TryParse(idText, out var id))
                return ToolResult.Error("invalid_arguments", "leaveRequestId must be a valid id.");
            leave = await _leave.GetAsync(id, ct);   // 404 for other employees' requests â†’ not_found
        }

        return ToolResult.Ok(Shape(leave));
    }

    internal static object Shape(LeaveRequestDto l) => new
    {
        l.Id, l.LeaveType, l.StartDate, l.EndDate, l.DaysRequested, l.Reason, l.Status, l.CreatedAt, l.ReviewedBy, l.ReviewedAt, l.ReviewerComment
    };
}

public sealed class ListMyLeaveRequestsTool : IAgentTool
{
    private readonly LeaveService _leave;

    public ListMyLeaveRequestsTool(LeaveService leave) => _leave = leave;

    public string Name => "list_my_leave_requests";
    public string Description => "Lists the signed-in user's leave requests, newest first, with their status.";
    public bool IsConsequential => false;
    public string ParametersSchema => ToolJson.NoParameters;

    public async Task<ToolResult> ExecuteAsync(JsonElement args, AgentContext ctx, CancellationToken ct)
    {
        var mine = await _leave.ListMineAsync(ct);
        return ToolResult.Ok(new { count = mine.Count, requests = mine.Take(20).Select(GetLeaveRequestStatusTool.Shape).ToList() });
    }
}
