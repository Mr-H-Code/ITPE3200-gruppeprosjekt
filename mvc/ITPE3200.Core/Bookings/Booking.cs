using ITPE3200.Core.Rooms;
using ITPE3200.Core.Sessions;

namespace ITPE3200.Core.Bookings;

public class Booking
{
	public int BookingId { get; set; }

	public int UserId { get; set; }

	public int RoomId { get; set; }

	public int StudySessionId { get; set; }

	public DateTime StartTime { get; set; }

	public DateTime EndTime { get; set; }

	public Room Room { get; set; } = null!;

	public StudySession StudySession { get; set; } = null!;
}
