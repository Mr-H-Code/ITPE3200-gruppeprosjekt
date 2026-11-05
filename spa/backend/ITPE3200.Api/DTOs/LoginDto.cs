using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Api.DTOs;

/// <summary>Account credentials for JWT sign-in.</summary>
public sealed record LoginDto
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(128)]
    public string Password { get; init; } = string.Empty;
}

/// <summary>A bearer token, its expiry and the signed-in user's identity.</summary>
public sealed record LoginResponseDto(
    string Token, DateTimeOffset ExpiresAtUtc, CurrentUserDto User);
