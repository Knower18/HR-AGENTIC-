using Microsoft.Extensions.Options;

namespace HrAssistant.Application.Leave;

/// <summary>
/// Counts working days between two dates (both inclusive), skipping the configured weekend days.
/// Public holidays are deliberately out of scope for this assessment.
/// </summary>
public class WorkingDaysCalculator
{
    private readonly HashSet<DayOfWeek> _weekend;

    public WorkingDaysCalculator(IOptions<LeaveOptions> options)
    {
        _weekend = ParseWeekend(options.Value.WeekendDays);
    }

    public IReadOnlySet<DayOfWeek> WeekendDays => _weekend;

    public bool IsWorkingDay(DateOnly date) => !_weekend.Contains(date.DayOfWeek);

    /// <summary>Returns 0 when <paramref name="end"/> is before <paramref name="start"/> or the range contains only weekend days.</summary>
    public int Count(DateOnly start, DateOnly end)
    {
        if (end < start) return 0;

        var days = 0;
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            if (IsWorkingDay(d)) days++;
        }
        return days;
    }

    private static HashSet<DayOfWeek> ParseWeekend(string? configured)
    {
        var set = new HashSet<DayOfWeek>();
        foreach (var token in (configured ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Enum.TryParse<DayOfWeek>(token, ignoreCase: true, out var day))
                set.Add(day);
            else
                throw new InvalidOperationException($"Leave:WeekendDays contains an unknown day name '{token}'.");
        }
        return set;
    }
}
