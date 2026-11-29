using System.Security.Claims;
using ITPE3200.Api.DTOs;
using ITPE3200.Core.Workflows;
using ITPE3200.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/sessions")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class SessionsController(
    SessionService sessions,
    ILogger<SessionsController> logger) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Searches upcoming sessions by subject, room, floor, dates and free seats")]
    public async Task<ActionResult<IReadOnlyList<SessionSummary>>> Search(
        [FromQuery] SessionSearchDto filters, CancellationToken cancellationToken) =>
        Ok(await sessions.Search(User.FindFirstValue("sub")!,
            new SessionSearch(filters.Subject, filters.RoomId, filters.Floor, filters.From, filters.To, filters.MinFreeSeats),
            filters.Page, filters.PageSize, cancellationToken));

    [HttpGet("mine")]
    [EndpointSummary("Lists all upcoming and completed sessions owned by or joined by the current user")]
    public async Task<ActionResult<IReadOnlyList<SessionSummary>>> Mine(
        int page = 1, int pageSize = 50, CancellationToken cancellationToken = default) =>
        Ok(await sessions.Mine(User.FindFirstValue("sub")!, page, pageSize, cancellationToken));

    [HttpGet("{id:int}")]
    [EndpointSummary("Gets an open session or one the current user belongs to")]
    public async Task<ActionResult<SessionSummary>> Get(int id, CancellationToken cancellationToken) =>
        Ok(await sessions.Get(User.FindFirstValue("sub")!, id, cancellationToken));

    [HttpPost("{id:int}/participants")]
    [EndpointSummary("Joins a session if it is open and has room for another participant")]
    public async Task<ActionResult<SessionSummary>> Join(int id, CancellationToken cancellationToken)
    {
        var session = await sessions.Join(User.FindFirstValue("sub")!, id, cancellationToken);
        logger.LogInformation("User joined session {SessionId}.", id);
        return Ok(session);
    }

    [HttpDelete("{id:int}/participants/me")]
    [EndpointSummary("Leaves a session; owners must cancel the booking instead")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Leave(int id, CancellationToken cancellationToken)
    {
        await sessions.Leave(User.FindFirstValue("sub")!, id, cancellationToken);
        logger.LogInformation("User left session {SessionId}.", id);
        return NoContent();
    }

    [HttpGet("{id:int}/messages")]
    [EndpointSummary("Lists messages for session members, using an ascending ID cursor")]
    public async Task<ActionResult<IReadOnlyList<SessionMessageSummary>>> Messages(
        int id, int afterId = 0, int take = 100, CancellationToken cancellationToken = default) =>
        Ok(await sessions.ListMessages(User.FindFirstValue("sub")!, id, afterId, take, cancellationToken));

    [HttpGet("{id:int}/messages/{messageId:int}")]
    [EndpointSummary("Gets a message for a session member")]
    public async Task<ActionResult<SessionMessageSummary>> GetMessage(
        int id, int messageId, CancellationToken cancellationToken) =>
        Ok(await sessions.GetMessage(User.FindFirstValue("sub")!, id, messageId, cancellationToken));

    [HttpPost("{id:int}/messages")]
    [EndpointSummary("Posts a message as the current session member")]
    [ProducesResponseType<SessionMessageSummary>(StatusCodes.Status201Created)]
    public async Task<ActionResult<SessionMessageSummary>> Send(
        int id, MessageInputDto input, CancellationToken cancellationToken)
    {
        var message = await sessions.CreateMessage(User.FindFirstValue("sub")!, id, input.Content, cancellationToken);
        logger.LogInformation("Message {MessageId} created in session {SessionId}.", message.Id, id);
        return CreatedAtAction(nameof(GetMessage), new { id, messageId = message.Id }, message);
    }

    [HttpPut("{id:int}/messages/{messageId:int}")]
    [EndpointSummary("Edits a message owned by the current session member")]
    public async Task<ActionResult<SessionMessageSummary>> UpdateMessage(
        int id, int messageId, MessageInputDto input, CancellationToken cancellationToken)
    {
        var message = await sessions.UpdateMessage(
            User.FindFirstValue("sub")!, id, messageId, input.Content, cancellationToken);
        logger.LogInformation("Message {MessageId} updated in session {SessionId}.", messageId, id);
        return Ok(message);
    }

    [HttpDelete("{id:int}/messages/{messageId:int}")]
    [EndpointSummary("Deletes a message owned by the current session member")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteMessage(int id, int messageId, CancellationToken cancellationToken)
    {
        await sessions.DeleteMessage(User.FindFirstValue("sub")!, id, messageId, cancellationToken);
        logger.LogInformation("Message {MessageId} deleted in session {SessionId}.", messageId, id);
        return NoContent();
    }
}
