namespace ITPE3200.Api.DTOs;

/// <summary>Room information returned by the API, without database relationships.</summary>
public sealed record RoomDto
{
    public int RoomId { get; init; }
    public string Name { get; init; } = string.Empty;
    public int Floor { get; init; }
    public int Capacity { get; init; }
    public bool IsAvailable { get; init; }
}
