using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Web.Features.Administration;

[Authorize(Policy = "AdminOnly")]
[Route("admin/accounts")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StudentAccountsController(
    UserManager<IdentityUser> users, IConfiguration configuration) : Controller
{
    [HttpGet("create")]
    public IActionResult Create() => View(new CreateStudentInput());

    [HttpPost("create")]
    public async Task<IActionResult> Create(CreateStudentInput input)
    {
        if (!ModelState.IsValid)
            return View(input);

        var email = input.Email.Trim();
        var user = await users.FindByEmailAsync(email);
        IdentityResult result;

        if (user is null)
        {
            user = new IdentityUser { UserName = email, Email = email };
            result = await users.CreateAsync(user);
        }
        else
        {
            if (await users.HasPasswordAsync(user))
            {
                ModelState.AddModelError(string.Empty, "This account already has a password.");
                return View(input);
            }

            result = await users.UpdateSecurityStampAsync(user);
        }

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);

            return View(input);
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var path = Url.Action("Index", "Activation", new { userId = user.Id, token })
            ?? throw new InvalidOperationException("Activation route is missing.");
        var link = new Uri(new Uri(configuration["PublicOrigin"]!), path).AbsoluteUri;

        Response.Headers["Referrer-Policy"] = "no-referrer";
        return View("Created", new StudentSetupLink(email, link));
    }
}
