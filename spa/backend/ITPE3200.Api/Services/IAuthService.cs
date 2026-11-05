using ITPE3200.Api.DTOs;

namespace ITPE3200.Api.Services;

public interface IAuthService
{
    Task<LoginResponseDto?> Login(LoginDto input, CancellationToken cancellationToken);
}
