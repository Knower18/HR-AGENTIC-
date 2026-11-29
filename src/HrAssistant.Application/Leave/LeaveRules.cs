using HrAssistant.Domain;

namespace HrAssistant.Application.Leave;

/// <summary>
/// Facts the rules need; gathered by <see cref="LeaveService"/> from the clock, calculator and database.
/// <see cref="PendingAnnualDays"/> = annual days in the employee's other Pending requests; they are reserved against the balance.
/// </summary>
public sealed record LeaveRuleContext(
    DateOnly Today,
    decimal WorkingDays,
    decimal AnnualBalance,
    decimal SickBalance,
    decimal PendingAnnualDays,
    bool HasOverlap);

/// <summary>
/// Pure business rules for a new leave request (no I/O, unit-testable). Rules, in order:
///  1. startDate ≤ endDate
///  2. startDate ≥ today (+ MinNoticeDays)
///  3. calendar span ≤ MaxConsecutiveDays
///  4. at least one working day (a weekend-only range is invalid)
///  5. Annual: (balance − pending annual days) ≥ working days; Sick: balance ≥ working days; Unpaid: no balance check
///  6. no overlap with an existing Pending/Approved request
/// Rules 1–5 are business-rule violations (422); rule 6 is a conflict (409). All failing messages are collected so the
/// caller (or the AI assistant) can show them in one go; <see cref="LeaveValidationResult.Failure"/> is the most severe one.
/// </summary>
public static class LeaveRules
{
    public static LeaveValidationResult Evaluate(LeaveType leaveType, DateOnly start, DateOnly end, LeaveRuleContext ctx, LeaveOptions options)
    {
        var errors = new List<string>();

        if (end < start)
            errors.Add($"End date {end:yyyy-MM-dd} is before start date {start:yyyy-MM-dd}.");

        var earliestStart = ctx.Today.AddDays(Math.Max(0, options.MinNoticeDays));
        if (start < earliestStart)
        {
            errors.Add(options.MinNoticeDays > 0
                ? $"Start date must be at least {options.MinNoticeDays} day(s) from today ({earliestStart:yyyy-MM-dd} or later)."
                : $"Start date {start:yyyy-MM-dd} is in the past; leave must start today ({ctx.Today:yyyy-MM-dd}) or later.");
        }

        var rangeIsCoherent = end >= start;
        if (rangeIsCoherent)
        {
            var calendarDays = end.DayNumber - start.DayNumber + 1;
            if (calendarDays > options.MaxConsecutiveDays)
                errors.Add($"A single request may cover at most {options.MaxConsecutiveDays} consecutive days ({calendarDays} requested).");

            if (ctx.WorkingDays <= 0)
                errors.Add("The selected range contains no working days (weekend only).");
        }

        var available = leaveType switch
        {
            LeaveType.Annual => ctx.AnnualBalance - ctx.PendingAnnualDays,
            LeaveType.Sick => ctx.SickBalance,
            _ => 0m
        };

        if (rangeIsCoherent && ctx.WorkingDays > 0)
        {
            switch (leaveType)
            {
                case LeaveType.Annual when available < ctx.WorkingDays:
                    errors.Add(ctx.PendingAnnualDays > 0
                        ? $"Insufficient annual leave balance: {Fmt(available)} days available ({Fmt(ctx.AnnualBalance)} balance minus {Fmt(ctx.PendingAnnualDays)} pending), {Fmt(ctx.WorkingDays)} requested."
                        : $"Insufficient annual leave balance: {Fmt(available)} days available, {Fmt(ctx.WorkingDays)} requested.");
                    break;
                case LeaveType.Sick when available < ctx.WorkingDays:
                    errors.Add($"Insufficient sick leave balance: {Fmt(available)} days available, {Fmt(ctx.WorkingDays)} requested.");
                    break;
            }
        }

        if (errors.Count > 0)
            return new LeaveValidationResult(false, ctx.WorkingDays, available, errors, LeaveValidationFailure.RuleViolation);

        if (ctx.HasOverlap)
        {
            errors.Add($"You already have a pending or approved leave request that overlaps {start:yyyy-MM-dd} – {end:yyyy-MM-dd}.");
            return new LeaveValidationResult(false, ctx.WorkingDays, available, errors, LeaveValidationFailure.Overlap);
        }

        return LeaveValidationResult.Valid(ctx.WorkingDays, available);
    }

    private static string Fmt(decimal d) => d.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
}
