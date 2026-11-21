using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ITPE3200.Web.Features.Administration;

public sealed class RoomInput
{
    [BindNever]
    public int? RoomId { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [Range(0, 100)]
    public int Floor { get; set; }

    [Range(1, 1000)]
    public int Capacity { get; set; } = 1;

    [Display(Name = "Enabled for booking")]
    public bool IsAvailable { get; set; } = true;
}
