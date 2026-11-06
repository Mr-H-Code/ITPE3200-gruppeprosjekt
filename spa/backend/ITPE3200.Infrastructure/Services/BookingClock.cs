namespace ITPE3200.Infrastructure.Services;

// Booking columns remain local time to match current schema, but database is UTC
public sealed class BookingClock(TimeProvider timeProvider, TimeZoneInfo timeZone)
{
    public string TimeZoneId => timeZone.Id;
    public DateTime Now => TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone).DateTime;
    public DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;
}
