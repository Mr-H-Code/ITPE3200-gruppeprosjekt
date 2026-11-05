using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Api.DTOs;

/// <summary>Creates or updates a booking and its associated study session.</summary>
public sealed record BookingInputDto
{
    [Range(1, int.MaxValue)]
    public int RoomId { get; init; }

    public DateOnly Date { get; init; }

    [Range(1, 5)]
    public int TimeSlot { get; init; }

    [Required, StringLength(100)]
    public string Subject { get; init; } = string.Empty;

    [Required, StringLength(100)]
    public string Topic { get; init; } = string.Empty;

    public bool AllowParticipants { get; init; }
}
