namespace Northgate.Policies.Api.Infrastructure;

/// <summary>"Today" is the calendar date in Europe/London; timestamps are UTC (Assumptions).</summary>
public interface IBusinessCalendar
{
    DateOnly Today { get; }
    DateTime UtcNow { get; }
}

public sealed class BusinessCalendar(TimeProvider time) : IBusinessCalendar
{
    private static readonly TimeZoneInfo London = ResolveLondon();

    public DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(UtcNow, London));

    private static TimeZoneInfo ResolveLondon()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time");
        }
    }
}
