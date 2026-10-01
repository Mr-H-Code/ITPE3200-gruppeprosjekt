using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class SecurityWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public SecurityWebApplicationFactory() => _connection.Open();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlite(_connection));
        });
    }

    public async Task CreateStudentAsync(string email, string password, bool emailConfirmed = true)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var result = await userManager.CreateAsync(new IdentityUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = emailConfirmed
        }, password);

        if (!result.Succeeded)
            throw new InvalidOperationException(
                string.Join("; ", result.Errors.Select(error => error.Description)));
    }

    public async Task CreateAdminAsync(string email, string password)
{
    await CreateStudentAsync(email, password);

    using var scope = Services.CreateScope();
    var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();

    if (!await roles.RoleExistsAsync("Admin"))
    {
        var roleResult = await roles.CreateAsync(new IdentityRole("Admin"));
        if (!roleResult.Succeeded)
            throw new InvalidOperationException(
                string.Join("; ", roleResult.Errors.Select(error => error.Description)));
    }

    var user = await users.FindByEmailAsync(email)
        ?? throw new InvalidOperationException("Test admin was not created.");

    var result = await users.AddToRoleAsync(user, "Admin");
    if (!result.Succeeded)
        throw new InvalidOperationException(
            string.Join("; ", result.Errors.Select(error => error.Description)));
}

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _connection.Dispose();

        base.Dispose(disposing);
    }
}
