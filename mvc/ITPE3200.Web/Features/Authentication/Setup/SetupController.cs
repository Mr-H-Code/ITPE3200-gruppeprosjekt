using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ITPE3200.Web.Features.Authentication.Setup;

[AllowAnonymous]
[EnableRateLimiting("authentication")]
[Route("setup")]
public sealed class SetupController(
    IInitialSetupRepository setupRepository,
    UserManager<IdentityUser> users,
    RoleManager<IdentityRole> roles,
    SignInManager<IdentityUser> signIn,
    InitialSetupAccess access) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index() =>
        await access.IsAvailableAsync()
            ? SetupView(new InitialAdminInput())
            : NotFound();

    [HttpPost("")]
    public async Task<IActionResult> Index(InitialAdminInput input)
    {
        if (!await access.IsAvailableAsync())
            return NotFound();

        if (!access.AcceptsKey(input.SetupKey))
        {
            ModelState.AddModelError(string.Empty, "Unable to complete setup.");
            return SetupView(input);
        }

        if (!ModelState.IsValid)
            return SetupView(input);

        var email = input.Email.Trim();
        var user = new IdentityUser { UserName = email, Email = email };

        IdentityResult? setupResult = null;
        var setupCompleted = await setupRepository.RunSetup(async () =>
        {
            // Recheck after SQLite has acquired the transaction's writelock, avoiding race conditions.
            if (!await access.IsAvailableAsync())
                return false;

            setupResult = await users.CreateAsync(user, input.Password);
            if (!setupResult.Succeeded)
                return false;

            if (!await roles.RoleExistsAsync("Admin"))
            {
                setupResult = await roles.CreateAsync(new IdentityRole("Admin"));
                if (!setupResult.Succeeded)
                    return false;
            }

            setupResult = await users.AddToRoleAsync(user, "Admin");
            return setupResult.Succeeded;
        });

        if (!setupCompleted)
            return setupResult is { Succeeded: false } ? Failure(input, setupResult) : NotFound();

        await signIn.SignInAsync(user, isPersistent: false);
        return Redirect("/dashboard");
    }

    private IActionResult SetupView(InitialAdminInput input)
    {
        ViewData["RequiresSetupKey"] = access.RequiresKey;
        return View("Index", input);
    }

    private IActionResult Failure(InitialAdminInput input, IdentityResult result)
    {
        foreach (var error in result.Errors)
            ModelState.AddModelError(string.Empty, error.Description);

        return SetupView(input);
    }
}