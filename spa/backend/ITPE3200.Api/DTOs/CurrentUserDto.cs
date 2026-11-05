namespace ITPE3200.Api.DTOs;

/// <summary>Identity claims from the currently authenticated JWT.</summary>
public sealed record CurrentUserDto(string UserId, string Email, string[] Roles);
