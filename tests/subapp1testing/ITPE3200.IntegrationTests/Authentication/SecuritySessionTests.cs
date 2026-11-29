using System.Net;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using static ITPE3200.IntegrationTests.Authentication.MvcAuthTestHelpers;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class SecuritySessionTests
{
    private const string Email = "student@example.test";
    private const string Password = "A-valid-test-password-123!";

    [Fact]
    public async Task The_next_request_observes_role_removal_and_account_deletion()
    {
        await using var original = new SecurityWebApplicationFactory();
        await original.CreateAdminAsync(Email, Password);
        var clock = new AuthClock();
        await using var factory = WithClock(original, clock);
        using var client = CreateClient(factory);
        using var login = await PostLoginAsync(client, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/admin/accounts/create")).StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var user = await users.FindByEmailAsync(Email);
            Assert.NotNull(user);
            Assert.True((await users.RemoveFromRoleAsync(user, "Admin")).Succeeded);
        }

        clock.Advance(TimeSpan.FromSeconds(1));
        using var denied = await client.GetAsync("/admin/accounts/create");
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.Equal("/account/denied", denied.Headers.Location?.AbsolutePath);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dashboard")).StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var account = (await users.FindByEmailAsync(Email))!;
            Assert.True((await users.DeleteAsync(account)).Succeeded);
        }
        clock.Advance(TimeSpan.FromSeconds(1));
        using var afterDeletion = await client.GetAsync("/dashboard");
        AssertLoginRedirect(afterDeletion);
    }

    [Fact]
    public async Task Only_the_intact_secure_browser_session_cookie_authenticates()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Email, Password);
        using var student = CreateClient(factory);
        using var login = await PostLoginAsync(student, Email, Password, @"/\external.example.test/steal");
        Assert.Equal("/dashboard", login.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var cookie = ReadApplicationCookie(factory, login);
        Assert.True(cookie.Secure);
        Assert.True(cookie.HttpOnly);
        Assert.Equal(SameSiteMode.Lax, cookie.SameSite);
        Assert.Null(cookie.Expires);
        Assert.Null(cookie.MaxAge);

        using var validCopy = CreateClient(factory);
        validCopy.DefaultRequestHeaders.Add("Cookie", $"{cookie.Name}={cookie.Value}");
        Assert.Equal(HttpStatusCode.OK, (await validCopy.GetAsync("/dashboard")).StatusCode);

        var corrupted = cookie.Value.ToString().ToCharArray();
        var position = corrupted.Length / 2;
        corrupted[position] = corrupted[position] == 'A' ? 'B' : 'A';
        using var forgedCopy = CreateClient(factory);
        forgedCopy.DefaultRequestHeaders.Add("Cookie", $"{cookie.Name}={new string(corrupted)}");
        using var response = await forgedCopy.GetAsync("/dashboard");
        AssertLoginRedirect(response);
    }

    private static SetCookieHeaderValue ReadApplicationCookie(
        WebApplicationFactory<Program> factory, HttpResponseMessage response)
    {
        var options = factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        return SetCookieHeaderValue.Parse(response.Headers.GetValues("Set-Cookie")
            .Single(header => header.StartsWith(options.Cookie.Name + "=", StringComparison.Ordinal)));
    }

    private static void AssertLoginRedirect(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/login", response.Headers.Location?.AbsolutePath);
        AssertSensitiveHeaders(response);
    }
}
