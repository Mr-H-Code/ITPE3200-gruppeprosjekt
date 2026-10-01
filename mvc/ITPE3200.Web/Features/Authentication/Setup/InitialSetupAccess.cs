using System.Security.Cryptography;
using System.Text;
using ITPE3200.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Web.Features.Authentication.Setup;

public sealed class InitialSetupAccess(
    ApplicationDbContext db,
    IWebHostEnvironment environment,
    IConfiguration configuration)
{
    public bool RequiresKey => !environment.IsDevelopment();

    public async Task<bool> IsAvailableAsync() =>
        (!RequiresKey || !string.IsNullOrWhiteSpace(configuration["InitialSetup:Key"])) &&
        !await db.InitialSetupCompletions.AnyAsync() &&
        !await db.Users.AnyAsync();

    public bool AcceptsKey(string? key) =>
        !RequiresKey ||
        (!string.IsNullOrWhiteSpace(configuration["InitialSetup:Key"]) &&
         CryptographicOperations.FixedTimeEquals(
             Encoding.UTF8.GetBytes(key ?? ""),
             Encoding.UTF8.GetBytes(configuration["InitialSetup:Key"]!)));
}