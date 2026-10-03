using ITPE3200.Core.Bookings;
using ITPE3200.Core.Sessions;
using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Core.Rooms;

public class Room
{
	public int RoomId { get; set; }

	[Required]
	[StringLength(100)]
	public string Name { get; set; } = string.Empty;


	[Range(0, 100, ErrorMessage = "Floor must be between 0 and 100.")]
	public int Floor { get; set; }

    [Range(1, 1000, ErrorMessage = "Capacity must be between 1 and 1000.")]
	public int Capacity { get; set; }

	public bool IsAvailable { get; set; }

	public ICollection<Booking> Bookings { get; set; } = new List<Booking>();

	public ICollection<StudySession> StudySessions { get; set; } = new List<StudySession>();
}

