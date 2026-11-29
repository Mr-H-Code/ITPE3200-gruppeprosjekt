using System.Data;
using ITPE3200.Api.DTOs;
using ITPE3200.Core.Workflows;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Api.Services;

public sealed class StudentAccountService(
    UserManager<IdentityUser> users,
    ApplicationDbContext db,
    IConfiguration configuration,
    ILogger<StudentAccountService> logger)
{
    public async Task<IReadOnlyList<StudentAccountDto>> GetAll(CancellationToken cancellationToken)
    {
        var admins = (await users.GetUsersInRoleAsync("Admin")).Select(user => user.Id).ToArray();
        return await users.Users.AsNoTracking().Where(user => !admins.Contains(user.Id))
            .OrderBy(user => user.Email)
            .Select(user => new StudentAccountDto(user.Id, user.Email!, user.PasswordHash != null,
                user.LockoutEnabled && user.LockoutEnd == DateTimeOffset.MaxValue))
            .ToListAsync(cancellationToken);
    }

    public async Task<StudentActivationDto> Create(CreateStudentDto input, CancellationToken cancellationToken)
    {
        var origin = FrontendOrigin();
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var email = input.Email.Trim();
        var user = await users.FindByEmailAsync(email);
        if (user == null)
        {
            user = new IdentityUser { UserName = email, Email = email };
            RequireSuccess(await users.CreateAsync(user));
        }
        else
        {
            if (await users.IsInRoleAsync(user, "Admin") ||
                await users.HasPasswordAsync(user) || await users.IsLockedOutAsync(user))
                throw StudyRoomPolicy.Conflict("account_not_pending", "Choose a pending, enabled student account.");
            RequireSuccess(await users.UpdateSecurityStampAsync(user));
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var url = Link(origin, "/activate", user.Id, token);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Activation link issued for student {UserId}.", user.Id);
        return new StudentActivationDto(user.Id, email, url);
    }

    public async Task<StudentActivationDto> IssueReset(string userId, CancellationToken cancellationToken)
    {
        var origin = FrontendOrigin();
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var user = await Student(userId);
        if (!await users.HasPasswordAsync(user) || IsSuspended(user))
            throw StudyRoomPolicy.Conflict("account_not_active", "Choose an activated, non-suspended student account.");

        // Rotating the stamp invalidates earlier links and existing sign-ins, as in MVC.
        RequireSuccess(await users.UpdateSecurityStampAsync(user));
        var token = await users.GeneratePasswordResetTokenAsync(user);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Password reset link issued for student {UserId}.", user.Id);
        return new StudentActivationDto(user.Id, user.Email!, Link(origin, "/reset-password", user.Id, token));
    }

    public async Task ResetPassword(ActivateStudentDto input, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var user = await users.FindByIdAsync(input.UserId);
        if (user == null || await users.IsInRoleAsync(user, "Admin") ||
            !await users.HasPasswordAsync(user) || IsSuspended(user))
            throw StudyRoomPolicy.Invalid("invalid_reset", "The reset link is invalid or expired.");

        var result = await users.ResetPasswordAsync(user, input.Token, input.Password);
        if (!result.Succeeded)
            throw StudyRoomPolicy.Invalid("invalid_reset", "The reset link is invalid or expired.");
        // A temporary lockout from failed sign-ins should not block the new password.
        RequireSuccess(await users.SetLockoutEndDateAsync(user, null));
        RequireSuccess(await users.ResetAccessFailedCountAsync(user));
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Student {UserId} reset their password.", user.Id);
    }

    public async Task SetSuspended(string userId, bool suspended, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var user = await Student(userId);
        if (!user.LockoutEnabled) RequireSuccess(await users.SetLockoutEnabledAsync(user, true));
        RequireSuccess(await users.SetLockoutEndDateAsync(user, suspended ? DateTimeOffset.MaxValue : null));
        RequireSuccess(await users.ResetAccessFailedCountAsync(user));
        // A new stamp signs the student out everywhere and voids outstanding links.
        RequireSuccess(await users.UpdateSecurityStampAsync(user));
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Student {UserId} {Action}.", user.Id, suspended ? "suspended" : "reactivated");
    }

    private async Task<IdentityUser> Student(string userId)
    {
        var user = await users.FindByIdAsync(userId);
        if (user == null || await users.IsInRoleAsync(user, "Admin"))
            throw StudyRoomPolicy.Missing();
        return user;
    }

    private static bool IsSuspended(IdentityUser user) =>
        user.LockoutEnabled && user.LockoutEnd == DateTimeOffset.MaxValue;

    private string FrontendOrigin()
    {
        var origin = configuration["Frontend:Origin"];
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)) ||
            uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            uri.UserInfo.Length != 0)
            throw new InvalidOperationException("Configure Frontend:Origin with the React origin.");
        return origin!;
    }

    private static string Link(string origin, string path, string userId, string token) =>
        $"{origin.TrimEnd('/')}{path}#userId={Uri.EscapeDataString(userId)}&token={Uri.EscapeDataString(token)}";

    public async Task Activate(ActivateStudentDto input, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var user = await users.FindByIdAsync(input.UserId);
        if (user == null || await users.IsInRoleAsync(user, "Admin") ||
            await users.HasPasswordAsync(user) || await users.IsLockedOutAsync(user))
            throw StudyRoomPolicy.Invalid("invalid_activation", "The activation link is invalid or expired.");

        var result = await users.ResetPasswordAsync(user, input.Token, input.Password);
        if (!result.Succeeded)
            throw StudyRoomPolicy.Invalid("invalid_activation", "The activation link is invalid or expired.");
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Student {UserId} activated their account.", user.Id);
    }

    private static void RequireSuccess(IdentityResult result)
    {
        if (!result.Succeeded)
            throw StudyRoomPolicy.Invalid("account_failed",
                string.Join(" ", result.Errors.Select(error => error.Description)));
    }
}
