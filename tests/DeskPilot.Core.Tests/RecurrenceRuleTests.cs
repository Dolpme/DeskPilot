using DeskPilot.Core.Tasks;

namespace DeskPilot.Core.Tests;

public sealed class RecurrenceRuleTests
{
    [Fact]
    public void WeeklyRecurrenceRequiresAtLeastOneDay()
    {
        Assert.Throws<ArgumentException>(() => RecurrenceRule.Create(RecurrenceFrequency.Weekly));
    }

    [Fact]
    public void WeeklyRecurrenceNormalizesAndDeduplicatesDays()
    {
        var rule = RecurrenceRule.Create(RecurrenceFrequency.Weekly, 1, [DayOfWeek.Monday, DayOfWeek.Monday, DayOfWeek.Friday]);

        Assert.Equal(new[] { DayOfWeek.Monday, DayOfWeek.Friday }, rule.DaysOfWeek);
    }

    [Fact]
    public void MonthlyDayMustBeInRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RecurrenceRule.Create(RecurrenceFrequency.Monthly, dayOfMonth: 32));
    }
}
