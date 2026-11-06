using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Api.DTOs;

/// <summary>Editable room fields; relationships and IDs are controlled by the server.</summary>
public sealed record RoomInputDto
{
    [Required, StringLength(100)]
    public string Name { get; init; } = string.Empty;

    [Range(0, 100)]
    public int Floor { get; init; }

    [Range(1, 1000)]
    public int Capacity { get; init; }

    public bool IsAvailable { get; init; }
}
