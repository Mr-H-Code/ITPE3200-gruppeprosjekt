using System.ComponentModel.DataAnnotations;
using ITPE3200.Core.Sessions;

namespace ITPE3200.UnitTests.Sessions;

public sealed class SessionMessageValidationTests
{
    [Fact]
    public void Valid_message_has_no_validation_errors()
    {
        var message = new SessionMessage
        {
            UserId = "student-123",
            Content = "Hei, skal vi møtes klokka 10?"
        };

        Assert.Empty(Validate(message));
    }

    [Fact]
    public void Message_content_is_required()
    {
        var message = new SessionMessage
        {
            UserId = "student-123",
            Content = ""
        };

        var errors = Validate(message);

        Assert.Contains(errors, error =>
            error.MemberNames.Contains(nameof(SessionMessage.Content)));
    }

    [Fact]
    public void Message_content_cannot_exceed_1000_characters()
    {
        var message = new SessionMessage
        {
            UserId = "student-123",
            Content = new string('A', 1001)
        };

        var errors = Validate(message);

        Assert.Contains(errors, error =>
            error.MemberNames.Contains(nameof(SessionMessage.Content)));
    }

    private static List<ValidationResult> Validate(SessionMessage message)
    {
        var errors = new List<ValidationResult>();

        Validator.TryValidateObject(
            message,
            new ValidationContext(message),
            errors,
            validateAllProperties: true);

        return errors;
    }
}