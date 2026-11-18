using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Api.DTOs;

/// <summary>Email address for a new student or a replacement activation link.</summary>
public sealed record CreateStudentDto
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; init; } = string.Empty;
}

/// <summary>Student account status without credentials or activation tokens.</summary>
public sealed record StudentAccountDto(string UserId, string Email, bool Activated, bool Suspended);

/// <summary>Private activation link to share manually with the student.</summary>
public sealed record StudentActivationDto(string UserId, string Email, string ActivationUrl);

/// <summary>Single-use activation token and the student's chosen password.</summary>
public sealed record ActivateStudentDto
{
    [Required]
    public string UserId { get; init; } = string.Empty;

    [Required, StringLength(4096)]
    public string Token { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 15)]
    public string Password { get; init; } = string.Empty;

    [Required, StringLength(128), Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; init; } = string.Empty;
}
