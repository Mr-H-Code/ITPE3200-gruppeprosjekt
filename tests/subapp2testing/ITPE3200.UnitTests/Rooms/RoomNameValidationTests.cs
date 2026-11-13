using System.ComponentModel.DataAnnotations;
using ITPE3200.Core.Rooms;

namespace ITPE3200.UnitTests.Rooms;

public sealed class RoomNameValidationTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Name_cannot_be_empty_or_whitespace(string name)
    {
        var room = CreateRoom();
        room.Name = name;

        var errors = Validate(room);

        Assert.Contains(errors, error =>
            error.MemberNames.Contains(nameof(Room.Name)));
    }

    [Fact]
    public void Name_cannot_be_longer_than_100_characters()
    {
        var room = CreateRoom();
        room.Name = new string('R', 101);

        var errors = Validate(room);

        Assert.Contains(errors, error =>
            error.MemberNames.Contains(nameof(Room.Name)));
    }

    [Fact]
    public void Name_accepts_100_characters()
    {
        var room = CreateRoom();
        room.Name = new string('R', 100);

        Assert.Empty(Validate(room));
    }

    private static Room CreateRoom() => new()
    {
        Name = "Lesesal",
        Floor = 2,
        Capacity = 30
    };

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
