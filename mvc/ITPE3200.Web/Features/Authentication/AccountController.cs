using ITPE3200.Web.Features.Authentication.Login;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ITPE3200.Web.Features.Authentication;

[Route("account")]
public sealed class AccountController(SignInManager<IdentityUser> signInManager) : Controller
{
    [AllowAnonymous]
    [EnableRateLimiting("authentication")]
    [HttpGet("login")]
    public IActionResult Login(string? returnUrl) =>
        View(new LoginInput { ReturnUrl = returnUrl });

    [AllowAnonymous]
    [EnableRateLimiting("authentication")]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginInput input)
    {
        if (!ModelState.IsValid)
            return View(input);

        // Admin-created accounts use their email address as their user name.
        var result = await signInManager.PasswordSignInAsync(
            input.Email,
            input.Password,
            isPersistent: false,
            lockoutOnFailure: true);

        if (result.RequiresTwoFactor)
            return RedirectToAction(nameof(TwoFactor), new { returnUrl = input.ReturnUrl });

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Unable to sign in.");
            return View(input);
        }

        var destination = !string.IsNullOrWhiteSpace(input.ReturnUrl)
                          && Url.IsLocalUrl(input.ReturnUrl)
            ? input.ReturnUrl
            : "/dashboard";

        return LocalRedirect(destination);
    }

    [AllowAnonymous, EnableRateLimiting("authentication"), HttpGet("two-factor")]
    public async Task<IActionResult> TwoFactor(string? returnUrl) =>
        await signInManager.GetTwoFactorAuthenticationUserAsync() is null
            ? RedirectToAction(nameof(Login))
            : View(new TwoFactorInput { ReturnUrl = returnUrl });

    [AllowAnonymous, EnableRateLimiting("authentication"), HttpPost("two-factor")]
    public async Task<IActionResult> TwoFactor(TwoFactorInput input)
    {
        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is null)
            return RedirectToAction(nameof(Login));
        if (!ModelState.IsValid)
            return View(input);
        var code = input.Code.Replace(" ", "");
        var result = input.UseRecoveryCode
            ? await signInManager.TwoFactorRecoveryCodeSignInAsync(code)
            : await signInManager.TwoFactorAuthenticatorSignInAsync(
                code.Replace("-", ""), isPersistent: false, rememberClient: false);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Unable to sign in.");
            return View(input);
        }
        return LocalRedirect(!string.IsNullOrWhiteSpace(input.ReturnUrl) && Url.IsLocalUrl(input.ReturnUrl)
            ? input.ReturnUrl : "/dashboard");
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet("denied")]
    public IActionResult Denied() => View();
}
