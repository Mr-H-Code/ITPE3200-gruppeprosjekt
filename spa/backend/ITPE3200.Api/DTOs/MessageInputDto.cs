using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Api.DTOs;

/// <summary>Text for a new or edited study-session message.</summary>
public sealed record MessageInputDto
{
    [Required, StringLength(1000)]
    public string Content { get; init; } = string.Empty;
}
