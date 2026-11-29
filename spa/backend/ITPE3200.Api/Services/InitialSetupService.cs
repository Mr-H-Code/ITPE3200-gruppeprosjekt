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
    IConfiguration configuration,
    ILogger<InitialSetupService> logger)
{
    public async Task<bool> IsAvailable(CancellationToken cancellationToken) =>
        !string.IsNullOrWhiteSpace(configuration["InitialSetup:Key"]) &&
        await setupRepository.IsAvailable(cancellationToken);

    public async Task CreateAdmin(InitialAdminDto input, CancellationToken cancellationToken)
    {
        if (!await IsAvailable(cancellationToken))
            throw StudyRoomPolicy.Missing();

        var expectedKey = configuration["InitialSetup:Key"]!;
        if (!CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(Encoding.UTF8.GetBytes(input.SetupKey)),
                SHA256.HashData(Encoding.UTF8.GetBytes(expectedKey))))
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
