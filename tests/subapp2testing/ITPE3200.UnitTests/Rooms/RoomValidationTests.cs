using System.ComponentModel.DataAnnotations;
using ITPE3200.Core.Rooms;

namespace ITPE3200.UnitTests.Rooms;

public sealed class RoomValidationTests
{
    [Fact]
    public void Valid_room_has_no_validation_errors()
    {
        var room = new Room
        {
            Name = "Rom",
            Floor = 2,
            Capacity = 30
        };

        var errors = Validate(room);

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Floor_must_be_between_0_and_100(int floor)
    {
        var room = new Room
        {
            Name = "Rom",
            Floor = floor,
            Capacity = 30
        };

        var errors = Validate(room);

        Assert.Contains(errors, error =>
            error.MemberNames.Contains(nameof(Room.Floor)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1001)]
    public void Capacity_must_be_between_1_and_1000(int capacity)
    {
        var room = new Room
        {
            Name = "Rom",
            Floor = 2,
            Capacity = capacity
        };

        var errors = Validate(room);

        Assert.Contains(errors, error =>
            error.MemberNames.Contains(nameof(Room.Capacity)));
    }

    private static List<ValidationResult> Validate(Room room)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(
            room,
            new ValidationContext(room),
            errors,
            validateAllProperties: true);

        return errors;
    }
}
