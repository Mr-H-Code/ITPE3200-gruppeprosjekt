using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class SecurityWebApplicationFactory : WebApplicationFactory<Program>
{
    // Many test apps share one process; avoid exhausting Linux file watchers.
    static SecurityWebApplicationFactory() =>
        Environment.SetEnvironmentVariable("DOTNET_USE_POLLING_FILE_WATCHER", "1");

    private readonly SqliteConnection _connection;
    private readonly bool _fileDatabase;
    private readonly string _environment;
    private readonly string? _setupKey;
    private readonly IInterceptor? _interceptor;
    private readonly TimeSpan? _tokenLifespan;

    public SecurityWebApplicationFactory(
        string? databasePath = null,
        string environment = "Development",
        string? setupKey = null,
        TimeSpan? tokenLifespan = null,
        IInterceptor? interceptor = null)
    {
        _interceptor = interceptor;
        _fileDatabase = databasePath is not null;
        _environment = environment;
        _setupKey = setupKey;
        _tokenLifespan = tokenLifespan;
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath ?? ":memory:",
            Pooling = false,
            DefaultTimeout = 5
        }.ToString());
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.AddDbContext<ApplicationDbContext>(options =>
            {
                if (_interceptor is not null)
                    options.AddInterceptors(_interceptor);
                if (_fileDatabase)
                    options.UseSqlite(_connection.ConnectionString);
                else
                    options.UseSqlite(_connection);
            });
            if (_tokenLifespan is { } lifespan)
                services.Configure<DataProtectionTokenProviderOptions>(options =>
                    options.TokenLifespan = lifespan);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureHostConfiguration(configuration =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _connection.ConnectionString,
                ["InitialSetup:Key"] = _setupKey,
                ["PublicOrigin"] = "https://localhost"
            }));
        return base.CreateHost(builder);
    }

    public async Task InitializeDatabaseAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
    }

    public async Task CreateStudentAsync(string email, string password, bool emailConfirmed = false)
    {
        await InitializeDatabaseAsync();
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var result = await users.CreateAsync(new IdentityUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = emailConfirmed
        }, password);
        EnsureSucceeded(result);
    }

    public async Task CreateAdminAsync(string email, string password)
    {
        await CreateStudentAsync(email, password);
        using var scope = Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();

        if (!await roles.RoleExistsAsync("Admin"))
            EnsureSucceeded(await roles.CreateAsync(new IdentityRole("Admin")));

        var user = await users.FindByEmailAsync(email)
            ?? throw new InvalidOperationException("Test admin was not created.");
        EnsureSucceeded(await users.AddToRoleAsync(user, "Admin"));
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                string.Join("; ", result.Errors.Select(error => error.Description)));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _connection.Dispose();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
