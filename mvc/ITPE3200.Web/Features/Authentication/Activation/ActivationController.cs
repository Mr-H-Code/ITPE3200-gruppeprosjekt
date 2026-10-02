using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ITPE3200.Web.Features.Authentication.Activation;

[AllowAnonymous]
[EnableRateLimiting("authentication")]
[Route("account/activate")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ActivationController(UserManager<IdentityUser> users) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? userId, string? token)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        if (await FindPendingUserAsync(userId, token) is null)
            return InvalidLink();

        return View(new ActivationInput { UserId = userId!, Token = token! });
    }

    [HttpPost]
    public async Task<IActionResult> Index(ActivationInput input)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var user = await FindPendingUserAsync(input.UserId, input.Token);
        if (user is null)
            return InvalidLink();

        if (!ModelState.IsValid)
            return View(input);

        var result = await users.ResetPasswordAsync(user, input.Token, input.Password);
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
        if (user is null || await users.HasPasswordAsync(user))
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
