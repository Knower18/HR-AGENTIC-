using System.Text.Json;
using HrAssistant.Application.Assistant.Tools;
using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Leave;
using HrAssistant.Domain;
using HrAssistant.Domain.Entities;
using HrAssistant.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HrAssistant.Application.Assistant;

/// <summary>
/// The confirmation gate for consequential agent actions. The model can only PROPOSE (a PendingAction row with the
/// validated payload); execution happens here, as the authenticated owner of the action, through the same
/// <see cref="LeaveService.CreateAsync"/> the REST endpoint uses — so every rule, transaction and audit entry applies
/// regardless of whether the confirmation came from the Confirm button or from the chat ("yes" → confirm tool).
/// </summary>
public class PendingActionService
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _clock;
    private readonly LeaveService _leave;
    private readonly ILogger<PendingActionService> _logger;

    public PendingActionService(IAppDbContext db, ICurrentUser currentUser, IDateTimeProvider clock, LeaveService leave, ILogger<PendingActionService> logger)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _leave = leave;
        _logger = logger;
    }

    /// <summary>Records a proposed leave request (already validated by the caller). Earlier proposals in the same conversation are superseded.</summary>
    public async Task<PendingActionDto> CreateLeaveProposalAsync(Guid conversationId, CreateLeaveRequest payload, string summary, CancellationToken ct = default)
    {
        var now = _clock.UtcNow;

        var previous = await _db.PendingActions
            .Where(p => p.UserId == _currentUser.UserId && p.ConversationId == conversationId && p.Status == PendingActionStatus.Pending)
            .ToListAsync(ct);
        foreach (var old in previous) old.Status = PendingActionStatus.Cancelled;

        var action = new PendingAction
        {
            UserId = _currentUser.UserId,
            ConversationId = conversationId,
            ActionType = PendingAction.CreateLeaveRequestType,
            PayloadJson = JsonSerializer.Serialize(payload, ToolJson.Options),
            Summary = summary.Length <= 1000 ? summary : summary[..1000],
            Status = PendingActionStatus.Pending,
            CreatedAt = now,
            ExpiresAt = now + Lifetime
        };
        _db.PendingActions.Add(action);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Pending action {ActionId} ({ActionType}) proposed for user {UserId}: {Summary}", action.Id, action.ActionType, action.UserId, action.Summary);
        return PendingActionDto.FromEntity(action);
    }

    /// <summary>Executes the action. Owner only (others get 404); must be Pending and not expired (409 otherwise).</summary>
    public async Task<ConfirmActionResponse> ConfirmAsync(Guid id, CancellationToken ct = default)
    {
        var action = await LoadOwnAsync(id, ct);
        await EnsureStillPendingAsync(action, ct);

        if (action.ActionType != PendingAction.CreateLeaveRequestType)
            throw new ConflictException($"Unsupported action type '{action.ActionType}'.");

        var payload = JsonSerializer.Deserialize<CreateLeaveRequest>(action.PayloadJson, ToolJson.Options)
            ?? throw new ConflictException("The pending action has no payload.");

        // All business validation, the serializable transaction, the audit entry and the HR notification live in LeaveService.
        var leave = await _leave.CreateAsync(payload, ct);

        action.Status = PendingActionStatus.Confirmed;
        action.ResultJson = JsonSerializer.Serialize(leave, ToolJson.Options);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Pending action {ActionId} confirmed by user {UserId}: leave request {LeaveRequestId} created", action.Id, action.UserId, leave.Id);

        var message = $"Your {leave.LeaveType} leave request from {leave.StartDate:yyyy-MM-dd} to {leave.EndDate:yyyy-MM-dd} ({leave.DaysRequested:0.#} working days) has been submitted and is Pending HR Manager review.";
        return new ConfirmActionResponse(PendingActionDto.FromEntity(action), leave, message);
    }

    public async Task<PendingActionDto> CancelAsync(Guid id, CancellationToken ct = default)
    {
        var action = await LoadOwnAsync(id, ct);
        await EnsureStillPendingAsync(action, ct);

        action.Status = PendingActionStatus.Cancelled;
        await _db.SaveChangesAsync(ct);
        return PendingActionDto.FromEntity(action);
    }

    /// <summary>The caller's live pending action in a conversation (if any); stale ones are expired on the way.</summary>
    public async Task<PendingActionDto?> GetPendingForConversationAsync(Guid conversationId, CancellationToken ct = default)
    {
        var now = _clock.UtcNow;
        var pending = await _db.PendingActions
            .Where(p => p.UserId == _currentUser.UserId && p.ConversationId == conversationId && p.Status == PendingActionStatus.Pending)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

        var stale = pending.Where(p => p.ExpiresAt <= now).ToList();
        if (stale.Count > 0)
        {
            foreach (var p in stale) p.Status = PendingActionStatus.Expired;
            await _db.SaveChangesAsync(ct);
        }

        var live = pending.FirstOrDefault(p => p.ExpiresAt > now);
        return live is null ? null : PendingActionDto.FromEntity(live);
    }

    private async Task<PendingAction> LoadOwnAsync(Guid id, CancellationToken ct) =>
        await _db.PendingActions.FirstOrDefaultAsync(p => p.Id == id && p.UserId == _currentUser.UserId, ct)
        ?? throw new NotFoundException("Pending action", id);

    private async Task EnsureStillPendingAsync(PendingAction action, CancellationToken ct)
    {
        if (action.Status == PendingActionStatus.Pending && action.ExpiresAt <= _clock.UtcNow)
        {
            action.Status = PendingActionStatus.Expired;
            await _db.SaveChangesAsync(ct);
            throw new ConflictException("This proposed action has expired. Please ask the assistant to prepare it again.");
        }

        if (action.Status != PendingActionStatus.Pending)
            throw new ConflictException($"This action is already {action.Status} and cannot be changed.");
    }
}
