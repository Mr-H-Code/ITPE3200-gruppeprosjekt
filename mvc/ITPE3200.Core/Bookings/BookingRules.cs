using System.Linq.Expressions;

namespace ITPE3200.Core.Bookings;

public static class BookingRules
{
    public static (DateTime Start, DateTime End) GetSlot(DateOnly date, int timeSlot)
    {
        if (timeSlot is < 1 or > 5)
            throw new ArgumentOutOfRangeException(nameof(timeSlot), "Choose a slot from 1 to 5.");

        // Slots start at 08:00, 10:00, 12:00, 14:00 and 16:00, in server-local time.
        var start = date.ToDateTime(new TimeOnly(6 + 2 * timeSlot, 0));
        return (start, start.AddHours(2));
    }

    // EF can translate this expression to SQL; unit tests can compile and run it directly.
    public static Expression<Func<Booking, bool>> ConflictsWith(
        int roomId, DateTime start, DateTime end, int? excludedBookingId = null) =>
        booking => booking.BookingId != (excludedBookingId ?? 0) &&
                   booking.RoomId == roomId && booking.StartTime < end && booking.EndTime > start;
}
