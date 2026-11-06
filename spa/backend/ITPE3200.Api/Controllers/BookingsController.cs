using System.Security.Claims;
using ITPE3200.Api.DTOs;
using ITPE3200.Core.Workflows;
using ITPE3200.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/bookings")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class BookingsController : ControllerBase
{
    private readonly IBookingService _bookings;
    private readonly ILogger<BookingsController> _logger;

    public BookingsController(IBookingService bookings, ILogger<BookingsController> logger)
    {
        _bookings = bookings;
        _logger = logger;
    }

    [HttpGet]
    [EndpointSummary("Lists the current user's bookings")]
    public async Task<ActionResult<IReadOnlyList<BookingSummary>>> Mine(
        int page = 1, int pageSize = 50, CancellationToken cancellationToken = default) =>
        Ok(await _bookings.Mine(User.FindFirstValue("sub")!, page, pageSize, cancellationToken));

    [HttpGet("{id:int}")]
    [EndpointSummary("Gets an owned booking")]
    public async Task<ActionResult<BookingSummary>> Get(int id, CancellationToken cancellationToken) =>
        Ok(await _bookings.Get(User.FindFirstValue("sub")!, id, cancellationToken));

    [HttpPost]
    [EndpointSummary("Books an available room and creates its study session")]
    [ProducesResponseType<BookingSummary>(StatusCodes.Status201Created)]
    public async Task<ActionResult<BookingSummary>> Create(BookingInputDto input, CancellationToken cancellationToken)
    {
        var booking = await _bookings.Save(User.FindFirstValue("sub")!, null, Command(input), cancellationToken);
        _logger.LogInformation("Booking {BookingId} created.", booking.Id);
        return CreatedAtAction(nameof(Get), new { id = booking.Id }, booking);
    }

    [HttpPut("{id:int}")]
    [EndpointSummary("Updates an owned booking and associated study session")]
    public async Task<ActionResult<BookingSummary>> Update(
        int id, BookingInputDto input, CancellationToken cancellationToken)
    {
        var booking = await _bookings.Save(User.FindFirstValue("sub")!, id, Command(input), cancellationToken);
        _logger.LogInformation("Booking {BookingId} updated.", id);
        return Ok(booking);
    }

    [HttpDelete("{id:int}")]
    [EndpointSummary("Cancels an owned booking, removing its session, participants and messages")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        await _bookings.Delete(User.FindFirstValue("sub")!, id, cancellationToken);
        _logger.LogInformation("Booking {BookingId} deleted.", id);
        return NoContent();
    }

    private static BookingCommand Command(BookingInputDto input) => new(
        input.RoomId, input.Date, input.TimeSlot, input.Subject, input.Topic, input.AllowParticipants);
}
