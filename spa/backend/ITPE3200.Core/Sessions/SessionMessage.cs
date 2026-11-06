using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Core.Sessions;

public class SessionMessage
{
    public int SessionMessageId { get; set; }

    public int StudySessionId { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    [Required, StringLength(1000)]
    public string Content { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public StudySession StudySession { get; set; } = null!;
}
