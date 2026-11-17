using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Api.DTOs;

/// <summary>Credentials and operator key for the one-time administrator setup.</summary>
public sealed record InitialAdminDto
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 15)]
    public string Password { get; init; } = string.Empty;

    [Required, StringLength(128), Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; init; } = string.Empty;

    [Required, StringLength(256)]
    public string SetupKey { get; init; } = string.Empty;
}

/// <summary>Whether the installation permits first-administrator setup.</summary>
public sealed record SetupStatusDto(bool Available);
