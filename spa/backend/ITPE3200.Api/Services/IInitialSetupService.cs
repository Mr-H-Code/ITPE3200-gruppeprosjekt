using ITPE3200.Api.DTOs;

namespace ITPE3200.Api.Services;

public interface IInitialSetupService
{
    Task<bool> IsAvailable(CancellationToken cancellationToken);
    Task CreateAdmin(InitialAdminDto input, CancellationToken cancellationToken);
}
