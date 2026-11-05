namespace ITPE3200.Infrastructure.Data;

public interface IInitialSetupRepository
{
    Task<bool> IsAvailable(CancellationToken cancellationToken = default);

    // Runs setupAction and records completion in one transaction.
    Task<bool> RunSetup(Func<Task<bool>> setupAction, CancellationToken cancellationToken = default);
}