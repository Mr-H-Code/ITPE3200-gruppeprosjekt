using System.ComponentModel.DataAnnotations;
using ITPE3200.Core.Rooms;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace ITPE3200.Web.Models;

// Only the fields a student may supply are bindable; ownership and times are set on the server.
public sealed class BookingInput
{
    [BindNever]
    public int? BookingId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Choose a room.")]
    [Display(Name = "Room")]
    public int RoomId { get; set; }

    [Required, StringLength(100)]
    public string Subject { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string Topic { get; set; } = string.Empty;

    [Display(Name = "Allow other students to join")]
    public bool AllowParticipants { get; set; }

    [Required, DataType(DataType.Date)]
    public DateOnly? Date { get; set; }

    [Range(1, 5, ErrorMessage = "Choose a valid time slot.")]
    [Display(Name = "Time slot")]
    public int TimeSlot { get; set; }

    [BindNever, ValidateNever]
    public List<Room> Rooms { get; set; } = new();

    public static IReadOnlyList<string> TimeSlots { get; } = Array.AsReadOnly(new[]
    {
        "08:00 - 10:00", "10:00 - 12:00", "12:00 - 14:00", "14:00 - 16:00", "16:00 - 18:00"
    });
}
