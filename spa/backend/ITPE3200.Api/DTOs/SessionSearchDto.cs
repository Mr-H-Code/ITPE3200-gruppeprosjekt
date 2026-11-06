using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Api.DTOs;

/// <summary>Combined server-side filters for upcoming study sessions.</summary>
public sealed record SessionSearchDto
{
    [StringLength(100)]
    public string? Subject { get; init; }

    [Range(1, int.MaxValue)]
    public int? RoomId { get; init; }

    [Range(0, 100)]
    public int? Floor { get; init; }

    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }

    [Range(0, 1000)]
    public int? MinFreeSeats { get; init; }

    [Range(1, 1000000)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 50;
}
