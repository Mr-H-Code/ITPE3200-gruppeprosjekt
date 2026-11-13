using System.ComponentModel.DataAnnotations;
using ITPE3200.Core.Rooms;

namespace ITPE3200.UnitTests.Rooms;

public sealed class RoomBoundaryValidationTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(100, 1000)]
    public void Room_accepts_boundary_values_for_floor_and_capacity(
        int floor,
        int capacity)
    {
        var room = new Room
        {
            Name = "Lesesal",
            Floor = floor,
            Capacity = capacity
        };

        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(
            room,
            new ValidationContext(room),
            errors,
            validateAllProperties: true);

        Assert.Empty(errors);
    }
}