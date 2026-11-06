using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ITPE3200.Api.DTOs;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace ITPE3200.Api.Services;

public sealed class AuthService : IAuthService
{
    private readonly UserManager<IdentityUser> _users;
    private readonly SignInManager<IdentityUser> _signIn;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        UserManager<IdentityUser> users,
        SignInManager<IdentityUser> signIn,
        IConfiguration configuration,
        ILogger<AuthService> logger)
    {
        _users = users;
        _signIn = signIn;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<LoginResponseDto?> Login(LoginDto input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _users.FindByEmailAsync(input.Email.Trim());
        if (user == null)
            return Reject();

        var result = await _signIn.CheckPasswordSignInAsync(user, input.Password, lockoutOnFailure: true);
        if (!result.Succeeded)
            return Reject();

        // Never issue a password-only token for an account that requires a second factor.
        if (await _users.GetTwoFactorEnabledAsync(user))
            return Reject();

        var reset = await _users.ResetAccessFailedCountAsync(user);
        if (!reset.Succeeded)
            throw new InvalidOperationException("Could not reset the failed sign-in count.");

        var roles = (await _users.GetRolesAsync(user)).ToArray();
        var stamp = await _users.GetSecurityStampAsync(user);
        var email = user.Email ?? throw new InvalidOperationException("The account has no email address.");
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.Email, email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("security_stamp", stamp)
        };
        claims.AddRange(roles.Select(role => new Claim("role", role)));

        var now = DateTimeOffset.UtcNow;
        var expires = now.AddHours(1);
        var key = _configuration["Jwt:Key"]
            ?? throw new InvalidOperationException("JWT key is missing.");
        var token = new JwtSecurityToken(
            issuer: _configuration["Jwt:Issuer"],
            audience: _configuration["Jwt:Audience"],
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256));

        cancellationToken.ThrowIfCancellationRequested();
        _logger.LogInformation("User {UserId} signed in to the API.", user.Id);
        return new LoginResponseDto(
            new JwtSecurityTokenHandler().WriteToken(token),
            expires,
            new CurrentUserDto(user.Id, email, roles));
    }

    private LoginResponseDto? Reject()
    {
        _logger.LogWarning("API sign-in rejected.");
        return null;
    }
}
