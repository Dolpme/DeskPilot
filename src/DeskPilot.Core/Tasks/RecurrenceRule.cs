namespace DeskPilot.Core.Tasks;

public enum RecurrenceFrequency
{
    Daily = 0,
    Weekly = 1,
    Monthly = 2,
    Yearly = 3
}

public sealed record RecurrenceRule
{
    public RecurrenceFrequency Frequency
    {
        get;
    }
    public int Interval
    {
        get;
    }
    public IReadOnlyList<DayOfWeek> DaysOfWeek
    {
        get;
    }
    public int? DayOfMonth
    {
        get;
    }

    private RecurrenceRule(
        RecurrenceFrequency frequency,
        int interval,
        IReadOnlyList<DayOfWeek> daysOfWeek,
        int? dayOfMonth)
    {
        Frequency = frequency;
        Interval = interval;
        DaysOfWeek = daysOfWeek;
        DayOfMonth = dayOfMonth;
    }

    public static RecurrenceRule Create(
        RecurrenceFrequency frequency,
        int interval = 1,
        IEnumerable<DayOfWeek>? daysOfWeek = null,
        int? dayOfMonth = null)
    {
        if (!Enum.IsDefined(frequency))
        {
            throw new ArgumentOutOfRangeException(nameof(frequency));
        }

        if (interval < 1 || interval > 365)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), "Interval must be between 1 and 365.");
        }

        if (dayOfMonth is < 1 or > 31)
        {
            throw new ArgumentOutOfRangeException(nameof(dayOfMonth));
        }

        var days = (daysOfWeek ?? []).Distinct().OrderBy(day => day).ToArray();
        if (frequency == RecurrenceFrequency.Weekly && days.Length == 0)
        {
            throw new ArgumentException("Weekly recurrence requires at least one weekday.", nameof(daysOfWeek));
        }

        if (frequency != RecurrenceFrequency.Weekly && days.Length > 0)
        {
            throw new ArgumentException("Weekdays are only valid for weekly recurrence.", nameof(daysOfWeek));
        }

        if (frequency != RecurrenceFrequency.Monthly && dayOfMonth.HasValue)
        {
            throw new ArgumentException("Day-of-month is only valid for monthly recurrence.", nameof(dayOfMonth));
        }

        return new RecurrenceRule(frequency, interval, days, dayOfMonth);
    }
}
