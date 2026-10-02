using System.Data;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Web.Features.Authentication.Setup;

[AllowAnonymous]
[EnableRateLimiting("authentication")]
[Route("setup")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SetupController(
    ApplicationDbContext db,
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

        await using (var transaction =
            await db.Database.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            // Recheck after SQLite has acquired the transaction's writelock, avoiding race conditions.
            if (!await access.IsAvailableAsync())
                return NotFound();

            var result = await users.CreateAsync(user, input.Password);
            if (!result.Succeeded)
                return Failure(input, result);

            if (!await roles.RoleExistsAsync("Admin"))
            {
                result = await roles.CreateAsync(new IdentityRole("Admin"));
                if (!result.Succeeded)
                    return Failure(input, result);
            }

            result = await users.AddToRoleAsync(user, "Admin");
            if (!result.Succeeded)
                return Failure(input, result);

            db.InitialSetupCompletions.Add(new InitialSetupCompletion());
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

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