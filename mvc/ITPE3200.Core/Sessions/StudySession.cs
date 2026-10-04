using ITPE3200.Core.Bookings;
using ITPE3200.Core.Rooms;
using ITPE3200.Core.Users;
using System.ComponentModel.DataAnnotations;
namespace ITPE3200.Core.Sessions;

public class StudySession
{
	public int StudySessionId { get; set; }

	[Required]
	[StringLength(100)]
	public string Title { get; set; } = string.Empty;

	[Required]
	[StringLength(100)]
	public string Subject { get; set; } = string.Empty;

	[Required]
	public DateTime StartTime { get; set; }

	[Required]
	public DateTime EndTime { get; set; }

	public int RoomId { get; set; }

	public string CreatedByUserId { get; set; } = string.Empty;

	public int AllowParticipants { get; set; }

	public Room Room { get; set; } = null!;

	public ICollection<Booking> Bookings { get; set;} = new List<Booking>();
}
