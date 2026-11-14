using ITPE3200.Core.Bookings;

namespace ITPE3200.UnitTests.Bookings;

public sealed class BookingSlotTests
{
    [Theory]
    [InlineData(1, 8, 10)]
    [InlineData(2, 10, 12)]
    [InlineData(3, 12, 14)]
    [InlineData(4, 14, 16)]
    [InlineData(5, 16, 18)]
    public void Each_slot_preserves_the_date_and_maps_to_its_two_hour_window(int slot, int startHour, int endHour)
    {
        var date = new DateOnly(2032, 2, 29);

        var window = BookingRules.GetSlot(date, slot);

        Assert.Equal(new DateTime(2032, 2, 29, startHour, 0, 0), window.Start);
        Assert.Equal(new DateTime(2032, 2, 29, endHour, 0, 0), window.End);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Rejects_a_slot_outside_the_supported_range(int slot)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BookingRules.GetSlot(new DateOnly(2032, 2, 29), slot));
    }
}
