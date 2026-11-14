using System.Net;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class SecuritySessionTests
{
    private const string Email = "student@example.test";
    private const string Password = "A-valid-test-password-123!";
    private const string NewPassword = "Another-valid-password-456!";

    [Fact]
    public async Task Login_issues_a_secure_http_only_browser_session_cookie()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Email, Password);
        using var client = CreateClient(factory);

        using var response = await PostLoginAsync(client, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var cookie = ReadApplicationCookie(factory, response);
        Assert.True(cookie.Secure);
        Assert.True(cookie.HttpOnly);
        Assert.Equal(SameSiteMode.Lax, cookie.SameSite);
        Assert.Null(cookie.Expires);
        Assert.Null(cookie.MaxAge);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Session_expires_after_one_hour_even_with_activity(bool activityBeforeExpiry)
    {
        await using var original = new SecurityWebApplicationFactory();
        await original.CreateStudentAsync(Email, Password);
        var clock = new TestClock();
        await using var factory = WithClock(original, clock);
        using var client = CreateClient(factory);
        using var login = await PostLoginAsync(client, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        clock.Advance(TimeSpan.FromMinutes(59));
        if (activityBeforeExpiry)
        {
            using var active = await client.GetAsync("/dashboard");
            Assert.Equal(HttpStatusCode.OK, active.StatusCode);
        }

        clock.Advance(TimeSpan.FromMinutes(2));
        using var expired = await client.GetAsync("/dashboard");
        AssertLoginRedirect(expired);
    }

    [Fact]
    public async Task Changing_the_security_stamp_revokes_existing_sessions()
    {
        await using var original = new SecurityWebApplicationFactory();
        await original.CreateStudentAsync(Email, Password);
        var clock = new TestClock();
        await using var factory = WithClock(original, clock);
        using var first = CreateClient(factory);
        using var second = CreateClient(factory);
        using var firstLogin = await PostLoginAsync(first, Email, Password);
        using var secondLogin = await PostLoginAsync(second, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, firstLogin.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, secondLogin.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var user = await users.FindByEmailAsync(Email);
            Assert.NotNull(user);
            Assert.True((await users.UpdateSecurityStampAsync(user)).Succeeded);
        }

        clock.Advance(TimeSpan.FromSeconds(1));
        using var firstRequest = await first.GetAsync("/dashboard");
        using var secondRequest = await second.GetAsync("/dashboard");
        AssertLoginRedirect(firstRequest);
        AssertLoginRedirect(secondRequest);

        using var freshLogin = await PostLoginAsync(first, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, freshLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Password_reset_revokes_the_old_session_and_old_password()
    {
        await using var original = new SecurityWebApplicationFactory();
        await original.CreateStudentAsync(Email, Password);
        var clock = new TestClock();
        await using var factory = WithClock(original, clock);
        using var client = CreateClient(factory);
        using var login = await PostLoginAsync(client, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var user = await users.FindByEmailAsync(Email);
            Assert.NotNull(user);
            var token = await users.GeneratePasswordResetTokenAsync(user);
            Assert.True((await users.ResetPasswordAsync(user, token, NewPassword)).Succeeded);
        }

        clock.Advance(TimeSpan.FromSeconds(1));
        using var oldSession = await client.GetAsync("/dashboard");
        AssertLoginRedirect(oldSession);
        using var oldPassword = await PostLoginAsync(client, Email, Password);
        Assert.Equal(HttpStatusCode.OK, oldPassword.StatusCode);
        Assert.Contains("Unable to sign in.", await oldPassword.Content.ReadAsStringAsync());
        using var newPassword = await PostLoginAsync(client, Email, NewPassword);
        Assert.Equal(HttpStatusCode.Redirect, newPassword.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Deleted_account_cannot_keep_using_an_existing_session()
    {
        await using var original = new SecurityWebApplicationFactory();
        await original.CreateStudentAsync(Email, Password);
        var clock = new TestClock();
        await using var factory = WithClock(original, clock);
        using var client = CreateClient(factory);
        using var login = await PostLoginAsync(client, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var user = await users.FindByEmailAsync(Email);
            Assert.NotNull(user);
            Assert.True((await users.DeleteAsync(user)).Succeeded);
        }

        clock.Advance(TimeSpan.FromSeconds(1));
        using var response = await client.GetAsync("/dashboard");
        AssertLoginRedirect(response);
    }

    [Fact]
    public async Task Removing_admin_role_removes_admin_access_on_the_next_request()
    {
        await using var original = new SecurityWebApplicationFactory();
        await original.CreateAdminAsync(Email, Password);
        var clock = new TestClock();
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
    }

    [Fact]
    public async Task Tampered_authentication_cookie_is_rejected()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Email, Password);
        using var student = CreateClient(factory);
        using var login = await PostLoginAsync(student, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var cookie = ReadApplicationCookie(factory, login);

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

    private static WebApplicationFactory<Program> WithClock(
        SecurityWebApplicationFactory original, TestClock clock) =>
        original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Configure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme,
                options => options.TimeProvider = clock);
            services.Configure<SecurityStampValidatorOptions>(options => options.TimeProvider = clock);
        }));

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
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now += duration;
    }
}
