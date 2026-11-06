using ITPE3200.Core.Rooms;
using ITPE3200.Core.Sessions;
using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Core.Bookings;

public class Booking
{
	public int BookingId { get; set; }

	[Required]
	public string UserId { get; set; } = string.Empty;

	public int RoomId { get; set; }

	public int StudySessionId { get; set; }

	[Required]
	public DateTime StartTime { get; set; }

	[Required]
	public DateTime EndTime { get; set; }

	public Room Room { get; set; } = null!;

	public StudySession StudySession { get; set; } = null!;
}
