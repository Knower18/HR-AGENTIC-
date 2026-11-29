using HrAssistant.Application.Leave;
using HrAssistant.Domain;

namespace HrAssistant.Tests.Unit;

/// <summary>Pure rule evaluation (no database). The integration tests cover the same rules end-to-end.</summary>
public class LeaveRulesTests
{
    private static readonly DateOnly Today = new(2026, 11, 1);            // Sunday
    private static readonly DateOnly NextSunday = new(2026, 11, 8);
    private static readonly LeaveOptions Options = new();                 // Fri/Sat weekend, 30 days, no notice

    private static LeaveRuleContext Context(decimal workingDays, decimal annual = 21, decimal sick = 10, decimal pending = 0, bool overlap = false) =>
        new(Today, workingDays, annual, sick, pending, overlap);

    [Fact]
    public void Valid_annual_request_passes_and_reports_available_balance()
    {
        var result = LeaveRules.Evaluate(LeaveType.Annual, NextSunday, NextSunday.AddDays(2), Context(3, annual: 21, pending: 4), Options);

        result.IsValid.Should().BeTrue();
        result.Failure.Should().Be(LeaveValidationFailure.None);
        result.WorkingDays.Should().Be(3);
        result.AvailableBalance.Should().Be(17);   // 21 − 4 pending
        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void End_before_start_is_a_rule_violation()
    {
        var result = LeaveRules.Evaluate(LeaveType.Annual, NextSunday.AddDays(3), NextSunday, Context(0), Options);

        result.IsValid.Should().BeFalse();
        result.Failure.Should().Be(LeaveValidationFailure.RuleViolation);
        result.Errors.Should().ContainSingle().Which.Should().Contain("before start date");
    }

    [Fact]
    public void Start_in_the_past_is_rejected()
    {
        var result = LeaveRules.Evaluate(LeaveType.Annual, Today.AddDays(-1), Today.AddDays(1), Context(2), Options);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Contains("in the past"));
    }

    [Fact]
    public void Start_today_is_allowed_when_no_notice_is_required()
    {
        var result = LeaveRules.Evaluate(LeaveType.Annual, Today, Today.AddDays(1), Context(2), Options);
        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Minimum_notice_is_enforced_when_configured()
    {
        var options = new LeaveOptions { MinNoticeDays = 3 };

        LeaveRules.Evaluate(LeaveType.Annual, Today.AddDays(2), Today.AddDays(2), Context(1), options).IsValid.Should().BeFalse();
        LeaveRules.Evaluate(LeaveType.Annual, Today.AddDays(3), Today.AddDays(3), Context(1), options).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Longer_than_max_consecutive_days_is_rejected()
    {
        var result = LeaveRules.Evaluate(LeaveType.Unpaid, NextSunday, NextSunday.AddDays(30), Context(23), Options); // 31 calendar days

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle().Which.Should().Contain("at most 30 consecutive days");
    }

    [Fact]
    public void Weekend_only_range_has_no_working_days()
    {
        var friday = new DateOnly(2026, 11, 13);
        var result = LeaveRules.Evaluate(LeaveType.Annual, friday, friday.AddDays(1), Context(0), Options);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle().Which.Should().Contain("no working days");
    }

    [Fact]
    public void Insufficient_annual_balance_message_names_available_and_requested()
    {
        var result = LeaveRules.Evaluate(LeaveType.Annual, NextSunday, NextSunday.AddDays(3), Context(4, annual: 2), Options);

        result.IsValid.Should().BeFalse();
        result.Failure.Should().Be(LeaveValidationFailure.RuleViolation);
        result.AvailableBalance.Should().Be(2);
        result.Errors.Should().ContainSingle().Which.Should().Be("Insufficient annual leave balance: 2 days available, 4 requested.");
    }

    [Fact]
    public void Pending_annual_days_are_reserved_against_the_balance()
    {
        // 5 balance − 3 pending = 2 available, 3 requested → rejected even though raw balance ≥ 3.
        var result = LeaveRules.Evaluate(LeaveType.Annual, NextSunday, NextSunday.AddDays(2), Context(3, annual: 5, pending: 3), Options);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle().Which.Should().Contain("2 days available (5 balance minus 3 pending), 3 requested");
    }

    [Fact]
    public void Sick_leave_checks_sick_balance_and_unpaid_checks_nothing()
    {
        LeaveRules.Evaluate(LeaveType.Sick, NextSunday, NextSunday.AddDays(2), Context(3, sick: 2), Options)
            .Errors.Should().ContainSingle().Which.Should().Contain("Insufficient sick leave balance");

        LeaveRules.Evaluate(LeaveType.Unpaid, NextSunday, NextSunday.AddDays(2), Context(3, annual: 0, sick: 0), Options)
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public void Overlap_is_reported_as_conflict_only_when_other_rules_pass()
    {
        var overlapOnly = LeaveRules.Evaluate(LeaveType.Annual, NextSunday, NextSunday.AddDays(2), Context(3, overlap: true), Options);
        overlapOnly.IsValid.Should().BeFalse();
        overlapOnly.Failure.Should().Be(LeaveValidationFailure.Overlap);
        overlapOnly.Errors.Should().ContainSingle().Which.Should().Contain("overlaps");

        // Business-rule problems take precedence over the overlap (422 before 409).
        var both = LeaveRules.Evaluate(LeaveType.Annual, NextSunday, NextSunday.AddDays(3), Context(4, annual: 1, overlap: true), Options);
        both.Failure.Should().Be(LeaveValidationFailure.RuleViolation);
    }
}
