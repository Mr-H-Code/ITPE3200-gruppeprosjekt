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
        var origin = FrontendOrigin();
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
        var url = Link(origin, "/activate", user.Id, token);
        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Activation link issued for student {UserId}.", user.Id);
        return new StudentActivationDto(user.Id, email, url);
    }

    public async Task<StudentActivationDto> IssueReset(string userId, CancellationToken cancellationToken)
    {
        var origin = FrontendOrigin();
        await using var transaction = await _db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var user = await Student(userId);
        if (!await _users.HasPasswordAsync(user) || IsSuspended(user))
            throw StudyRoomPolicy.Conflict("account_not_active", "Choose an activated, non-suspended student account.");

        // Rotating the stamp invalidates earlier links and existing sign-ins, as in MVC.
        RequireSuccess(await _users.UpdateSecurityStampAsync(user));
        var token = await _users.GeneratePasswordResetTokenAsync(user);
        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Password reset link issued for student {UserId}.", user.Id);
        return new StudentActivationDto(user.Id, user.Email!, Link(origin, "/reset-password", user.Id, token));
    }

    public async Task ResetPassword(ActivateStudentDto input, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var user = await _users.FindByIdAsync(input.UserId);
        if (user == null || await _users.IsInRoleAsync(user, "Admin") ||
            !await _users.HasPasswordAsync(user) || IsSuspended(user))
            throw StudyRoomPolicy.Invalid("invalid_reset", "The reset link is invalid or expired.");

        var result = await _users.ResetPasswordAsync(user, input.Token, input.Password);
        if (!result.Succeeded)
            throw StudyRoomPolicy.Invalid("invalid_reset", "The reset link is invalid or expired.");
        // A temporary lockout from failed sign-ins should not block the new password.
        RequireSuccess(await _users.SetLockoutEndDateAsync(user, null));
        RequireSuccess(await _users.ResetAccessFailedCountAsync(user));
        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Student {UserId} reset their password.", user.Id);
    }

    public async Task SetSuspended(string userId, bool suspended, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var user = await Student(userId);
        if (!user.LockoutEnabled) RequireSuccess(await _users.SetLockoutEnabledAsync(user, true));
        RequireSuccess(await _users.SetLockoutEndDateAsync(user, suspended ? DateTimeOffset.MaxValue : null));
        RequireSuccess(await _users.ResetAccessFailedCountAsync(user));
        // A new stamp signs the student out everywhere and voids outstanding links.
        RequireSuccess(await _users.UpdateSecurityStampAsync(user));
        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Student {UserId} {Action}.", user.Id, suspended ? "suspended" : "reactivated");
    }

    private async Task<IdentityUser> Student(string userId)
    {
        var user = await _users.FindByIdAsync(userId);
        if (user == null || await _users.IsInRoleAsync(user, "Admin"))
            throw StudyRoomPolicy.Missing();
        return user;
    }

    private static bool IsSuspended(IdentityUser user) =>
        user.LockoutEnabled && user.LockoutEnd == DateTimeOffset.MaxValue;

    private string FrontendOrigin()
    {
        var origin = _configuration["Frontend:Origin"];
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)) ||
            uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            uri.UserInfo.Length != 0)
            throw new InvalidOperationException("Configure Frontend:Origin with the React origin.");
        return origin!;
    }

    private static string Link(string origin, string path, string userId, string token) =>
        QueryHelpers.AddQueryString(origin.TrimEnd('/') + path,
            new Dictionary<string, string?> { ["userId"] = userId, ["token"] = token });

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
