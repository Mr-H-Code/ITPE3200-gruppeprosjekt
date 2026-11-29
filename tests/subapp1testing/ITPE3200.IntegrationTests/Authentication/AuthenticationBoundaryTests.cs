using System.Net;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class AuthenticationBoundaryTests
{
    private const string Email = "student@example.test";
    private const string Password = "A-valid-test-password-123!";

    [Fact]
    public async Task Unknown_accounts_wrong_passwords_and_lockout_return_the_same_login_error()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password);

        using var unknown = await PostLoginAsync(client, "unknown@example.test", Password);
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.Contains("Unable to sign in.", await unknown.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failedResponse = await PostLoginAsync(client, Email, "incorrect-password");
            Assert.Equal(HttpStatusCode.OK, failedResponse.StatusCode);
            Assert.Contains("Unable to sign in.", await failedResponse.Content.ReadAsStringAsync());
        }

        using var response = await PostLoginAsync(client, Email, Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Unable to sign in.", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Login_and_logout_require_antiforgery_and_preserve_the_current_session_on_rejection()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Email, Password);
        using var client = CreateClient(factory);
        using var loginPage = await client.GetAsync("/account/login");
        var options = factory.Services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value;
        var cookie = SetCookieHeaderValue.ParseList(loginPage.Headers.GetValues("Set-Cookie").ToList())
            .Single(value => value.Name.ToString() == options.Cookie.Name);
        Assert.True(cookie.Secure);
        Assert.True(cookie.HttpOnly);
        Assert.Equal(SameSiteMode.Strict, cookie.SameSite);
        using var rejected = await MvcAuthTestHelpers.FormAsync(client, "/account/login",
            new() { ["Email"] = Email, ["Password"] = Password }, csrf: false);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);

        using var login = await PostLoginAsync(client, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        using var logout = await MvcAuthTestHelpers.FormAsync(client, "/account/logout", new(), csrf: false);
        Assert.Equal(HttpStatusCode.BadRequest, logout.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Theory]
    [InlineData(false, "/account/login")]
    [InlineData(true, "/account/denied")]
    public async Task Account_creation_and_reset_link_issuance_require_an_admin(
        bool signedIn, string redirectPath)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password);

        if (signedIn)
        {
            using var loginResponse = await PostLoginAsync(client, Email, Password);
            Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);
        }

        using var before = factory.Services.CreateScope();
        var stamp = (await before.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>()
            .FindByEmailAsync(Email))!.SecurityStamp;
        using var page = await client.GetAsync("/admin/accounts/create");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal(redirectPath, page.Headers.Location?.AbsolutePath);

        using var response = await MvcAuthTestHelpers.FormAsync(client, "/admin/accounts/create",
            new() { ["Email"] = "new.student@example.test" }, tokenPage: signedIn ? "/dashboard" : "/account/login");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(redirectPath, response.Headers.Location?.AbsolutePath);
        using var reset = await MvcAuthTestHelpers.FormAsync(client, "/admin/accounts/reset", new() { ["Email"] = Email });
        Assert.Equal(redirectPath, reset.Headers.Location?.AbsolutePath);

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        Assert.Null(await users.FindByEmailAsync("new.student@example.test"));
        Assert.Equal(stamp, (await users.FindByEmailAsync(Email))!.SecurityStamp);
    }
}
