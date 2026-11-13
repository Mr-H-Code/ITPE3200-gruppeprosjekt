using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using static ITPE3200.IntegrationTests.Authentication.MvcAuthTestHelpers;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class TwoFactorFlowTests
{
    [Theory]
    [InlineData("/account/reset-password")]
    [InlineData("/account/two-factor")]
    public async Task New_public_auth_routes_share_the_existing_request_budget(string path)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        for (var request = 0; request < 30; request++)
        {
            using var accepted = await client.GetAsync(path);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, accepted.StatusCode);
        }
        using var rejected = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.CacheControl?.NoStore);
        Assert.True(rejected.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task QR_manual_key_and_setup_link_enroll_the_same_standard_authenticator()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Student, Password);
        using var client = await SignedInAsync(factory);
        var (key, codes, html) = await EnrollAsync(client);
        Assert.Contains($"<code id=\"shared-key\">{key}</code>", html);
        var uri = new Uri(Field(html, "setup-uri"));
        Assert.Equal("otpauth", uri.Scheme);
        Assert.Equal("totp", uri.Host);
        Assert.Equal("6", QueryHelpers.ParseQuery(uri.Query)["digits"].ToString());
        var image = Regex.Match(WebUtility.HtmlDecode(html), "src=\"data:image/svg\\+xml;base64,([^\"]+)\"");
        Assert.True(image.Success);
        Assert.Contains("<svg", Encoding.UTF8.GetString(Convert.FromBase64String(image.Groups[1].Value)));
        Assert.Equal(10, codes.Distinct().Count());
        var page = await client.GetStringAsync("/account/security");
        Assert.DoesNotContain(key, page);
        Assert.DoesNotContain(codes[0], page);
        Assert.DoesNotContain(Password, html);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = (await users.FindByEmailAsync(Student))!;
        Assert.True(await users.GetTwoFactorEnabledAsync(user));
        Assert.False(user.EmailConfirmed);
    }

    [Fact]
    public async Task Password_alone_cannot_authenticate_and_correct_code_completes_login()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Student, Password);
        using var enrollment = await SignedInAsync(factory);
        var (key, _, _) = await EnrollAsync(enrollment);
        using var client = CreateClient(factory);
        using var challenge = await PostLoginAsync(client, Student, Password, "https://external.example.test");
        Assert.StartsWith("/account/two-factor", challenge.Headers.Location?.OriginalString);
        var name = factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.TwoFactorUserIdScheme).Cookie.Name;
        var cookie = SetCookieHeaderValue.Parse(challenge.Headers.GetValues("Set-Cookie")
            .Single(value => value.StartsWith(name + "=", StringComparison.Ordinal)));
        Assert.True(cookie.Secure);
        Assert.True(cookie.HttpOnly);
        Assert.Null(cookie.Expires);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
        using var invalid = await FormAsync(client, "/account/two-factor", new() { ["Code"] = "invalid" });
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        using var response = await FormAsync(client, "/account/two-factor", new()
        {
            ["Code"] = Totp(key), ["ReturnUrl"] = "//external.example.test"
        });
        Assert.Equal("/dashboard", response.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task A_code_without_a_password_verified_ticket_cannot_sign_in()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Student, Password);
        using var enrollment = await SignedInAsync(factory);
        var (key, _, _) = await EnrollAsync(enrollment);
        using var visitor = CreateClient(factory);
        using var response = await FormAsync(visitor, "/account/two-factor", new()
        {
            ["Code"] = Totp(key), ["Email"] = Student, ["UserId"] = "forged"
        });
        Assert.Equal("/account/login", response.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await visitor.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Recovery_codes_work_once_and_require_the_correct_password_first()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Student, Password);
        using var enrollment = await SignedInAsync(factory);
        var (_, codes, _) = await EnrollAsync(enrollment);
        using var first = CreateClient(factory);
        Assert.Equal(HttpStatusCode.OK, (await PostLoginAsync(first, Student, "incorrect password")).StatusCode);
        Assert.Equal("/account/login", (await FormAsync(first, "/account/two-factor",
            new() { ["Code"] = codes[0], ["UseRecoveryCode"] = "true" })).Headers.Location?.OriginalString);
        using var challenge = await PostLoginAsync(first, Student, Password);
        using var accepted = await FormAsync(first, "/account/two-factor", new() { ["Code"] = codes[0], ["UseRecoveryCode"] = "true" });
        Assert.Equal("/dashboard", accepted.Headers.Location?.OriginalString);
        using var second = CreateClient(factory);
        using var secondChallenge = await PostLoginAsync(second, Student, Password);
        using var reused = await FormAsync(second, "/account/two-factor", new() { ["Code"] = codes[0], ["UseRecoveryCode"] = "true" });
        Assert.Equal(HttpStatusCode.OK, reused.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await second.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Enrollment_and_security_changes_require_antiforgery_password_and_code()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Student, Password);
        using var client = await SignedInAsync(factory);
        Assert.Equal(HttpStatusCode.BadRequest, (await FormAsync(client, "/account/security/begin",
            new() { ["Password"] = Password }, csrf: false)).StatusCode);
        using var wrongPassword = await FormAsync(client, "/account/security/begin", new() { ["Password"] = "wrong" });
        Assert.DoesNotContain("id=\"shared-key\"", await wrongPassword.Content.ReadAsStringAsync());
        var (key, codes, _) = await EnrollAsync(client);
        using var denied = await FormAsync(client, "/account/security/disable", new() { ["Password"] = Password, ["Code"] = "invalid" });
        Assert.Contains("The code is invalid.", await denied.Content.ReadAsStringAsync());
        using var replaced = await FormAsync(client, "/account/security/recovery-codes",
            new() { ["Password"] = Password, ["Code"] = Totp(key) });
        var newCodes = Codes(await replaced.Content.ReadAsStringAsync());
        Assert.Equal(10, newCodes.Length);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = (await users.FindByEmailAsync(Student))!;
        Assert.False((await users.RedeemTwoFactorRecoveryCodeAsync(user, codes[0])).Succeeded);
        using var disabled = await FormAsync(client, "/account/security/disable",
            new() { ["Password"] = Password, ["Code"] = newCodes[0], ["UseRecoveryCode"] = "true" });
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        using var fresh = factory.Services.CreateScope();
        var freshUsers = fresh.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var freshUser = (await freshUsers.FindByEmailAsync(Student))!;
        Assert.False(await freshUsers.GetTwoFactorEnabledAsync(freshUser));
        Assert.Equal(0, await freshUsers.CountRecoveryCodesAsync(freshUser));
        using var visitor = CreateClient(factory);
        Assert.Equal("/dashboard", (await PostLoginAsync(visitor, Student, Password)).Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Password_reset_revokes_pending_two_factor_tickets_and_preserves_two_factor()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Student, Password);
        await factory.CreateAdminAsync(Admin, Password);
        using var enrollment = await SignedInAsync(factory);
        var (key, codes, _) = await EnrollAsync(enrollment);
        using var pending = CreateClient(factory);
        using var challenge = await PostLoginAsync(pending, Student, Password);
        using var admin = await SignedInAsync(factory, Admin);
        var link = await ResetLinkAsync(admin);
        using var stale = await FormAsync(pending, "/account/two-factor", new() { ["Code"] = Totp(key) });
        Assert.Equal("/account/login", stale.Headers.Location?.OriginalString);
        using var resetting = CreateClient(factory);
        using var reset = await FormAsync(resetting, "/account/reset-password", ResetForm(link));
        Assert.Equal("/account/login", reset.Headers.Location?.OriginalString);
        using var login = await PostLoginAsync(resetting, Student, NewPassword);
        Assert.StartsWith("/account/two-factor", login.Headers.Location?.OriginalString);
        Assert.Equal("/dashboard", (await FormAsync(resetting, "/account/two-factor",
            new() { ["Code"] = codes[0], ["UseRecoveryCode"] = "true" })).Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Enrollment_preserves_the_original_one_hour_session_deadline()
    {
        await using var original = new SecurityWebApplicationFactory();
        await original.CreateStudentAsync(Student, Password);
        var clock = new AuthClock();
        await using var factory = WithClock(original, clock);
        using var client = CreateClient(factory);
        using var login = await PostLoginAsync(client, Student, Password);
        clock.Advance(TimeSpan.FromMinutes(59));
        await EnrollAsync(client);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dashboard")).StatusCode);
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Pending_two_factor_ticket_expires_after_five_minutes()
    {
        await using var original = new SecurityWebApplicationFactory();
        await original.CreateStudentAsync(Student, Password);
        using var enrollment = await SignedInAsync(original);
        var (key, _, _) = await EnrollAsync(enrollment);
        var clock = new AuthClock();
        await using var factory = WithClock(original, clock);
        using var client = CreateClient(factory);
        using var login = await PostLoginAsync(client, Student, Password);
        clock.Advance(TimeSpan.FromMinutes(6));
        using var response = await FormAsync(client, "/account/two-factor", new() { ["Code"] = Totp(key) });
        Assert.Equal("/account/login", response.Headers.Location?.OriginalString);
    }
}
