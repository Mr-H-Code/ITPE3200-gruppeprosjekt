using System.Net;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class AuthenticationRequestLimitTests
{
    private const string Email = "student@example.test";
    private const string Password = "A-valid-test-password-123!";
    private const string ClientIpHeader = "X-Test-Client-IP";
    private const string RejectionMessage = "Too many authentication requests. Try again shortly.";

    [Theory]
    [InlineData("/account/login", HttpStatusCode.OK)]
    [InlineData("/setup", HttpStatusCode.OK)]
    [InlineData("/account/activate", HttpStatusCode.BadRequest)]
    public async Task Public_authentication_pages_reject_requests_over_the_budget(
        string path, HttpStatusCode normalStatus)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        for (var request = 0; request < 30; request++)
        {
            using var accepted = await client.GetAsync(path);
            Assert.Equal(normalStatus, accepted.StatusCode);
        }

        using var rejected = await client.GetAsync(path);
        await AssertRateLimitedAsync(rejected);
    }

    [Fact]
    public async Task Budget_is_shared_across_auth_routes_and_browsers_and_uses_connection_ip()
    {
        await using var original = new SecurityWebApplicationFactory();
        await using var factory = original.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IStartupFilter, TestClientIpStartupFilter>()));
        using var first = CreateClientWithIp(factory, "192.0.2.1");
        await FillBudgetAsync(first);

        using var setup = await first.GetAsync("/setup");
        await AssertRateLimitedAsync(setup);

        using var sameIp = CreateClientWithIp(factory, "192.0.2.1");
        sameIp.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.2");
        sameIp.DefaultRequestHeaders.Add("Forwarded", "for=192.0.2.2");
        using var activation = await sameIp.GetAsync("/account/activate");
        await AssertRateLimitedAsync(activation);

        using var differentIp = CreateClientWithIp(factory, "192.0.2.2");
        Assert.Equal(HttpStatusCode.OK, (await differentIp.GetAsync("/account/login")).StatusCode);
    }

    [Fact]
    public async Task Rate_limited_login_does_not_create_a_session_or_count_a_password_failure()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Email, Password);
        using var client = CreateClient(factory);
        var html = await client.GetStringAsync("/account/login");
        await FillBudgetAsync(client, alreadyUsed: 1);

        using var response = await client.PostAsync("/account/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = Email,
                ["Password"] = Password,
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(html)
            }));
        await AssertRateLimitedAsync(response);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = await users.FindByEmailAsync(Email);
        Assert.NotNull(user);
        Assert.Equal(0, await users.GetAccessFailedCountAsync(user));
    }

    [Fact]
    public async Task Rate_limited_initial_setup_creates_nothing()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        var html = await client.GetStringAsync("/setup");
        await FillBudgetAsync(client, alreadyUsed: 1);

        using var response = await client.PostAsync("/setup",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = Email,
                ["Password"] = Password,
                ["ConfirmPassword"] = Password,
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(html)
            }));
        await AssertRateLimitedAsync(response);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(0, await db.Roles.CountAsync());
        Assert.Equal(0, await db.InitialSetupCompletions.CountAsync());
    }

    [Fact]
    public async Task Rate_limited_activation_does_not_set_a_password_or_consume_the_token()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        string userId;
        string token;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var user = new IdentityUser { UserName = Email, Email = Email };
            Assert.True((await users.CreateAsync(user)).Succeeded);
            userId = user.Id;
            token = await users.GeneratePasswordResetTokenAsync(user);
        }

        using var client = CreateClient(factory);
        var link = QueryHelpers.AddQueryString("/account/activate", new Dictionary<string, string?>
        {
            ["userId"] = userId,
            ["token"] = token
        });
        var html = await client.GetStringAsync(link);
        await FillBudgetAsync(client, alreadyUsed: 1);

        using var response = await client.PostAsync("/account/activate",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["UserId"] = userId,
                ["Token"] = token,
                ["Password"] = Password,
                ["ConfirmPassword"] = Password,
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(html)
            }));
        await AssertRateLimitedAsync(response);

        using var checkScope = factory.Services.CreateScope();
        var userManager = checkScope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var account = await userManager.FindByIdAsync(userId);
        Assert.NotNull(account);
        Assert.False(await userManager.HasPasswordAsync(account));
        Assert.True(await userManager.VerifyUserTokenAsync(account,
            userManager.Options.Tokens.PasswordResetTokenProvider,
            UserManager<IdentityUser>.ResetPasswordTokenPurpose, token));
    }

    [Fact]
    public async Task Dashboard_and_logout_remain_available_after_auth_budget_is_exhausted()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Email, Password);
        using var client = CreateClient(factory);
        using var login = await PostLoginAsync(client, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        await FillBudgetAsync(client, alreadyUsed: 2);
        using var limited = await client.GetAsync("/account/login");
        await AssertRateLimitedAsync(limited);

        var dashboard = await client.GetStringAsync("/dashboard");
        using var logout = await client.PostAsync("/account/logout",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(dashboard)
            }));
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
    }

    private static async Task FillBudgetAsync(HttpClient client, int alreadyUsed = 0)
    {
        for (var request = alreadyUsed; request < 30; request++)
        {
            using var response = await client.GetAsync("/account/login");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    private static async Task AssertRateLimitedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Contains(RejectionMessage, await response.Content.ReadAsStringAsync());
        Assert.NotNull(response.Headers.RetryAfter?.Delta);
        Assert.InRange(response.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);
    }

    private static HttpClient CreateClientWithIp(WebApplicationFactory<Program> factory, string ip)
    {
        var client = CreateClient(factory);
        client.DefaultRequestHeaders.Add(ClientIpHeader, ip);
        return client;
    }

    // Test-only middleware: simulate distinct network peers without trusting forwarded headers.
    private sealed class TestClientIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(nextMiddleware => context =>
            {
                if (IPAddress.TryParse(context.Request.Headers[ClientIpHeader].ToString(), out var ip))
                    context.Connection.RemoteIpAddress = ip;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
