using ITPE3200.Api.DTOs;

namespace ITPE3200.Api.Services;

public interface IStudentAccountService
{
    Task<IReadOnlyList<StudentAccountDto>> GetAll(CancellationToken cancellationToken);
    Task<StudentActivationDto> Create(CreateStudentDto input, CancellationToken cancellationToken);
    Task Activate(ActivateStudentDto input, CancellationToken cancellationToken);
    Task<StudentActivationDto> IssueReset(string userId, CancellationToken cancellationToken);
    Task ResetPassword(ActivateStudentDto input, CancellationToken cancellationToken);
    Task SetSuspended(string userId, bool suspended, CancellationToken cancellationToken);
}
