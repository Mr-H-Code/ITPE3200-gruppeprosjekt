using System.Data;
using ITPE3200.Api.DTOs;
using ITPE3200.Core.Workflows;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Api.Services;

public sealed class StudentAccountService : IStudentAccountService
{
    private readonly UserManager<IdentityUser> _users;
    private readonly ApplicationDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly ILogger<StudentAccountService> _logger;

    public StudentAccountService(UserManager<IdentityUser> users, ApplicationDbContext db,
        IConfiguration configuration, ILogger<StudentAccountService> logger)
    {
        _users = users;
        _db = db;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<IReadOnlyList<StudentAccountDto>> GetAll(CancellationToken cancellationToken)
    {
        var admins = (await _users.GetUsersInRoleAsync("Admin")).Select(user => user.Id).ToArray();
        return await _users.Users.AsNoTracking().Where(user => !admins.Contains(user.Id))
            .OrderBy(user => user.Email)
            .Select(user => new StudentAccountDto(user.Id, user.Email!, user.PasswordHash != null,
                user.LockoutEnabled && user.LockoutEnd == DateTimeOffset.MaxValue))
            .ToListAsync(cancellationToken);
    }

    public async Task<StudentActivationDto> Create(CreateStudentDto input, CancellationToken cancellationToken)
    {
        var origin = _configuration["Frontend:Origin"];
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)) ||
            uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            uri.UserInfo.Length != 0)
            throw new InvalidOperationException("Configure Frontend:Origin with the React origin.");

        await using var transaction = await _db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var email = input.Email.Trim();
        var user = await _users.FindByEmailAsync(email);
        if (user == null)
        {
            user = new IdentityUser { UserName = email, Email = email };
            RequireSuccess(await _users.CreateAsync(user));
        }
        else
        {
            if (await _users.IsInRoleAsync(user, "Admin") ||
                await _users.HasPasswordAsync(user) || await _users.IsLockedOutAsync(user))
                throw StudyRoomPolicy.Conflict("account_not_pending", "Choose a pending, enabled student account.");
            RequireSuccess(await _users.UpdateSecurityStampAsync(user));
        }

        var token = await _users.GeneratePasswordResetTokenAsync(user);
        var url = QueryHelpers.AddQueryString(origin!.TrimEnd('/') + "/activate",
            new Dictionary<string, string?> { ["userId"] = user.Id, ["token"] = token });
        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Activation link issued for student {UserId}.", user.Id);
        return new StudentActivationDto(user.Id, email, url);
    }

    public async Task Activate(ActivateStudentDto input, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var user = await _users.FindByIdAsync(input.UserId);
        if (user == null || await _users.IsInRoleAsync(user, "Admin") ||
            await _users.HasPasswordAsync(user) || await _users.IsLockedOutAsync(user))
            throw StudyRoomPolicy.Invalid("invalid_activation", "The activation link is invalid or expired.");

        var result = await _users.ResetPasswordAsync(user, input.Token, input.Password);
        if (!result.Succeeded)
            throw StudyRoomPolicy.Invalid("invalid_activation", "The activation link is invalid or expired.");
        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Student {UserId} activated their account.", user.Id);
    }

    private static void RequireSuccess(IdentityResult result)
    {
        if (!result.Succeeded)
            throw StudyRoomPolicy.Invalid("account_failed",
                string.Join(" ", result.Errors.Select(error => error.Description)));
    }
}
