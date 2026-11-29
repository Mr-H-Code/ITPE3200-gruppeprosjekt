using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ITPE3200.Core.Bookings;
using ITPE3200.Core.Rooms;
using ITPE3200.Core.Sessions;
using ITPE3200.Infrastructure.Data;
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

namespace ITPE3200.AcceptanceTests;

// A real HTTPS server, but no development database, certificate, or key ring.
internal sealed class MvcBrowserApplication : WebApplicationFactory<Program>
{
    public const string StudentEmail = "student@browser.example.test";
    public const string AdminEmail = "admin@browser.example.test";
    public const string Password = "browser test passphrase";
    public const string RoomName = "Browser room";
    public const string OtherRoomName = "Browser alternate room";

    // Keep the database alive with an anchor; each request gets its own connection.
    // Browsers fetch scripts/styles concurrently, so sharing one connection is unsafe.
    private readonly SqliteConnection connection = new(new SqliteConnectionStringBuilder
    {
        DataSource = $"browser-{Guid.NewGuid():N}", Mode = SqliteOpenMode.Memory,
        Cache = SqliteCacheMode.Shared, Pooling = false
    }.ToString());
    private readonly X509Certificate2 certificate;

    public string BaseUrl { get; private set; } = null!;
    public DateOnly BookingDate { get; } = DateOnly.FromDateTime(DateTime.Today.AddDays(7));
    public int RoomId { get; private set; }

    public MvcBrowserApplication()
    {
        connection.Open();
        certificate = CreateServerCertificate();
        UseKestrel(options => options.Listen(IPAddress.Loopback, 0, endpoint => endpoint.UseHttps(certificate)));
    }

    private static X509Certificate2 CreateServerCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        if (!OperatingSystem.IsWindows())
            return generated;

        // Schannel needs a named private key for the server-side TLS handshake.
        using (generated)
            return X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pkcs12), null, X509KeyStorageFlags.UserKeySet);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connection.ConnectionString));
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureHostConfiguration(configuration => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connection.ConnectionString,
                ["PublicOrigin"] = "https://localhost",
                ["InitialSetup:Key"] = null,
                ["Logging:LogLevel:Default"] = "Warning",
                ["Logging:LogLevel:Microsoft.AspNetCore"] = "Warning"
            }));
        return base.CreateHost(builder);
    }

    public async Task InitializeAsync()
    {
        StartServer(); // Normal Development startup applies migrations and seeds rooms.
        BaseUrl = Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!.Addresses.Single().TrimEnd('/');
        // The random port is known only after binding. Links must use this exact origin.
        Services.GetRequiredService<IConfiguration>()["PublicOrigin"] = BaseUrl;

        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        EnsureSucceeded(await roles.CreateAsync(new IdentityRole("Admin")));
        foreach (var email in new[] { StudentEmail, AdminEmail })
        {
            var user = new IdentityUser { UserName = email, Email = email };
            EnsureSucceeded(await users.CreateAsync(user, Password));
            if (email == AdminEmail)
                EnsureSucceeded(await users.AddToRoleAsync(user, "Admin"));
        }

        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var room = new Room { Name = RoomName, Floor = 1, Capacity = 4, IsAvailable = true };
        db.Rooms.AddRange(room,
            new Room { Name = OtherRoomName, Floor = 2, Capacity = 6, IsAvailable = true });
        await db.SaveChangesAsync();
        RoomId = room.RoomId;
    }

    public async Task SeedBookingAsync(string owner = StudentEmail, DateOnly? date = null)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await db.Users.SingleAsync(user => user.Email == owner);
        var (start, end) = BookingRules.GetSlot(date ?? BookingDate, 1);
        db.Bookings.Add(new Booking
        {
            UserId = user.Id, RoomId = RoomId, StartTime = start, EndTime = end,
            StudySession = new StudySession
            {
                CreatedByUserId = user.Id, RoomId = RoomId, StartTime = start, EndTime = end,
                Subject = "Original subject", Title = "Original topic", AllowParticipants = 1
            }
        });
        await db.SaveChangesAsync();
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(error => error.Description)));
    }

    public override async ValueTask DisposeAsync()
    {
        try { await base.DisposeAsync(); }
        finally
        {
            await connection.DisposeAsync();
            certificate.Dispose();
        }
    }
}
