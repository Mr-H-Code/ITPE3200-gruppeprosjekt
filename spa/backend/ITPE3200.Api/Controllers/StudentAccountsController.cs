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

    [HttpPost("{userId}/reset-link")]
    [EnableRateLimiting("authentication")]
    [EndpointSummary("Issues a private password reset link for an activated student")]
    [ProducesResponseType<StudentActivationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentActivationDto>> IssueReset(
        string userId, CancellationToken cancellationToken) =>
        Ok(await _accounts.IssueReset(userId, cancellationToken));

    [HttpPost("{userId}/suspend")]
    [EndpointSummary("Suspends a student and ends their active sessions")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Suspend(string userId, CancellationToken cancellationToken)
    {
        await _accounts.SetSuspended(userId, suspended: true, cancellationToken);
        return NoContent();
    }

    [HttpPost("{userId}/reactivate")]
    [EndpointSummary("Reactivates a suspended student")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reactivate(string userId, CancellationToken cancellationToken)
    {
        await _accounts.SetSuspended(userId, suspended: false, cancellationToken);
        return NoContent();
    }
}
