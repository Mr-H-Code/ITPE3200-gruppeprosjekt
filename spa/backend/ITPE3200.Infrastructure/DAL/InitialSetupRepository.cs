using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITPE3200.Infrastructure.Data;

public class InitialSetupRepository(
    ApplicationDbContext db,
    ILogger<InitialSetupRepository> logger)
{
    public async Task<bool> IsAvailable(CancellationToken cancellationToken = default)
    {
        try
        {
            return !await db.InitialSetupCompletions.AnyAsync(cancellationToken) &&
                !await db.Users.AnyAsync(cancellationToken);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("[InitialSetupRepository] IsAvailable() failed, error message: {e}", e.Message);
            throw;
        }
    }

    public async Task<bool> RunSetup(Func<Task<bool>> setupAction, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            if (!await setupAction())
                return false;

            db.InitialSetupCompletions.Add(new InitialSetupCompletion());
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("[InitialSetupRepository] RunSetup() failed, error message: {e}", e.Message);
            db.ChangeTracker.Clear();
            throw;
        }
    }
}