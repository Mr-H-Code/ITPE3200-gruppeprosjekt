using System.Security.Claims;
using ITPE3200.Api.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly ILogger<AuthController> _logger;

    public AuthController(ILogger<AuthController> logger)
    {
        _logger = logger;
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
