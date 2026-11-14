using System.ComponentModel.DataAnnotations;
using ITPE3200.Core.Sessions;

namespace ITPE3200.UnitTests.Sessions;

public sealed class SessionMessageValidationTests
{
    [Fact]
    public void Valid_message_has_no_validation_errors()
    {
        var message = CreateValidMessage();

        Assert.Empty(Validate(message));
    }

    [Fact]
    public void Content_is_required()
    {
        var message = CreateValidMessage();
        message.Content = "";

        Assert.Contains(Validate(message), error =>
            error.MemberNames.Contains(nameof(SessionMessage.Content)));
    }

    [Fact]
    public void User_id_is_required()
    {
        var message = CreateValidMessage();
        message.UserId = "";

        Assert.Contains(Validate(message), error =>
            error.MemberNames.Contains(nameof(SessionMessage.UserId)));
    }

    [Fact]
    public void Content_cannot_exceed_1000_characters()
    {
        var message = CreateValidMessage();
        message.Content = new string('A', 1001);

        Assert.Contains(Validate(message), error =>
            error.MemberNames.Contains(nameof(SessionMessage.Content)));
    }

    [Fact]
    public void Content_accepts_1000_characters()
    {
        var message = CreateValidMessage();
        message.Content = new string('A', 1000);

        Assert.Empty(Validate(message));
    }

    private static SessionMessage CreateValidMessage() => new()
    {
        UserId = "student-123",
        Content = "Hei!"
    };

    private static List<ValidationResult> Validate(SessionMessage message)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(
            message, new ValidationContext(message), errors,
            validateAllProperties: true);

        return errors;
    }
}
