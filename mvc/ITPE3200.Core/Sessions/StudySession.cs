namespace ITPE3200.Core.Sessions;

public class StudySession
{
	public int StudySessionId { get; set; }

	public string Title { get; set; } = string.Empty;

	public string Subject { get; set; } = string.Empty;

	public DateTime StartTime { get; set; }

	public DateTime EndTime { get; set; }

	public int RoomId { get; set; }

	public int CreatedByUserId { get; set; }

	public int AllowParticipants { get; set; }
}
