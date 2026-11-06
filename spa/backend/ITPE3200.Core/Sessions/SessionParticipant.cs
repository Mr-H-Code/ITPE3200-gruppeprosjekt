using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Core.Sessions;

public class SessionParticipant
{
    public int SessionParticipantId { get; set; }

    public int StudySessionId { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    public DateTime JoinedAt { get; set; } = DateTime.Now;

    public StudySession StudySession { get; set; } = null!;
}
