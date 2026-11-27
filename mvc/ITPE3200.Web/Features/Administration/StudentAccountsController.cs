using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ITPE3200.Web.Features.Authentication;
using ITPE3200.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Web.Features.Administration;

[Authorize(Policy = "AdminOnly")]
[Route("admin/accounts")]
public sealed class StudentAccountsController(
    UserManager<IdentityUser> users, IConfiguration configuration, ApplicationDbContext db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var adminIds = (await users.GetUsersInRoleAsync("Admin")).Select(user => user.Id).ToArray();
        var students = await users.Users.AsNoTracking().Where(user => !adminIds.Contains(user.Id))
            .OrderBy(user => user.Email).ToListAsync();
        return View(students.Select(user => new StudentAccountRow(user.Email!, user.PasswordHash is not null,
            AccountAccess.IsSuspended(user), user.LockoutEnabled && user.LockoutEnd > DateTimeOffset.UtcNow)).ToArray());
    }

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
            if (await users.IsInRoleAsync(user, "Admin"))
            {
                ModelState.AddModelError(string.Empty, "Choose a student account.");
                return View(input);
            }
            if (AccountAccess.IsSuspended(user))
            {
                ModelState.AddModelError(string.Empty, "Reactivate the account before issuing a link.");
                return View(input);
            }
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
        if (user is null || AccountAccess.IsSuspended(user) || !await users.HasPasswordAsync(user) ||
            await users.IsInRoleAsync(user, "Admin"))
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

    [HttpPost("suspend")]
    public Task<IActionResult> Suspend(CreateStudentInput input) => SetSuspensionAsync(input, suspended: true);

    [HttpPost("reactivate")]
    public Task<IActionResult> Reactivate(CreateStudentInput input) => SetSuspensionAsync(input, suspended: false);

    private async Task<IActionResult> SetSuspensionAsync(CreateStudentInput input, bool suspended)
    {
        if (!ModelState.IsValid)
            return BadRequest();
        var user = await users.FindByEmailAsync(input.Email.Trim());
        if (user is null || await users.IsInRoleAsync(user, "Admin"))
            return NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (!user.LockoutEnabled && !(await users.SetLockoutEnabledAsync(user, true)).Succeeded)
            return Conflict();
        if (!(await users.SetLockoutEndDateAsync(user, suspended ? DateTimeOffset.MaxValue : null)).Succeeded ||
            !(await users.ResetAccessFailedCountAsync(user)).Succeeded ||
            !(await users.UpdateSecurityStampAsync(user)).Succeeded)
            return Conflict();
        await transaction.CommitAsync();
        return RedirectToAction(nameof(Index));
    }
}
