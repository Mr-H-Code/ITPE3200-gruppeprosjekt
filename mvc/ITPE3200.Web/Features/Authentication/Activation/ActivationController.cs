using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Web.Features.Authentication.Activation;

[AllowAnonymous]
[EnableRateLimiting("authentication")]
[Route("account/activate")]
public sealed class ActivationController(UserManager<IdentityUser> users) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? userId, string? token)
    {
        if (await FindPendingUserAsync(userId, token) is null)
            return InvalidLink();

        return View(new PasswordLinkInput { UserId = userId!, Token = token! });
    }

    [HttpPost]
    public async Task<IActionResult> Index(PasswordLinkInput input)
    {
        var user = await FindPendingUserAsync(input.UserId, input.Token);
        if (user is null)
            return InvalidLink();

        if (!ModelState.IsValid)
            return View(input);

        IdentityResult result;
        try
        {
            result = await users.ResetPasswordAsync(user, input.Token, input.Password);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqliteException { SqliteErrorCode: 5 or 6 })
        {
            // SQLite may report the competing write as busy instead of an Identity concurrency failure.
            return InvalidLink();
        }
        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code is "InvalidToken" or "ConcurrencyFailure"))
                return InvalidLink();

            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);

            return View(input);
        }

        return RedirectToAction("Login", "Account");
    }

    private async Task<IdentityUser?> FindPendingUserAsync(string? userId, string? token)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(token))
            return null;

        var user = await users.FindByIdAsync(userId);
        if (user is null || AccountAccess.IsSuspended(user) || await users.HasPasswordAsync(user) ||
            await users.IsInRoleAsync(user, "Admin"))
            return null;

        return await users.VerifyUserTokenAsync(user,
            users.Options.Tokens.PasswordResetTokenProvider,
            UserManager<IdentityUser>.ResetPasswordTokenPurpose, token) ? user : null;
    }

    private IActionResult InvalidLink()
    {
        Response.StatusCode = StatusCodes.Status400BadRequest;
        return View("InvalidLink");
    }
}
