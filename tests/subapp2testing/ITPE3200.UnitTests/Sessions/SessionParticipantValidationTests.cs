using System.ComponentModel.DataAnnotations;
using ITPE3200.Core.Sessions;

namespace ITPE3200.UnitTests.Sessions;

public sealed class SessionParticipantValidationTests
{
    [Fact]
    public void Participant_with_user_id_has_no_validation_errors()
    {
        var participant = new SessionParticipant
        {
            UserId = "student-123"
        };

        Assert.Empty(Validate(participant));
    }

    [Fact]
    public void User_id_is_required()
    {
        var participant = new SessionParticipant
        {
            UserId = ""
        };

        var errors = Validate(participant);

        Assert.Contains(errors, error =>
            error.MemberNames.Contains(nameof(SessionParticipant.UserId)));
    }

    private static List<ValidationResult> Validate(SessionParticipant participant)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(
            participant, new ValidationContext(participant), errors,
            validateAllProperties: true);

        return errors;
    }
}
