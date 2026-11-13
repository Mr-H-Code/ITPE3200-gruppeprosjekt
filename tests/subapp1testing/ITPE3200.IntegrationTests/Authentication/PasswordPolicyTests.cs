using System.Net;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class PasswordPolicyTests
{
    private const string Email = "student@example.test";

    [Theory]
    [InlineData(14, false)]
    [InlineData(15, true)]
    [InlineData(64, true)]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public async Task Initial_admin_password_obeys_the_length_bounds(int length, bool accepted)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        var html = await client.GetStringAsync("/setup");
        var password = PasswordOfLength(length);

        using var response = await client.PostAsync("/setup",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = Email,
                ["Password"] = password,
                ["ConfirmPassword"] = password,
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(html)
            }));

        Assert.Equal(accepted ? HttpStatusCode.Redirect : HttpStatusCode.OK, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = await users.FindByEmailAsync(Email);
        if (accepted)
        {
            Assert.NotNull(user);
            Assert.True(await users.CheckPasswordAsync(user, password));
            Assert.True(await users.IsInRoleAsync(user, "Admin"));
            Assert.Equal(1, await db.InitialSetupCompletions.CountAsync());
        }
        else
        {
            Assert.Null(user);
            Assert.Equal(0, await db.Roles.CountAsync());
            Assert.Equal(0, await db.InitialSetupCompletions.CountAsync());
        }
    }

    [Theory]
    [InlineData(14)]
    [InlineData(129)]
    public async Task Rejected_activation_password_does_not_consume_the_setup_link(int length)
    {
        await using var factory = new SecurityWebApplicationFactory();
        var link = await CreatePendingAccountAsync(factory);
        using var client = CreateClient(factory);

        using var rejected = await PostActivationAsync(client, link, PasswordOfLength(length));
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var user = await users.FindByEmailAsync(Email);
            Assert.NotNull(user);
            Assert.False(await users.HasPasswordAsync(user));
        }

        using var retry = await PostActivationAsync(client, link, "orchard lantern");
        Assert.Equal(HttpStatusCode.Redirect, retry.StatusCode);
        using var login = await PostLoginAsync(client, Email, "orchard lantern");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
    }

    [Theory]
    [InlineData("orchard lantern")]
    [InlineData("blåbær skogen vandring")]
    [InlineData(" orchard lantern ")]
    public async Task Passphrases_can_be_activated_and_used_without_modification(string password)
    {
        await using var factory = new SecurityWebApplicationFactory();
        var link = await CreatePendingAccountAsync(factory);
        using var client = CreateClient(factory);

        using var activation = await PostActivationAsync(client, link, password);
        Assert.Equal(HttpStatusCode.Redirect, activation.StatusCode);
        using var login = await PostLoginAsync(client, Email, password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dashboard")).StatusCode);

        if (password != password.Trim())
        {
            using var otherBrowser = CreateClient(factory);
            using var changedPassword = await PostLoginAsync(otherBrowser, Email, password.Trim());
            Assert.Equal(HttpStatusCode.OK, changedPassword.StatusCode);
            Assert.Contains("Unable to sign in.", await changedPassword.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Overlong_login_input_is_rejected_before_checking_the_password()
    {
        await using var factory = new SecurityWebApplicationFactory();
        var password = PasswordOfLength(129);
        // Seed a hash outside the MVC forms to prove that login's input bound is enforced.
        await factory.CreateStudentAsync(Email, password);
        using var client = CreateClient(factory);

        using var response = await PostLoginAsync(client, Email, password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("maximum length of 128", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = await users.FindByEmailAsync(Email);
        Assert.NotNull(user);
        Assert.Equal(0, await users.GetAccessFailedCountAsync(user));
    }

    [Fact]
    public async Task Existing_short_password_still_signs_in_after_creation_policy_changes()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        var password = PasswordOfLength(14);
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<IdentityUser>>();
            var user = new IdentityUser { UserName = Email, Email = Email };
            Assert.True((await users.CreateAsync(user)).Succeeded);
            // Simulate a stored account created under the previous password policy.
            user.PasswordHash = hasher.HashPassword(user, password);
            Assert.True((await users.UpdateAsync(user)).Succeeded);
        }

        using var client = CreateClient(factory);
        using var response = await PostLoginAsync(client, Email, password);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Maximum_length_password_can_sign_in()
    {
        await using var factory = new SecurityWebApplicationFactory();
        var password = PasswordOfLength(128);
        await factory.CreateStudentAsync(Email, password);
        using var client = CreateClient(factory);

        using var response = await PostLoginAsync(client, Email, password);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dashboard")).StatusCode);
    }

    private static string PasswordOfLength(int length) => "Aa1!" + new string('x', length - 4);

    private static async Task<string> CreatePendingAccountAsync(SecurityWebApplicationFactory factory)
    {
        await factory.InitializeDatabaseAsync();
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = new IdentityUser { UserName = Email, Email = Email };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        return QueryHelpers.AddQueryString("/account/activate", new Dictionary<string, string?>
        {
            ["userId"] = user.Id,
            ["token"] = await users.GeneratePasswordResetTokenAsync(user)
        });
    }

    private static async Task<HttpResponseMessage> PostActivationAsync(
        HttpClient client, string link, string password)
    {
        var query = QueryHelpers.ParseQuery(new Uri(client.BaseAddress!, link).Query);
        var html = await client.GetStringAsync(link);
        return await client.PostAsync("/account/activate",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["UserId"] = query["userId"].ToString(),
                ["Token"] = query["token"].ToString(),
                ["Password"] = password,
                ["ConfirmPassword"] = password,
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(html)
            }));
    }
}
