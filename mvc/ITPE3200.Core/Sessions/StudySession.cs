using ITPE3200.Core.Bookings;
using ITPE3200.Core.Rooms;
namespace ITPE3200.Core.Sessions;

public class StudySession
{
	public int StudySessionId { get; set; }

	public string Title { get; set; } = string.Empty;

	public string Subject { get; set; } = string.Empty;

	public DateTime StartTime { get; set; }

	public DateTime EndTime { get; set; }

	public int RoomId { get; set; }

	public string CreatedByUserId { get; set; } = string.Empty;

	public int AllowParticipants { get; set; }

	public Room room { get; set;} = null!;

	public ICollection<Booking> Bookings { get; set;} = new List<Booking>();
}
