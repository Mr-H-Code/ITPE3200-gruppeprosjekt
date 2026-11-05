using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Api.DTOs;

/// <summary>Optional filters for enabled rooms and their availability.</summary>
public sealed record RoomSearchDto
{
    public DateOnly? Date { get; init; }

    [Range(1, 5)]
    public int? TimeSlot { get; init; }

    [Range(1, 1000)]
    public int? MinCapacity { get; init; }

    [Range(0, 100)]
    public int? Floor { get; init; }

    [StringLength(100)]
    public string? Name { get; init; }

    [Range(1, 1000000)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 50;
}
