using System.Data;
using System.Text.Json;
using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Common.Models;
using HrAssistant.Application.Common.Validation;
using HrAssistant.Application.Notifications;
using HrAssistant.Domain;
using HrAssistant.Domain.Entities;
using HrAssistant.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HrAssistant.Application.Leave;

/// <summary>
/// Leave workflow use cases. Every method acts as the authenticated caller (<see cref="ICurrentUser"/>): employees
/// only ever touch their own requests, HR roles may list/approve/reject any. The same instance backs the REST
/// controller and the AI agent tools, so the authorization rules here cannot be bypassed by the model.
///
/// Transactions and concurrency:
///  * Create runs in a SERIALIZABLE transaction: the overlap check and the insert happen under the same range lock,
///    so two concurrent requests for the same employee/dates cannot both commit (the loser gets 409).
///  * Approve/Reject rely on the SQL Server rowversion (<see cref="LeaveRequest.RowVersion"/>): the status check,
///    balance deduction, audit and notification are saved together; a concurrent reviewer gets
///    <see cref="DbUpdateConcurrencyException"/> → 409, so a balance is never deducted twice.
/// </summary>
public class LeaveService
{
    private const int MaxPageSize = 100;
    private const int MaxReasonLength = 1000;
    private const int MaxCommentLength = 1000;

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _clock;
    private readonly WorkingDaysCalculator _workingDays;
    private readonly NotificationService _notifications;
    private readonly LeaveOptions _options;

    public LeaveService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IDateTimeProvider clock,
        WorkingDaysCalculator workingDays,
        NotificationService notifications,
        IOptions<LeaveOptions> options)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _workingDays = workingDays;
        _notifications = notifications;
        _options = options.Value;
    }

    // ---------- Validation (no writes) ----------

    /// <summary>
    /// Dry-run of <see cref="CreateAsync"/>: returns every problem instead of throwing. Used by the AI agent before it
    /// asks the user to confirm a leave request, and by Create itself.
    /// </summary>
    public async Task<LeaveValidationResult> ValidateAsync(CreateLeaveRequest request, CancellationToken ct = default)
    {
        var employee = await RequireOwnEmployeeAsync(track: false, ct);

        try
        {
            ValidateShape(request).ThrowIfInvalid();
        }
        catch (ValidationException ex)
        {
            var messages = ex.Errors.SelectMany(kv => kv.Value).ToList();
            return new LeaveValidationResult(false, 0, 0, messages, LeaveValidationFailure.InvalidInput);
        }

        return await EvaluateRulesAsync(employee, request, ct);
    }

    // ---------- Employee commands ----------

    public async Task<LeaveRequestDto> CreateAsync(CreateLeaveRequest request, CancellationToken ct = default)
    {
        var employee = await RequireOwnEmployeeAsync(track: false, ct);

        ValidateShape(request).ThrowIfInvalid();                     // 400
        var validation = await EvaluateRulesAsync(employee, request, ct);
        ThrowIfInvalid(validation);                                   // 422 / 409

        var leaveType = request.LeaveType!.Value;
        var start = request.StartDate!.Value;
        var end = request.EndDate!.Value;
        var now = _clock.UtcNow;

        // SERIALIZABLE: the overlap re-check below and the insert share one range lock, so a concurrent request for
        // the same employee and dates blocks until we commit and then fails its own re-check (or deadlocks → 409).
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            if (await HasOverlapAsync(employee.Id, start, end, ct))
                throw new ConflictException($"You already have a pending or approved leave request that overlaps {start:yyyy-MM-dd} – {end:yyyy-MM-dd}.");

            var leave = new LeaveRequest
            {
                EmployeeId = employee.Id,
                LeaveType = leaveType,
                StartDate = start,
                EndDate = end,
                DaysRequested = validation.WorkingDays,
                Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(),
                Status = LeaveStatus.Pending,
                CreatedAt = now
            };
            _db.LeaveRequests.Add(leave);

            AddAudit(leave, LeaveAuditAction.Created, oldStatus: null, LeaveStatus.Pending, now, new
            {
                leaveType = leaveType.ToString(),
                startDate = start,
                endDate = end,
                workingDays = validation.WorkingDays
            });

            var hrUserIds = await _db.Users
                .Where(u => u.IsActive && (u.Role == Role.Admin || u.Role == Role.HrManager))
                .Select(u => u.Id)
                .ToListAsync(ct);
            foreach (var hrUserId in hrUserIds)
            {
                await _notifications.CreateAsync(hrUserId,
                    "New leave request",
                    $"New leave request from {employee.FullName} ({employee.EmployeeCode}): {leaveType} leave {FormatRange(start, end)}, {FormatDays(validation.WorkingDays)}.",
                    save: false, ct);
            }

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            leave.Employee = employee;
            return LeaveRequestDto.FromEntity(leave);
        }
        catch (DbUpdateException ex)
        {
            // Serialization failure / deadlock between two concurrent creates: report it as a conflict, not a 500.
            throw new ConflictException("The leave request could not be saved because of a concurrent change. Please try again.")
            {
                Data = { ["inner"] = ex.GetBaseException().Message }
            };
        }
    }

    public async Task<LeaveRequestDto> CancelAsync(Guid id, CancellationToken ct = default)
    {
        var employeeId = RequireOwnEmployeeId();

        // Owner only: someone else's request looks like 404 (no existence leak).
        var leave = await LeaveWithDetails(track: true)
            .FirstOrDefaultAsync(l => l.Id == id && l.EmployeeId == employeeId, ct)
            ?? throw new NotFoundException("Leave request", id);

        if (leave.Status != LeaveStatus.Pending)
            throw new ConflictException($"Only pending requests can be cancelled; this request is already {leave.Status}.");

        var now = _clock.UtcNow;
        var oldStatus = leave.Status;
        leave.Status = LeaveStatus.Cancelled;
        AddAudit(leave, LeaveAuditAction.Cancelled, oldStatus, LeaveStatus.Cancelled, now, new { cancelledBy = "employee" });

        await SaveWithConcurrencyCheckAsync(ct);
        return LeaveRequestDto.FromEntity(leave);
    }

    // ---------- Queries ----------

    public async Task<LeaveBalanceDto> GetBalanceAsync(CancellationToken ct = default)
    {
        var employee = await RequireOwnEmployeeAsync(track: false, ct);
        var pendingAnnual = await PendingAnnualDaysAsync(employee.Id, ct);
        return new LeaveBalanceDto(employee.AnnualLeaveBalance, employee.SickLeaveBalance, pendingAnnual, employee.EmployeeCode, employee.FullName);
    }

    public async Task<List<LeaveRequestDto>> ListMineAsync(CancellationToken ct = default)
    {
        var employeeId = RequireOwnEmployeeId();
        var items = await LeaveWithDetails(track: false)
            .Where(l => l.EmployeeId == employeeId)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(ct);
        return items.Select(LeaveRequestDto.FromEntity).ToList();
    }

    /// <summary>Owner or HR. Other employees get 404 so the existence of the request is not revealed.</summary>
    public async Task<LeaveRequestDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var leave = await LeaveWithDetails(track: false).FirstOrDefaultAsync(l => l.Id == id, ct);
        EnsureCanView(leave, id);
        return LeaveRequestDto.FromEntity(leave!);
    }

    public async Task<PagedResult<LeaveRequestDto>> ListAllAsync(LeaveStatus? status, int page, int pageSize, CancellationToken ct = default)
    {
        RequireHr();

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = LeaveWithDetails(track: false);
        if (status is { } s) query = query.Where(l => l.Status == s);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<LeaveRequestDto>(items.Select(LeaveRequestDto.FromEntity).ToList(), total, page, pageSize);
    }

    public async Task<List<LeaveAuditDto>> GetAuditAsync(Guid id, CancellationToken ct = default)
    {
        var leave = await _db.LeaveRequests.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct);
        EnsureCanView(leave, id);

        var logs = await _db.LeaveAuditLogs.AsNoTracking()
            .Include(a => a.PerformedBy).ThenInclude(u => u!.Employee)
            .Where(a => a.LeaveRequestId == id)
            .OrderBy(a => a.Timestamp)
            .ToListAsync(ct);
        return logs.Select(LeaveAuditDto.FromEntity).ToList();
    }

    // ---------- HR commands ----------

    public Task<LeaveRequestDto> ApproveAsync(Guid id, ReviewLeaveRequest? review, CancellationToken ct = default) =>
        ReviewAsync(id, review, approve: true, ct);

    public Task<LeaveRequestDto> RejectAsync(Guid id, ReviewLeaveRequest? review, CancellationToken ct = default) =>
        ReviewAsync(id, review, approve: false, ct);

    private async Task<LeaveRequestDto> ReviewAsync(Guid id, ReviewLeaveRequest? review, bool approve, CancellationToken ct)
    {
        RequireHr();

        var comment = review?.Comment?.Trim();
        new Validator()
            .Require("comment", comment is null || comment.Length <= MaxCommentLength, $"comment must be at most {MaxCommentLength} characters.")
            .ThrowIfInvalid();
        if (string.IsNullOrEmpty(comment)) comment = null;

        var leave = await LeaveWithDetails(track: true).FirstOrDefaultAsync(l => l.Id == id, ct)
            ?? throw new NotFoundException("Leave request", id);

        if (leave.Status != LeaveStatus.Pending)
            throw new ConflictException($"This leave request is already {leave.Status} and cannot be reviewed again.");

        var employee = leave.Employee!;
        var now = _clock.UtcNow;
        var oldStatus = leave.Status;
        decimal? balanceBefore = null, balanceAfter = null;

        if (approve)
        {
            // Deduct from the matching balance; Unpaid leave never touches a balance.
            switch (leave.LeaveType)
            {
                case LeaveType.Annual:
                    balanceBefore = employee.AnnualLeaveBalance;
                    employee.AnnualLeaveBalance = Deduct(employee.AnnualLeaveBalance, leave.DaysRequested, "annual");
                    balanceAfter = employee.AnnualLeaveBalance;
                    break;
                case LeaveType.Sick:
                    balanceBefore = employee.SickLeaveBalance;
                    employee.SickLeaveBalance = Deduct(employee.SickLeaveBalance, leave.DaysRequested, "sick");
                    balanceAfter = employee.SickLeaveBalance;
                    break;
            }
            employee.UpdatedAt = now;
        }

        // Tracked reviewer (with employee record) so the response can show the reviewer's name.
        var reviewer = await _db.Users.Include(u => u.Employee).FirstOrDefaultAsync(u => u.Id == _currentUser.UserId, ct)
            ?? throw new NotFoundException("User", _currentUser.UserId);

        leave.Status = approve ? LeaveStatus.Approved : LeaveStatus.Rejected;
        leave.ReviewedBy = reviewer;
        leave.ReviewedByUserId = reviewer.Id;
        leave.ReviewedAt = now;
        leave.ReviewerComment = comment;

        AddAudit(leave, approve ? LeaveAuditAction.Approved : LeaveAuditAction.Rejected, oldStatus, leave.Status, now, new
        {
            comment,
            leaveType = leave.LeaveType.ToString(),
            days = leave.DaysRequested,
            balanceBefore,
            balanceAfter
        });

        if (employee.User is not null)
        {
            var verb = approve ? "approved" : "rejected";
            var message = $"Your leave request {FormatRange(leave.StartDate, leave.EndDate)} was {verb}" +
                          (comment is null ? "." : $": {comment}");
            await _notifications.CreateAsync(employee.User.Id, $"Leave request {verb}", message, save: false, ct);
        }

        await SaveWithConcurrencyCheckAsync(ct);
        return LeaveRequestDto.FromEntity(leave);
    }

    // ---------- Rule evaluation ----------

    /// <summary>Shape/format checks (400): required fields and lengths. Date and balance rules live in <see cref="LeaveRules"/>.</summary>
    private static Validator ValidateShape(CreateLeaveRequest request) => new Validator()
        .Require("leaveType", request.LeaveType.HasValue && Enum.IsDefined(request.LeaveType.Value), "leaveType is required (Annual, Sick or Unpaid).")
        .Require("startDate", request.StartDate.HasValue, "startDate is required (yyyy-MM-dd).")
        .Require("endDate", request.EndDate.HasValue, "endDate is required (yyyy-MM-dd).")
        .Require("reason", request.Reason is null || request.Reason.Length <= MaxReasonLength, $"reason must be at most {MaxReasonLength} characters.");

    private async Task<LeaveValidationResult> EvaluateRulesAsync(Employee employee, CreateLeaveRequest request, CancellationToken ct)
    {
        var leaveType = request.LeaveType!.Value;
        var start = request.StartDate!.Value;
        var end = request.EndDate!.Value;
        var rangeIsCoherent = end >= start;

        var context = new LeaveRuleContext(
            Today: _clock.Today,
            WorkingDays: _workingDays.Count(start, end),
            AnnualBalance: employee.AnnualLeaveBalance,
            SickBalance: employee.SickLeaveBalance,
            PendingAnnualDays: leaveType == LeaveType.Annual ? await PendingAnnualDaysAsync(employee.Id, ct) : 0,
            HasOverlap: rangeIsCoherent && await HasOverlapAsync(employee.Id, start, end, ct));

        return LeaveRules.Evaluate(leaveType, start, end, context, _options);
    }

    private static void ThrowIfInvalid(LeaveValidationResult result)
    {
        if (result.IsValid) return;
        var detail = string.Join(" ", result.Errors);
        throw result.Failure switch
        {
            LeaveValidationFailure.Overlap => new ConflictException(detail),
            LeaveValidationFailure.InvalidInput => new ValidationException("request", detail),
            _ => new BusinessRuleException(detail)
        };
    }

    private Task<bool> HasOverlapAsync(Guid employeeId, DateOnly start, DateOnly end, CancellationToken ct) =>
        _db.LeaveRequests.AnyAsync(l =>
            l.EmployeeId == employeeId &&
            (l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.Approved) &&
            l.StartDate <= end && l.EndDate >= start, ct);

    private async Task<decimal> PendingAnnualDaysAsync(Guid employeeId, CancellationToken ct) =>
        await _db.LeaveRequests
            .Where(l => l.EmployeeId == employeeId && l.Status == LeaveStatus.Pending && l.LeaveType == LeaveType.Annual)
            .SumAsync(l => (decimal?)l.DaysRequested, ct) ?? 0m;

    private static decimal Deduct(decimal balance, decimal days, string kind)
    {
        if (balance < days)
            throw new BusinessRuleException($"Cannot approve: the employee's {kind} leave balance ({balance:0.#} days) is lower than the {days:0.#} days requested.");
        return balance - days;
    }

    // ---------- Authorization helpers ----------

    private void RequireHr()
    {
        if (!_currentUser.IsHr) throw new ForbiddenException("This action requires the HR Manager or Admin role.");
    }

    private Guid RequireOwnEmployeeId() =>
        _currentUser.EmployeeId ?? throw new BusinessRuleException("No employee record is linked to your user account, so you cannot manage leave.");

    private async Task<Employee> RequireOwnEmployeeAsync(bool track, CancellationToken ct)
    {
        var id = RequireOwnEmployeeId();
        var query = track ? _db.Employees : _db.Employees.AsNoTracking();
        return await query.FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new BusinessRuleException("No employee record is linked to your user account, so you cannot manage leave.");
    }

    /// <summary>Owner or HR may view; anyone else (and a missing id) gets 404.</summary>
    private void EnsureCanView(LeaveRequest? leave, Guid id)
    {
        if (leave is null || (!_currentUser.IsHr && leave.EmployeeId != _currentUser.EmployeeId))
            throw new NotFoundException("Leave request", id);
    }

    // ---------- Persistence helpers ----------

    private IQueryable<LeaveRequest> LeaveWithDetails(bool track)
    {
        var query = _db.LeaveRequests
            .Include(l => l.Employee).ThenInclude(e => e!.User)
            .Include(l => l.ReviewedBy).ThenInclude(u => u!.Employee);
        return track ? query : query.AsNoTracking();
    }

    private void AddAudit(LeaveRequest leave, LeaveAuditAction action, LeaveStatus? oldStatus, LeaveStatus newStatus, DateTime at, object details)
    {
        _db.LeaveAuditLogs.Add(new LeaveAuditLog
        {
            LeaveRequestId = leave.Id,
            Action = action,
            OldStatus = oldStatus,
            NewStatus = newStatus,
            PerformedByUserId = _currentUser.UserId,
            Timestamp = at,
            Details = JsonSerializer.Serialize(details)
        });
    }

    /// <summary>SaveChanges is atomic; a rowversion mismatch (someone else reviewed/cancelled first) becomes 409.</summary>
    private async Task SaveWithConcurrencyCheckAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("The request was modified by another user. Reload and try again.");
        }
    }

    private static string FormatRange(DateOnly start, DateOnly end) =>
        start == end ? $"on {start:yyyy-MM-dd}" : $"from {start:yyyy-MM-dd} to {end:yyyy-MM-dd}";

    private static string FormatDays(decimal days) => days == 1 ? "1 working day" : $"{days:0.#} working days";
}
