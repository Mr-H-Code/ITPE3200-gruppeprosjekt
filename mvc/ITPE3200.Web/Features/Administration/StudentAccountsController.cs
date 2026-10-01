using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Web.Features.Administration;

[Authorize(Policy = "AdminOnly")]
[Route("admin/accounts")]
public sealed class StudentAccountsController(UserManager<IdentityUser> users) : Controller
{
    [HttpGet("create")]
    public IActionResult Create() => View(new CreateStudentInput());

    [HttpPost("create")]
    public async Task<IActionResult> Create(CreateStudentInput input)
    {
        if (!ModelState.IsValid)
            return View(input);

        var email = input.Email.Trim();
        var result = await users.CreateAsync(new IdentityUser
        {
            UserName = email,
            Email = email
        });

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);

            return View(input);
        }

        TempData["StatusMessage"] = "Student account created.";
        return RedirectToAction(nameof(Create));
    }
}