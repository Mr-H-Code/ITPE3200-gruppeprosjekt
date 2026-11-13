using ITPE3200.Core.Bookings;

namespace Subapp2.UnitTests;

public sealed class BookingRulesTests
{
    [Theory]
    [InlineData(1, 8)]
    [InlineData(2, 10)]
    [InlineData(3, 12)]
    [InlineData(4, 14)]
    [InlineData(5, 16)]
    public void GetSlot_returns_the_expected_two_hour_slot(int timeSlot, int expectedStartHour)
    {
        var date = new DateOnly(2030, 1, 10);

        var (start, end) = BookingRules.GetSlot(date, timeSlot);

        Assert.Equal(date.ToDateTime(new TimeOnly(expectedStartHour, 0)), start);
        Assert.Equal(start.AddHours(2), end);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void GetSlot_rejects_slots_outside_the_supported_range(int timeSlot)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BookingRules.GetSlot(new DateOnly(2030, 1, 10), timeSlot));
    }

    [Fact]
    public void ConflictsWith_detects_overlapping_bookings_in_the_same_room()
    {
        var start = new DateTime(2030, 1, 10, 10, 0, 0);
        var end = start.AddHours(2);
        var booking = new Booking
        {
            BookingId = 3,
            RoomId = 7,
            StartTime = start.AddMinutes(30),
            EndTime = end.AddMinutes(30)
        };

        var conflicts = BookingRules.ConflictsWith(7, start, end).Compile();

        Assert.True(conflicts(booking));
    }

    [Fact]
    public void ConflictsWith_allows_adjacent_bookings_and_bookings_in_other_rooms()
    {
        var start = new DateTime(2030, 1, 10, 10, 0, 0);
        var end = start.AddHours(2);
        var adjacentBooking = new Booking
        {
            BookingId = 3,
            RoomId = 7,
            StartTime = end,
            EndTime = end.AddHours(2)
        };
        var otherRoomBooking = new Booking
        {
            BookingId = 4,
            RoomId = 8,
            StartTime = start,
            EndTime = end
        };
        var conflicts = BookingRules.ConflictsWith(7, start, end).Compile();

        Assert.False(conflicts(adjacentBooking));
        Assert.False(conflicts(otherRoomBooking));
    }
}
