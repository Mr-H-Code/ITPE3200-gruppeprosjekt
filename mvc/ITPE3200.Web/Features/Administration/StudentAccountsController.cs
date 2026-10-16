using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ITPE3200.Web.Features.Authentication;

namespace ITPE3200.Web.Features.Administration;

[Authorize(Policy = "AdminOnly")]
[Route("admin/accounts")]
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
        var link = AccountLinks.Build(configuration["PublicOrigin"]!, "/account/activate", user.Id, token);

        return View("Created", new StudentSetupLink(email, link));
    }

    [HttpPost("reset")]
    public async Task<IActionResult> Reset(CreateStudentInput input)
    {
        if (!ModelState.IsValid)
            return View("Create", input);
        var user = await users.FindByEmailAsync(input.Email.Trim());
        if (user is null || !await users.HasPasswordAsync(user) || await users.IsInRoleAsync(user, "Admin"))
        {
            ModelState.AddModelError(string.Empty, "Choose an activated student account.");
            return View("Create", input);
        }
        var link = await AccountLinks.IssueResetAsync(users, user, configuration["PublicOrigin"]!);
        if (link is null)
        {
            ModelState.AddModelError(string.Empty, "Unable to issue a reset link. Try again.");
            return View("Create", input);
        }
        return View("Created", new StudentSetupLink(user.Email!, link, IsPasswordReset: true));
    }
}
