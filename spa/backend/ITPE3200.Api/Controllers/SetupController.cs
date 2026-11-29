using ITPE3200.Api.DTOs;
using ITPE3200.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ITPE3200.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/setup")]
[EnableRateLimiting("authentication")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class SetupController(InitialSetupService setupService) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Checks whether first-administrator setup is available")]
    [ProducesResponseType<SetupStatusDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SetupStatusDto>> Status(CancellationToken cancellationToken) =>
        Ok(new SetupStatusDto(await setupService.IsAvailable(cancellationToken), setupService.RequiresKey));

    [HttpPost]
    [EndpointSummary("Creates the first administrator and permanently closes setup")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CreateAdmin(InitialAdminDto input, CancellationToken cancellationToken)
    {
        await setupService.CreateAdmin(input, cancellationToken);
        return NoContent();
    }
}
