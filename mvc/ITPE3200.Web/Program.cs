using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ITPE3200.Web.Features.Authentication.Setup;
using Serilog;
using ITPE3200.Web.Features.Authentication;

var builder = WebApplication.CreateBuilder(args);

if (!Uri.TryCreate(builder.Configuration["PublicOrigin"], UriKind.Absolute, out var publicOrigin) ||
    publicOrigin.Scheme != Uri.UriSchemeHttps ||
    publicOrigin.UserInfo.Length != 0 || publicOrigin.AbsolutePath != "/" ||
    publicOrigin.Query.Length != 0 || publicOrigin.Fragment.Length != 0)
{
    throw new InvalidOperationException("PublicOrigin must be an HTTPS origin, such as https://localhost:7207.");
}

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is missing.");

if (builder.Environment.IsDevelopment())
{
    var sqliteConnection = new SqliteConnectionStringBuilder(connectionString);
    if (sqliteConnection.DataSource != ":memory:" &&
        !Path.IsPathRooted(sqliteConnection.DataSource))
    {
        sqliteConnection.DataSource = Path.Combine(
            builder.Environment.ContentRootPath,
            sqliteConnection.DataSource);
    }

    connectionString = sqliteConnection.ToString();
}

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));

builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = false;
        options.Password.RequiredLength = 15;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.Configure<DataProtectionTokenProviderOptions>(options =>
    options.TokenLifespan = TimeSpan.FromHours(1));

builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    options.ValidationInterval = TimeSpan.Zero);

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/account/login";
    options.AccessDeniedPath = "/account/denied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromHours(1);
    options.SlidingExpiration = false;
});

// Bind the short-lived password-verified ticket to the account's current stamp.
builder.Services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, options =>
{
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.HttpOnly = true;
    options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
    options.SlidingExpiration = false;
    options.Events.OnSigningIn = async context =>
    {
        var signIn = context.HttpContext.RequestServices.GetRequiredService<SignInManager<IdentityUser>>();
        var user = await signIn.GetTwoFactorAuthenticationUserAsync();
        if (user is not null)
            ((ClaimsIdentity)context.Principal!.Identity!).AddClaim(new Claim(
                signIn.Options.ClaimsIdentity.SecurityStampClaimType, user.SecurityStamp!));
    };
    options.Events.OnValidatePrincipal = async context =>
    {
        var signIn = context.HttpContext.RequestServices.GetRequiredService<SignInManager<IdentityUser>>();
        var user = await signIn.ValidateTwoFactorSecurityStampAsync(context.Principal);
        if (user is null || await signIn.UserManager.IsLockedOutAsync(user) ||
            !await signIn.UserManager.GetTwoFactorEnabledAsync(user))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        }
    };
});

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy
        .RequireAuthenticatedUser()
        .RequireRole("Admin"));

    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("authentication", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.OnRejected = async (context, cancellationToken) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            context.HttpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

        context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        await context.HttpContext.Response.WriteAsync(
            "Too many authentication requests. Try again shortly.", cancellationToken);
    };
});

builder.Services.AddControllersWithViews(options =>
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

builder.Services.AddAntiforgery(options =>
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always);

builder.Services.AddScoped<InitialSetupAccess>();
builder.Services.AddScoped<RoomRepository>();
builder.Services.AddScoped<BookingRepository>();
builder.Services.AddScoped<StudySessionRepository>();
builder.Services.AddScoped<SessionParticipantRepository>();
builder.Services.AddScoped<SessionMessageRepository>();
builder.Services.AddScoped<InitialSetupRepository>();

// Warnings and errors (including repository errors) are written to a log file.
var loggerConfiguration = new LoggerConfiguration()
    .MinimumLevel.Warning()
    .WriteTo.File($"Logs/app_{DateTime.Now:yyyyMMdd_HHmmss}.log");
builder.Logging.AddSerilog(loggerConfiguration.CreateLogger());

var app = builder.Build();

// An operator with access to this installation can recover an admin password.
// Run before migrations/seeding and return without starting an HTTP server.
if (args.Contains("--issue-admin-reset", StringComparer.Ordinal))
{
    if (args.Length != 2 || args[0] != "--issue-admin-reset" || string.IsNullOrWhiteSpace(args[1]))
    {
        Console.Error.WriteLine("Usage: --issue-admin-reset admin@example.test");
        Environment.ExitCode = 1;
        return;
    }
    using var scope = app.Services.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
    var link = await AdminRecovery.IssueAsync(users, args[1], publicOrigin.AbsoluteUri);
    if (link is null)
    {
        Console.Error.WriteLine("Unable to issue an admin reset link for that account.");
        Environment.ExitCode = 1;
    }
    else
        Console.WriteLine(link);
    return;
}

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.MigrateAsync();
    await RoomSeeder.SeedAsync(db);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

// Apply before rate limiting, so that the rate limiting response is not cached.
app.Use((context, next) =>
{
    if (context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>() is not null)
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            return Task.CompletedTask;
        });
    }

    return next(context);
});

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets().Add(endpoint =>
    endpoint.Metadata.Add(new AllowAnonymousAttribute()));

app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

public partial class Program { }
