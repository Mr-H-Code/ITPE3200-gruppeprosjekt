using ITPE3200.Api.DTOs;
using ITPE3200.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ITPE3200.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin/students")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class StudentAccountsController : ControllerBase
{
    private readonly IStudentAccountService _accounts;

    public StudentAccountsController(IStudentAccountService accounts)
    {
        _accounts = accounts;
    }

    [HttpGet]
    [EndpointSummary("Lists student accounts")]
    public async Task<ActionResult<IReadOnlyList<StudentAccountDto>>> GetAll(CancellationToken cancellationToken) =>
        Ok(await _accounts.GetAll(cancellationToken));

    [HttpPost]
    [EnableRateLimiting("authentication")]
    [EndpointSummary("Creates a pending student or replaces their private activation link")]
    public async Task<ActionResult<StudentActivationDto>> Create(
        CreateStudentDto input, CancellationToken cancellationToken) =>
        Ok(await _accounts.Create(input, cancellationToken));
}
