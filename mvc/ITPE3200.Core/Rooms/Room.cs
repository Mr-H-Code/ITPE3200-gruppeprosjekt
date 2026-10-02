namespace ITPE3200.Core.Rooms;

public class Room
{
	public int RoomId { get; set; }

	public string Name { get; set; } = string.Empty;

	public string Building { get; set; } = string.Empty;

	public int Floor { get; set; }

	public int Capacity { get; set; }

	public bool HasProjector { get; set; }

	public bool IsAvailable { get; set; }
}
