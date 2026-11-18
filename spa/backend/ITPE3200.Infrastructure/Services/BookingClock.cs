namespace ITPE3200.Infrastructure.Services;

// Booking columns remain local time to match current schema, but database is UTC
public sealed class BookingClock(TimeProvider timeProvider, TimeZoneInfo timeZone)
{
    // Windows reports IDs like "W. Europe Standard Time"; show the IANA name (e.g. Europe/Oslo) when one exists.
    public string TimeZoneId { get; } = timeZone.HasIanaId ? timeZone.Id
        : TimeZoneInfo.TryConvertWindowsIdToIanaId(timeZone.Id, System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName, out var iana) ? iana : timeZone.Id;
    public DateTime Now => TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone).DateTime;
    public DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;
}
