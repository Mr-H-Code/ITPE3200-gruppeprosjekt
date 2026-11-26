using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Web.Features.Authentication;

[Route("account")]
[EnableRateLimiting("authentication")]
public sealed class PasswordController(
    UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn) : Controller
{
    [HttpGet("change-password")]
    public IActionResult Change() => View(new ChangePasswordInput());

    [HttpPost("change-password")]
    public async Task<IActionResult> Change(ChangePasswordInput input)
    {
        if (!ModelState.IsValid)
            return View(input);
        var user = await users.GetUserAsync(User);
        if (user is null)
            return Challenge();
        var result = await users.ChangePasswordAsync(user, input.CurrentPassword, input.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(input);
        }
        await signIn.SignOutAsync();
        return RedirectToAction("Login", "Account");
    }

    [AllowAnonymous, HttpGet("reset-password")]
    public async Task<IActionResult> Reset(string? userId, string? token) =>
        await FindResetUserAsync(userId, token) is null
            ? InvalidLink()
            : View(new PasswordLinkInput { UserId = userId!, Token = token! });

    [AllowAnonymous, HttpPost("reset-password")]
    public async Task<IActionResult> Reset(PasswordLinkInput input)
    {
        var user = await FindResetUserAsync(input.UserId, input.Token);
        if (user is null)
            return InvalidLink();
        if (!ModelState.IsValid)
            return View(input);

        IdentityResult result;
        try
        {
            // Identity persists these fields and the new hash in the same concurrency-checked update.
            // FindResetUserAsync already excluded administratively suspended accounts.
            user.LockoutEnd = null;
            user.AccessFailedCount = 0;
            result = await users.ResetPasswordAsync(user, input.Token, input.Password);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqliteException { SqliteErrorCode: 5 or 6 })
        {
            return InvalidLink();
        }
        if (result.Succeeded)
            return RedirectToAction("Login", "Account");
        if (result.Errors.Any(error => error.Code is "InvalidToken" or "ConcurrencyFailure"))
            return InvalidLink();
        foreach (var error in result.Errors)
            ModelState.AddModelError(string.Empty, error.Description);
        return View(input);
    }

    private async Task<IdentityUser?> FindResetUserAsync(string? userId, string? token)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(token))
            return null;
        var user = await users.FindByIdAsync(userId);
        if (user is null || AccountAccess.IsSuspended(user) || !await users.HasPasswordAsync(user))
            return null;
        return await users.VerifyUserTokenAsync(user, users.Options.Tokens.PasswordResetTokenProvider,
            UserManager<IdentityUser>.ResetPasswordTokenPurpose, token) ? user : null;
    }

    private IActionResult InvalidLink()
    {
        Response.StatusCode = StatusCodes.Status400BadRequest;
        return View("InvalidLink");
    }
}
