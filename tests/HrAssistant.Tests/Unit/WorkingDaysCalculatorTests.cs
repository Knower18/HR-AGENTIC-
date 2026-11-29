using HrAssistant.Application.Leave;
using Microsoft.Extensions.Options;

namespace HrAssistant.Tests.Unit;

public class WorkingDaysCalculatorTests
{
    private static WorkingDaysCalculator Create(string weekend = "Friday,Saturday") =>
        new(Options.Create(new LeaveOptions { WeekendDays = weekend }));

    [Fact]
    public void Sunday_to_Thursday_is_five_working_days_with_fri_sat_weekend()
    {
        var calc = Create();
        var sunday = new DateOnly(2026, 11, 8);
        sunday.DayOfWeek.Should().Be(DayOfWeek.Sunday);

        calc.Count(sunday, new DateOnly(2026, 11, 12)).Should().Be(5);
    }

    [Fact]
    public void Friday_to_Saturday_range_has_zero_working_days()
    {
        var calc = Create();
        var friday = new DateOnly(2026, 11, 13);
        friday.DayOfWeek.Should().Be(DayOfWeek.Friday);

        calc.Count(friday, friday.AddDays(1)).Should().Be(0);
    }

    [Fact]
    public void Bounds_are_inclusive_and_a_single_working_day_counts_as_one()
    {
        var calc = Create();
        var thursday = new DateOnly(2026, 11, 12);

        calc.Count(thursday, thursday).Should().Be(1);
        // Thu → next Sun: Thu + Sun are working days, Fri + Sat are not.
        calc.Count(thursday, thursday.AddDays(3)).Should().Be(2);
    }

    [Fact]
    public void Full_week_counts_five_days_and_two_weeks_count_ten()
    {
        var calc = Create();
        var sunday = new DateOnly(2026, 11, 8);

        calc.Count(sunday, sunday.AddDays(6)).Should().Be(5);
        calc.Count(sunday, sunday.AddDays(13)).Should().Be(10);
    }

    [Fact]
    public void End_before_start_returns_zero()
    {
        var calc = Create();
        calc.Count(new DateOnly(2026, 11, 12), new DateOnly(2026, 11, 8)).Should().Be(0);
    }

    [Fact]
    public void Weekend_configuration_is_honoured()
    {
        var calc = Create("Saturday,Sunday");
        var monday = new DateOnly(2026, 11, 9);
        monday.DayOfWeek.Should().Be(DayOfWeek.Monday);

        calc.WeekendDays.Should().BeEquivalentTo(new[] { DayOfWeek.Saturday, DayOfWeek.Sunday });
        calc.Count(monday, monday.AddDays(6)).Should().Be(5);   // Mon–Sun
        calc.IsWorkingDay(new DateOnly(2026, 11, 13)).Should().BeTrue(); // Friday works in a Mon–Fri week
    }

    [Fact]
    public void Unknown_day_name_in_configuration_fails_fast()
    {
        var act = () => Create("Friday,Funday");
        act.Should().Throw<InvalidOperationException>().WithMessage("*Funday*");
    }
}
