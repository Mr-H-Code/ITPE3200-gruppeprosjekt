using ITPE3200.Core.Bookings;

namespace ITPE3200.UnitTests.Bookings;

public sealed class BookingConflictTests
{
    private static readonly DateTime RequestedStart = new(2030, 1, 10, 10, 0, 0);
    private static readonly DateTime RequestedEnd = new(2030, 1, 10, 12, 0, 0);

    // Six positive scenarios: the conflict rule permits the requested booking.
    [Fact]
    public void Allows_a_booking_after_an_earlier_reservation()
    {
        Assert.False(HasConflict(Existing(7, 9)));
    }

    [Fact]
    public void Allows_a_booking_before_a_later_reservation()
    {
        Assert.False(HasConflict(Existing(13, 15)));
    }

    [Fact]
    public void Allows_a_booking_when_the_previous_one_ends_at_its_start()
    {
        Assert.False(HasConflict(Existing(8, 10)));
    }

    [Fact]
    public void Allows_a_booking_when_the_next_one_starts_at_its_end()
    {
        Assert.False(HasConflict(Existing(12, 14)));
    }

    [Fact]
    public void Allows_the_same_time_in_a_different_room()
    {
        Assert.False(HasConflict(Existing(10, 12, roomId: 2)));
    }

    [Fact]
    public void Allows_editing_a_booking_without_conflicting_with_itself()
    {
        Assert.False(HasConflict(Existing(10, 12, bookingId: 7), excludedBookingId: 7));
    }

    // Six negative scenarios: an existing reservation blocks the requested booking.
    [Fact]
    public void Rejects_an_identical_interval_in_the_same_room()
    {
        Assert.True(HasConflict(Existing(10, 12)));
    }

    [Fact]
    public void Rejects_an_overlap_at_the_start()
    {
        Assert.True(HasConflict(Existing(9, 11)));
    }

    [Fact]
    public void Rejects_an_overlap_at_the_end()
    {
        Assert.True(HasConflict(Existing(11, 13)));
    }

    [Fact]
    public void Rejects_an_existing_booking_that_encloses_the_request()
    {
        Assert.True(HasConflict(Existing(9, 13)));
    }

    [Fact]
    public void Rejects_an_existing_booking_inside_the_request()
    {
        Assert.True(HasConflict(Existing(10.5, 11.5)));
    }

    [Fact]
    public void Rejects_another_conflicting_booking_while_editing()
    {
        Assert.True(HasConflict(Existing(10, 12, bookingId: 8), excludedBookingId: 7));
    }

    private static bool HasConflict(Booking existing, int? excludedBookingId = null) =>
        BookingRules.ConflictsWith(1, RequestedStart, RequestedEnd, excludedBookingId).Compile()(existing);

    private static Booking Existing(double startHour, double endHour, int roomId = 1, int bookingId = 1) => new()
    {
        BookingId = bookingId,
        RoomId = roomId,
        StartTime = RequestedStart.Date.AddHours(startHour),
        EndTime = RequestedStart.Date.AddHours(endHour)
    };
}
