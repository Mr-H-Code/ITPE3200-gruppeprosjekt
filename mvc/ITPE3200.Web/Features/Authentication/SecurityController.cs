using System.Text;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using QRCoder;

namespace ITPE3200.Web.Features.Authentication;

[Route("account/security")]
[EnableRateLimiting("authentication")]
public sealed class SecurityController(
    UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn, ApplicationDbContext db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index() =>
        await PageAsync((await users.GetUserAsync(User))!, new SecurityInput());

    [HttpPost("begin")]
    public async Task<IActionResult> Begin(SecurityInput input)
    {
        var user = (await users.GetUserAsync(User))!;
        if (!await CheckPasswordAsync(user, input))
            return await PageAsync(user, input);
        if (await users.GetTwoFactorEnabledAsync(user))
            return BadRequest();
        if (await users.GetAuthenticatorKeyAsync(user) is null)
        {
            if (!(await users.ResetAuthenticatorKeyAsync(user)).Succeeded)
                return Conflict();
            // Preserve this browser's existing ticket deadline after the stamp changes.
            await signIn.RefreshSignInAsync(user);
        }
        return await PageAsync(user, input, setup: true);
    }

    [HttpPost("enable")]
    public async Task<IActionResult> Enable(SecurityInput input)
    {
        var user = (await users.GetUserAsync(User))!;
        if (!await CheckPasswordAsync(user, input))
            return await PageAsync(user, input);
        if (await users.GetTwoFactorEnabledAsync(user))
            return BadRequest();
        if (!await CheckCodeAsync(user, input, allowRecovery: false))
            return await PageAsync(user, input, setup: true);
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (!(await users.SetTwoFactorEnabledAsync(user, true)).Succeeded)
            return Conflict();
        var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        if (codes is null)
            return Conflict();
        await transaction.CommitAsync();
        await signIn.RefreshSignInAsync(user);
        return await PageAsync(user, input, codes: codes.ToArray());
    }

    [HttpPost("disable")]
    public Task<IActionResult> Disable(SecurityInput input) => ChangeAsync(input, disable: true);

    [HttpPost("recovery-codes")]
    public Task<IActionResult> Codes(SecurityInput input) => ChangeAsync(input, disable: false);

    private async Task<IActionResult> ChangeAsync(SecurityInput input, bool disable)
    {
        var user = (await users.GetUserAsync(User))!;
        if (!await CheckPasswordAsync(user, input))
            return await PageAsync(user, input);
        if (!await users.GetTwoFactorEnabledAsync(user))
            return BadRequest();
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (!await CheckCodeAsync(user, input, allowRecovery: true))
            return await PageAsync(user, input);
        if (disable && (!(await users.SetTwoFactorEnabledAsync(user, false)).Succeeded ||
                        !(await users.ResetAuthenticatorKeyAsync(user)).Succeeded))
            return Conflict();
        var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, disable ? 0 : 10);
        if (codes is null)
            return Conflict();
        await transaction.CommitAsync();
        await signIn.RefreshSignInAsync(user);
        return await PageAsync(user, input, codes: codes.ToArray());
    }

    private async Task<bool> CheckPasswordAsync(IdentityUser user, SecurityInput input)
    {
        if (!ModelState.IsValid)
            return false;
        if ((await signIn.CheckPasswordSignInAsync(user, input.Password, lockoutOnFailure: true)).Succeeded)
            return true;
        ModelState.AddModelError(string.Empty, "Unable to change security settings.");
        return false;
    }

    private async Task<bool> CheckCodeAsync(IdentityUser user, SecurityInput input, bool allowRecovery)
    {
        var code = (input.Code ?? "").Replace(" ", "");
        var valid = code.Length != 0 && (allowRecovery && input.UseRecoveryCode
            ? (await users.RedeemTwoFactorRecoveryCodeAsync(user, code)).Succeeded
            : await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider,
                code.Replace("-", "")));
        if (!valid)
            ModelState.AddModelError(string.Empty, "The code is invalid.");
        return valid;
    }

    private async Task<IActionResult> PageAsync(
        IdentityUser user, SecurityInput input, bool setup = false, IReadOnlyList<string>? codes = null)
    {
        input.Enabled = await users.GetTwoFactorEnabledAsync(user);
        input.RecoveryCodes = codes ?? [];
        if (setup && await users.GetAuthenticatorKeyAsync(user) is { } key)
        {
            input.SharedKey = key;
            input.SetupUri = $"otpauth://totp/ITPE3200:{Uri.EscapeDataString(user.Email!)}" +
                             $"?secret={key}&issuer=ITPE3200&digits=6&period=30";
            using var data = QRCodeGenerator.GenerateQrCode(input.SetupUri, QRCodeGenerator.ECCLevel.Q);
            using var qr = new SvgQRCode(data);
            input.QrImage = "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(qr.GetGraphic(4)));
        }
        return View("Index", input);
    }
}
