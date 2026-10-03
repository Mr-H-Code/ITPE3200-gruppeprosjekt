using System.Net;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class InitialAdminSetupTests
{
    private const string Email = "admin@example.test";
    private const string Password = "A-valid-test-password-123!";

    [Fact]
    public async Task Fresh_local_installation_shows_setup()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        using var client = CreateClient(factory);

        using var response = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/setup", response.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/setup")).StatusCode);
    }

    [Fact]
    public async Task First_admin_is_created_and_signed_in()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        using var client = CreateClient(factory);

        using var response = await PostSetupAsync(client);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/dashboard", response.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/admin/accounts/create")).StatusCode);

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var admin = await users.FindByEmailAsync(Email);
        Assert.NotNull(admin);
        Assert.True(await users.IsInRoleAsync(admin, "Admin"));
        Assert.True(await users.CheckPasswordAsync(admin, Password));
        Assert.False(admin.EmailConfirmed);
        Assert.Equal(1, await db.InitialSetupCompletions.CountAsync());
    }

    [Fact]
    public async Task Setup_without_antiforgery_token_changes_nothing()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        using var client = CreateClient(factory);

        using var response = await client.PostAsync("/setup",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = Email,
                ["Password"] = Password,
                ["ConfirmPassword"] = Password
            }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertNothingCreatedAsync(factory);
    }

    [Fact]
    public async Task Rejected_password_leaves_setup_available()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        using var client = CreateClient(factory);

        using var response = await PostSetupAsync(client, password: "weak");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertNothingCreatedAsync(factory);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/setup")).StatusCode);
    }

    [Fact]
    public async Task Failed_role_creation_rolls_back_the_created_user()
    {
        await using var original = new SecurityWebApplicationFactory();
        await using var factory = original.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IRoleValidator<IdentityRole>>(new RejectAdminRoleValidator())));
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();

        using var client = CreateClient(factory);
        using var response = await PostSetupAsync(client);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertNothingCreatedAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/setup")).StatusCode);
    }

    [Fact]
    public async Task Setup_stays_closed_after_restart_even_if_the_admin_is_removed()
    {
        using var database = new TempDatabase();
        await using (var first = new SecurityWebApplicationFactory(database.Path))
        {
            await first.InitializeDatabaseAsync();
            using var client = CreateClient(first);
            using var response = await PostSetupAsync(client);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

            using var scope = first.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.UserRoles.ExecuteDeleteAsync();
            await db.Users.ExecuteDeleteAsync();
            await db.Roles.ExecuteDeleteAsync();
        }

        await using var restarted = new SecurityWebApplicationFactory(database.Path);
        using var visitor = CreateClient(restarted);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/setup")).StatusCode);

        var token = ReadAntiforgeryToken(await visitor.GetStringAsync("/account/login"));
        using var retry = await PostSetupAsync(visitor, token: token);
        Assert.Equal(HttpStatusCode.NotFound, retry.StatusCode);

        using var restartedScope = restarted.Services.CreateScope();
        var restartedDb = restartedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await restartedDb.Users.CountAsync());
        Assert.Equal(1, await restartedDb.InitialSetupCompletions.CountAsync());
    }

    [Fact]
    public async Task Concurrent_setup_requests_create_only_one_admin()
    {
        using var database = new TempDatabase();
        await using var factory = new SecurityWebApplicationFactory(database.Path);
        await factory.InitializeDatabaseAsync();
        using var first = CreateClient(factory);
        using var second = CreateClient(factory);
        var firstToken = ReadAntiforgeryToken(await first.GetStringAsync("/setup"));
        var secondToken = ReadAntiforgeryToken(await second.GetStringAsync("/setup"));

        var responses = await Task.WhenAll(
            PostSetupAsync(first, email: "first@example.test", token: firstToken),
            PostSetupAsync(second, email: "second@example.test", token: secondToken));
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Redirect);
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NotFound);
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, await db.Users.CountAsync());
            Assert.Equal(1, await db.UserRoles.CountAsync());
            Assert.Equal(1, await db.InitialSetupCompletions.CountAsync());
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }
    }

    [Fact]
    public async Task Production_setup_is_disabled_without_an_operator_key()
    {
        await using var factory = new SecurityWebApplicationFactory(environment: "Production");
        await factory.InitializeDatabaseAsync();
        using var client = CreateClient(factory);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/setup")).StatusCode);

        var token = ReadAntiforgeryToken(await client.GetStringAsync("/account/login"));
        using var response = await PostSetupAsync(client, token: token);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await AssertNothingCreatedAsync(factory);
    }

    [Fact]
    public async Task Production_setup_requires_the_correct_operator_key()
    {
        const string key = "a-random-operator-key-used-only-in-this-test";
        await using var factory = new SecurityWebApplicationFactory(
            environment: "Production", setupKey: key);
        await factory.InitializeDatabaseAsync();
        using var client = CreateClient(factory);

        foreach (var incorrectKey in new[] { "", "incorrect" })
        {
            using var rejected = await PostSetupAsync(client, setupKey: incorrectKey);
            Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
            await AssertNothingCreatedAsync(factory);
        }

        using var response = await PostSetupAsync(client, setupKey: key);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/admin/accounts/create")).StatusCode);
    }

    private static async Task<HttpResponseMessage> PostSetupAsync(
        HttpClient client, string email = Email, string password = Password,
        string setupKey = "", string? token = null)
    {
        token ??= ReadAntiforgeryToken(await client.GetStringAsync("/setup"));
        return await client.PostAsync("/setup",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = password,
                ["ConfirmPassword"] = password,
                ["SetupKey"] = setupKey,
                ["__RequestVerificationToken"] = token
            }));
    }

    private static async Task AssertNothingCreatedAsync(WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(0, await db.Roles.CountAsync());
        Assert.Equal(0, await db.InitialSetupCompletions.CountAsync());
    }

    private sealed class RejectAdminRoleValidator : IRoleValidator<IdentityRole>
    {
        public Task<IdentityResult> ValidateAsync(RoleManager<IdentityRole> manager, IdentityRole role) =>
            Task.FromResult(IdentityResult.Failed(new IdentityError
            {
                Description = "Role creation rejected for the rollback test."
            }));
    }

    private sealed class TempDatabase : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), $"itpe3200-setup-{Guid.NewGuid():N}.db");

        public void Dispose()
        {
            foreach (var suffix in new[] { "", "-shm", "-wal" })
                File.Delete(Path + suffix);
        }
    }
}
