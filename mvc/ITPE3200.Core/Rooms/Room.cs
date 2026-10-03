using ITPE3200.Core.Bookings;
using ITPE3200.Core.Sessions;

namespace ITPE3200.Core.Rooms;

public class Room
{
	public int RoomId { get; set; }

	public string Name { get; set; } = string.Empty;

	public int Floor { get; set; }

	public int Capacity { get; set; }

	public bool IsAvailable { get; set; }

	public ICollection<Booking> Bookings { get; set; } = new List<Booking>();

	public ICollection<StudySession> StudySessions { get; set; } = new List<StudySession>();
}

