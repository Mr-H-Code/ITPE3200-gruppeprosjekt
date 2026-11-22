using System.ComponentModel.DataAnnotations;
using ITPE3200.Web.Models;

namespace ITPE3200.UnitTests.Bookings;

public sealed class BookingInputTests
{
    [Fact]
    public void Incomplete_form_identifies_each_invalid_field()
    {
        var input = new BookingInput { Subject = "   ", TimeSlot = 6 };
        var errors = Validate(input);
        Assert.Equal(new[] { "Date", "RoomId", "Subject", "TimeSlot", "Topic" },
            errors.SelectMany(error => error.MemberNames).Order());
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Subject_and_topic_enforce_the_form_length_limit(int length, bool valid)
    {
        var input = new BookingInput
        {
            RoomId = 1, TimeSlot = 1, Date = new DateOnly(2030, 1, 1),
            Subject = new string('s', length), Topic = new string('t', length)
        };
        var errors = Validate(input);
        if (valid)
            Assert.Empty(errors);
        else
            Assert.Equal(new[] { "Subject", "Topic" }, errors.SelectMany(error => error.MemberNames).Order());
    }

    private static List<ValidationResult> Validate(BookingInput input)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(input, new ValidationContext(input), errors, validateAllProperties: true);
        return errors;
    }
}
