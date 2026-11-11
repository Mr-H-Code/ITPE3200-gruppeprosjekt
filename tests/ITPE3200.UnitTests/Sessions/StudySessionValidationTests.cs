using System.ComponentModel.DataAnnotations;
using ITPE3200.Core.Sessions;

namespace ITPE3200.UnitTests.Sessions;

public sealed class StudySessionValidationTests
{
    [Fact]
    public void Valid_study_session_has_no_validation_errors()
    {
        var session = new StudySession
        {
            Title = "Matteøving",
            Subject = "Matematikk",
            StartTime = new DateTime(2030, 5, 10, 10, 0, 0),
            EndTime = new DateTime(2030, 5, 10, 12, 0, 0)
        };

        Assert.Empty(Validate(session));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Title_is_required(string? title)
    {
        var session = CreateValidSession();
        session.Title = title!;

        var errors = Validate(session);

        Assert.Contains(errors, error =>
            error.MemberNames.Contains(nameof(StudySession.Title)));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Subject_is_required(string? subject)
    {
        var session = CreateValidSession();
        session.Subject = subject!;

        var errors = Validate(session);

        Assert.Contains(errors, error =>
            error.MemberNames.Contains(nameof(StudySession.Subject)));
    }

    [Fact]
    public void Title_cannot_be_longer_than_100_characters()
    {
        var session = CreateValidSession();
        session.Title = new string('A', 101);

        var errors = Validate(session);

        Assert.Contains(errors, error =>
            error.MemberNames.Contains(nameof(StudySession.Title)));
    }

    private static StudySession CreateValidSession() => new()
    {
        Title = "Matteøving",
        Subject = "Matematikk",
        StartTime = new DateTime(2030, 5, 10, 10, 0, 0),
        EndTime = new DateTime(2030, 5, 10, 12, 0, 0)
    };

    private static List<ValidationResult> Validate(StudySession session)
    {
        var errors = new List<ValidationResult>();

        Validator.TryValidateObject(
            session,
            new ValidationContext(session),
            errors,
            validateAllProperties: true);

        return errors;
    }
}