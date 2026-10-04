using System.Net;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class SqliteActivationRaceTests
{
    private const string Email = "sqlite-race@example.test";
    private const string Password = "a long activation test password";

    [Theory]
    [InlineData(5)] // SQLITE_BUSY
    [InlineData(6)] // SQLITE_LOCKED
    public async Task Sqlite_lock_failure_is_handled_and_does_not_consume_the_activation_link(int errorCode)
    {
        await using var original = new SecurityWebApplicationFactory();
        var interceptor = new RejectFirstPasswordWrite(errorCode);
        await using var factory = original.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddDbContext<ApplicationDbContext>(
                options => options.AddInterceptors(interceptor))));

        string userId, token;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var user = new IdentityUser { UserName = Email, Email = Email };
            Assert.True((await users.CreateAsync(user)).Succeeded);
            userId = user.Id;
            token = await users.GeneratePasswordResetTokenAsync(user);
        }
        using var client = CreateClient(factory);
        using var rejected = await ActivateAsync(client, userId, token);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var user = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.SingleAsync();
            Assert.Null(user.PasswordHash);
        }
        // A failed storage write must not invalidate an otherwise unused link.
        using var retry = await ActivateAsync(client, userId, token);
        Assert.Equal(HttpStatusCode.Redirect, retry.StatusCode);
        using var verification = factory.Services.CreateScope();
        var manager = verification.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var activated = await manager.FindByIdAsync(userId);
        Assert.NotNull(activated);
        Assert.True(await manager.CheckPasswordAsync(activated, Password));
    }

    private static async Task<HttpResponseMessage> ActivateAsync(HttpClient client, string userId, string token)
    {
        var html = await client.GetStringAsync("/account/login");
        return await client.PostAsync("/account/activate", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserId"] = userId,
            ["Token"] = token,
            ["Password"] = Password,
            ["ConfirmPassword"] = Password,
            ["__RequestVerificationToken"] = ReadAntiforgeryToken(html)
        }));
    }

    private sealed class RejectFirstPasswordWrite(int errorCode) : SaveChangesInterceptor
    {
        private int _rejected;
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<IdentityUser>().Any(entry =>
                    entry.State == EntityState.Modified && entry.Entity.Email == Email && entry.Entity.PasswordHash is not null)
                && Interlocked.Exchange(ref _rejected, 1) == 0)
                throw new DbUpdateException("Simulated concurrent SQLite write.", new SqliteException("Database is locked.", errorCode));
            return new(result);
        }
    }
}
