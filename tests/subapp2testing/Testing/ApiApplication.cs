using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ITPE3200.Api.Controllers;
using ITPE3200.Api.DTOs;
using ITPE3200.Core.Rooms;
using ITPE3200.Infrastructure.Data;
using ITPE3200.Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Subapp2.Testing;

// A public controller identifies the API assembly without changing its entry point.
internal sealed class ApiApplication : WebApplicationFactory<AuthController>
{
    public const string Password = "subapp two test passphrase";
    public const string Owner = "owner@subapp2.example.test";
    public const string Student = "student@subapp2.example.test";
    public const string Other = "other@subapp2.example.test";
    public const string Admin = "admin@subapp2.example.test";
    public const string SetupKey = "test-only-initial-setup-key";
    public const string JwtKey = "test-only-signing-key-for-subapp-two-at-least-32-bytes";
    public const string Issuer = "subapp2-tests";
    public const string Audience = "subapp2-test-clients";
    public const string FrontendOrigin = "https://frontend.example.test";
    public const string RoomName = "Test room A";
    public const string OtherRoomName = "Test room B";
    public static readonly DateOnly BookingDate = new(2035, 6, 11);

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("itpe3200-subapp2-");
    private readonly bool useKestrel;
    private readonly string environment;
    private string DatabasePath => Path.Combine(directory.FullName, "test.db");
    public int RoomId { get; private set; }
    public int OtherRoomId { get; private set; }
    public string BaseUrl { get; private set; } = null!;

    private ApiApplication(bool useKestrel, string environment)
    {
        this.useKestrel = useKestrel;
        this.environment = environment;
        if (useKestrel) UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
    }

    public static async Task<ApiApplication> StartAsync(bool accounts = true, bool useKestrel = false, string environment = "Testing")
    {
        var app = new ApiApplication(useKestrel, environment);
        try
        {
            await app.InitializeAsync(accounts);
            return app;
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = new SqliteConnectionStringBuilder
            {
                DataSource = DatabasePath, Pooling = false, DefaultTimeout = 10
            }.ToString(),
            ["Jwt:Issuer"] = Issuer, ["Jwt:Audience"] = Audience, ["Jwt:Key"] = JwtKey,
            ["InitialSetup:Key"] = SetupKey, ["Frontend:Origin"] = FrontendOrigin,
            ["Cors:AllowedOrigins:0"] = FrontendOrigin, ["Logging:LogLevel:Default"] = "Warning"
        }));
        return base.CreateHost(builder);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.RemoveAll<BookingClock>();
            services.AddSingleton(new BookingClock(new FrozenClock(), TimeZoneInfo.Utc));
        });
    }

    public async Task InitializeAsync(bool accounts = true)
    {
        StartServer();
        if (useKestrel)
            BaseUrl = Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!
                .Addresses.Single().TrimEnd('/');
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (new SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource != DatabasePath)
            throw new InvalidOperationException("The fixture must only migrate its own temporary database.");
        await db.Database.MigrateAsync();
        var room = new Room { Name = RoomName, Floor = 1, Capacity = 2, IsAvailable = true };
        var other = new Room { Name = OtherRoomName, Floor = 2, Capacity = 4, IsAvailable = true };
        db.Rooms.AddRange(room, other,
            new Room { Name = "Test disabled room", Floor = 1, Capacity = 6, IsAvailable = false });
        await db.SaveChangesAsync();
        RoomId = room.RoomId;
        OtherRoomId = other.RoomId;
        if (!accounts) return;

        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        Ensure(await roles.CreateAsync(new IdentityRole("Admin")));
        foreach (var email in new[] { Owner, Student, Other, Admin })
        {
            var user = new IdentityUser { UserName = email, Email = email };
            Ensure(await users.CreateAsync(user, Password));
            if (email == Admin) Ensure(await users.AddToRoleAsync(user, "Admin"));
        }
    }

    public HttpClient Anonymous()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        if (useKestrel) client.BaseAddress = new Uri(BaseUrl);
        return client;
    }

    public async Task<HttpClient> SignedInAsync(string email = Owner, string password = Password)
    {
        var client = Anonymous();
        try
        {
            using var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
            response.EnsureSuccessStatusCode();
            var login = (await response.Content.ReadFromJsonAsync<LoginResponseDto>())!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public async Task ChangeUserAsync(string email, Func<UserManager<IdentityUser>, IdentityUser, Task> change)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        await change(users, (await users.FindByEmailAsync(email))!);
    }

    public async Task WithDatabaseAsync(Func<ApplicationDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(error => error.Description)));
    }

    public override async ValueTask DisposeAsync()
    {
        try { await base.DisposeAsync(); }
        finally { directory.Delete(recursive: true); }
    }

    private sealed class FrozenClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2035, 6, 10, 6, 0, 0, TimeSpan.Zero);
    }
}
