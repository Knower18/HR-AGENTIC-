namespace HrAssistant.Application.Leave;

/// <summary>
/// Leave policy knobs bound from the "Leave" configuration section (see appsettings.json).
/// Defaults follow the company handbook: Sunday–Thursday work week, at most 30 consecutive days per request.
/// </summary>
public class LeaveOptions
{
    public const string SectionName = "Leave";

    /// <summary>Comma-separated <see cref="DayOfWeek"/> names that do not count as working days.</summary>
    public string WeekendDays { get; set; } = "Friday,Saturday";

    /// <summary>Maximum calendar span (inclusive) of a single request.</summary>
    public int MaxConsecutiveDays { get; set; } = 30;

    /// <summary>Minimum number of days between today and the start date. 0 = a request may start today.</summary>
    public int MinNoticeDays { get; set; } = 0;
}
