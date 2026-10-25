using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITPE3200.Infrastructure.Data;

public class InitialSetupRepository : IInitialSetupRepository
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<InitialSetupRepository> _logger;

    public InitialSetupRepository(ApplicationDbContext db, ILogger<InitialSetupRepository> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<bool> IsAvailable()
    {
        try
        {
            return !await _db.InitialSetupCompletions.AnyAsync() && !await _db.Users.AnyAsync();
        }
        catch (Exception e)
        {
            _logger.LogError("[InitialSetupRepository] IsAvailable() failed, error message: {e}", e.Message);
            return false;
        }
    }

    public async Task<bool> RunSetup(Func<Task<bool>> setupAction)
    {
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            if (!await setupAction())
                return false;

            _db.InitialSetupCompletions.Add(new InitialSetupCompletion());
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[InitialSetupRepository] RunSetup() failed, error message: {e}", e.Message);
            _db.ChangeTracker.Clear();
            return false;
        }
    }
}