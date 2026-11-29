using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITPE3200.Infrastructure.Data;

public class InitialSetupRepository(
    ApplicationDbContext db,
    ILogger<InitialSetupRepository> logger)
{
    public async Task<bool> IsAvailable()
    {
        try
        {
            return !await db.InitialSetupCompletions.AnyAsync() && !await db.Users.AnyAsync();
        }
        catch (Exception e)
        {
            logger.LogError("[InitialSetupRepository] IsAvailable() failed, error message: {e}", e.Message);
            return false;
        }
    }

    public async Task<bool> RunSetup(Func<Task<bool>> setupAction)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            if (!await setupAction())
                return false;

            db.InitialSetupCompletions.Add(new InitialSetupCompletion());
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return true;
        }
        catch (Exception e)
        {
            logger.LogError("[InitialSetupRepository] RunSetup() failed, error message: {e}", e.Message);
            db.ChangeTracker.Clear();
            return false;
        }
    }
}