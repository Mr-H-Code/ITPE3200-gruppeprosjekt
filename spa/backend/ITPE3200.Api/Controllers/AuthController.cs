using System.Security.Claims;
using ITPE3200.Api.DTOs;
using ITPE3200.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ITPE3200.Api.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AuthController : ControllerBase
{
    private readonly ILogger<AuthController> _logger;
    private readonly IAuthService _authService;

    public AuthController(ILogger<AuthController> logger, IAuthService authService)
    {
        _logger = logger;
        _authService = authService;
    }

    [AllowAnonymous]
    [EnableRateLimiting("authentication")]
    [HttpPost("login")]
    [EndpointSummary("Signs in with email and password and returns a one-hour JWT")]
    [ProducesResponseType<LoginResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<LoginResponseDto>> Login(
        LoginDto input, CancellationToken cancellationToken)
    {
        var response = await _authService.Login(input, cancellationToken);
        if (response == null)
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Unable to sign in.");

        return Ok(response);
    }

    [AllowAnonymous]
    [EnableRateLimiting("authentication")]
    [HttpPost("activate")]
    [EndpointSummary("Sets a student's first password using a single-use activation token")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Activate(
        ActivateStudentDto input, [FromServices] IStudentAccountService accounts,
        CancellationToken cancellationToken)
    {
        await accounts.Activate(input, cancellationToken);
        return NoContent();
    }

    [AllowAnonymous]
    [EnableRateLimiting("authentication")]
    [HttpPost("reset-password")]
    [EndpointSummary("Sets a new password using a single-use reset token from an administrator")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword(
        ActivateStudentDto input, [FromServices] IStudentAccountService accounts,
        CancellationToken cancellationToken)
    {
        await accounts.ResetPassword(input, cancellationToken);
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    [EndpointSummary("Returns identity claims from the current JWT")]
    [ProducesResponseType<CurrentUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<CurrentUserDto> Me(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue("sub");
        var email = User.FindFirstValue("email");
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(email))
        {
            _logger.LogWarning("[AuthController] JWT is missing required identity claims.");
            return Unauthorized();
        }

        return Ok(new CurrentUserDto(
            userId, email, User.FindAll("role").Select(claim => claim.Value).ToArray()));
    }
}
