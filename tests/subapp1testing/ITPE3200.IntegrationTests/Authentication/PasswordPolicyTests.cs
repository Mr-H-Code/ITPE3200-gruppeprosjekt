using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class PasswordPolicyTests
{
    private const string Email = "student@example.test";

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

    private static string PasswordOfLength(int length) => "Aa1!" + new string('x', length - 4);
}
