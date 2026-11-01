using DeskPilot.Core.Tasks;

namespace DeskPilot.Core.Tests;

public sealed class RecurrenceScheduleTests
{
    [Theory]
    [InlineData(RecurrenceFrequency.Daily, "2026-01-31T09:00:00+08:00", "2026-02-01T09:00:00+08:00")]
    [InlineData(RecurrenceFrequency.Monthly, "2026-01-31T09:00:00+08:00", "2026-02-28T09:00:00+08:00")]
    [InlineData(RecurrenceFrequency.Yearly, "2024-02-29T09:00:00+08:00", "2025-02-28T09:00:00+08:00")]
    public void Next_ClampsCalendarBoundary(RecurrenceFrequency frequency, string from, string expected)
    {
        var anchor = DateTimeOffset.Parse(from);
        Assert.Equal(DateTimeOffset.Parse(expected), RecurrenceSchedule.Next(RecurrenceRule.Create(frequency), anchor, anchor));
    }

    [Fact]
    public void Weekly_RespectsSelectedDaysAndTwoWeekInterval()
    {
        var anchor = DateTimeOffset.Parse("2026-11-02T09:00:00+08:00");
        var rule = RecurrenceRule.Create(RecurrenceFrequency.Weekly, 2, [DayOfWeek.Monday, DayOfWeek.Friday]);
        Assert.Equal(DateTimeOffset.Parse("2026-11-06T09:00:00+08:00"), RecurrenceSchedule.Next(rule, anchor, anchor));
        Assert.Equal(DateTimeOffset.Parse("2026-11-16T09:00:00+08:00"), RecurrenceSchedule.Next(rule, anchor, anchor.AddDays(4)));
    }

    [Fact]
    public void OverdueDaily_SkipsMissedOccurrences()
    {
        var anchor = DateTimeOffset.Parse("2026-01-01T09:00:00Z");
        Assert.Equal(DateTimeOffset.Parse("2026-04-02T09:00:00Z"), RecurrenceSchedule.Next(RecurrenceRule.Create(RecurrenceFrequency.Daily), anchor, DateTimeOffset.Parse("2026-04-01T12:00:00Z")));
    }
}
