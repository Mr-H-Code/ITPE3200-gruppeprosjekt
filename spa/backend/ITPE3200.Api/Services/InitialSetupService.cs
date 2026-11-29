using System.Security.Cryptography;
using System.Text;
using ITPE3200.Api.DTOs;
using ITPE3200.Core.Workflows;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;

namespace ITPE3200.Api.Services;

public sealed class InitialSetupService(
    InitialSetupRepository setupRepository,
    UserManager<IdentityUser> users,
    RoleManager<IdentityRole> roles,
    IWebHostEnvironment environment,
    IConfiguration configuration,
    ILogger<InitialSetupService> logger)
{
    private readonly string? operatorKey = configuration["InitialSetup:Key"];
    public bool RequiresKey => !environment.IsDevelopment();

    public async Task<bool> IsAvailable(CancellationToken cancellationToken) =>
        (!RequiresKey || !string.IsNullOrWhiteSpace(operatorKey)) &&
        await setupRepository.IsAvailable(cancellationToken);

    public async Task CreateAdmin(InitialAdminDto input, CancellationToken cancellationToken)
    {
        if (!await IsAvailable(cancellationToken))
            throw StudyRoomPolicy.Missing();

        if (RequiresKey && !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(Encoding.UTF8.GetBytes(input.SetupKey ?? string.Empty)),
                SHA256.HashData(Encoding.UTF8.GetBytes(operatorKey!))))
            throw StudyRoomPolicy.Invalid("invalid_setup", "Unable to complete setup.");

        var completed = await setupRepository.RunSetup(async () =>
        {
            // Recheck after acquiring SQLite's write lock, before creating any account.
            if (!await IsAvailable(cancellationToken))
                return false;

            var email = input.Email.Trim();
            var user = new IdentityUser { UserName = email, Email = email };
            RequireSuccess(await users.CreateAsync(user, input.Password));
            if (!await roles.RoleExistsAsync("Admin"))
                RequireSuccess(await roles.CreateAsync(new IdentityRole("Admin")));
            RequireSuccess(await users.AddToRoleAsync(user, "Admin"));
            return true;
        }, cancellationToken);

        if (!completed)
            throw StudyRoomPolicy.Missing();

        logger.LogInformation("Initial administrator setup completed.");
    }

    private static void RequireSuccess(IdentityResult result)
    {
        if (!result.Succeeded)
            throw StudyRoomPolicy.Invalid("setup_failed",
                string.Join(" ", result.Errors.Select(error => error.Description)));
    }
}
