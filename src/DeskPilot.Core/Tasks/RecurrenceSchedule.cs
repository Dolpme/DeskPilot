namespace DeskPilot.Core.Tasks;

public static class RecurrenceSchedule
{
    public static DateTimeOffset Next(RecurrenceRule rule, DateTimeOffset anchor, DateTimeOffset after)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (after < anchor)
            return anchor;
        if (rule.Frequency == RecurrenceFrequency.Weekly)
        {
            var start = anchor.Date.AddDays(-(((int)anchor.DayOfWeek + 6) % 7));
            var candidate = anchor.AddDays(Math.Max(1, Math.Floor((after - anchor).TotalDays)));
            for (var i = 0; i < 7 * (rule.Interval + 1); i++, candidate = candidate.AddDays(1))
                if (candidate > after && ((candidate.Date - start).Days / 7) % rule.Interval == 0 && rule.DaysOfWeek.Contains(candidate.DayOfWeek))
                    return candidate;
            throw new InvalidOperationException("No valid weekly occurrence.");
        }
        var step = rule.Frequency switch
        {
            RecurrenceFrequency.Daily => Math.Max(1, (int)((after - anchor).TotalDays / rule.Interval)),
            RecurrenceFrequency.Monthly => Math.Max(1, ((after.Year - anchor.Year) * 12 + after.Month - anchor.Month) / rule.Interval),
            RecurrenceFrequency.Yearly => Math.Max(1, (after.Year - anchor.Year) / rule.Interval),
            _ => throw new ArgumentOutOfRangeException(nameof(rule))
        };
        while (true)
        {
            var count = checked(step * rule.Interval);
            var next = rule.Frequency switch
            {
                RecurrenceFrequency.Daily => anchor.AddDays(count),
                RecurrenceFrequency.Monthly => anchor.AddMonths(count),
                _ => anchor.AddYears(count)
            };
            if (rule.Frequency == RecurrenceFrequency.Monthly && rule.DayOfMonth is int day)
                next = new DateTimeOffset(next.Year, next.Month, Math.Min(day, DateTime.DaysInMonth(next.Year, next.Month)), next.Hour, next.Minute, next.Second, next.Offset);
            if (next > after)
                return next;
            step++;
        }
    }
}
