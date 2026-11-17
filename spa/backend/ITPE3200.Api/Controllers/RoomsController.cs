using ITPE3200.Api.DTOs;
using ITPE3200.Core.Rooms;
using ITPE3200.Core.Workflows;
using ITPE3200.Infrastructure.Data;
using ITPE3200.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace ITPE3200.Api.Controllers;

[ApiController]
[Route("api/rooms")]
[Authorize]
public class RoomsController : ControllerBase
{
    private readonly IRoomRepository _roomRepository;
    private readonly ILogger<RoomsController> _logger;
    private readonly IRoomSearchService _roomSearchService;
    private readonly BookingClock _clock;

    public RoomsController(
        IRoomRepository roomRepository,
        ILogger<RoomsController> logger,
        IRoomSearchService roomSearchService, BookingClock clock)
    {
        _roomRepository = roomRepository;
        _logger = logger;
        _roomSearchService = roomSearchService;
        _clock = clock;
    }

    [HttpGet]
    [EndpointSummary("Lists study rooms")]
    [ProducesResponseType<IEnumerable<RoomDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<IEnumerable<RoomDto>>> GetAll(CancellationToken cancellationToken)
    {
        var rooms = await _roomRepository.GetAll(cancellationToken);
        if (rooms == null)
        {
            _logger.LogError("[RoomsController] Could not load rooms.");
            return Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Could not load rooms.");
        }

        var roomDtos = rooms.Select(ToDto);

        return Ok(roomDtos);
    }

    [HttpGet("search")]
    [EndpointSummary("Searches enabled rooms by name, floor, capacity and available time slot")]
    [ProducesResponseType<IEnumerable<RoomDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<IEnumerable<RoomDto>>> Search(
        [FromQuery] RoomSearchDto filters, CancellationToken cancellationToken)
    {
        var search = new RoomSearch(
            filters.Date, filters.TimeSlot, filters.MinCapacity, filters.Floor, filters.Name);
        var rooms = await _roomSearchService.Search(
            search, filters.Page, filters.PageSize, cancellationToken);

        return Ok(rooms.Select(room => new RoomDto
        {
            RoomId = room.Id,
            Name = room.Name,
            Floor = room.Floor,
            Capacity = room.Capacity,
            IsAvailable = true
        }));
    }

    [HttpGet("{id:int}")]
    [EndpointSummary("Gets a study room by ID")]
    [ProducesResponseType<RoomDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<RoomDto>> GetRoom(int id, CancellationToken cancellationToken)
    {
        var room = await _roomRepository.GetRoomById(id, cancellationToken);
        if (room == null)
        {
            _logger.LogInformation("[RoomsController] Room {RoomId} was not found.", id);
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Room not found.");
        }

        return Ok(ToDto(room));
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    [EndpointSummary("Creates a study room")]
    [ProducesResponseType<RoomDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoomDto>> Create(RoomInputDto input, CancellationToken cancellationToken)
    {
        var room = await _roomRepository.SaveManaged(ToRoom(input), null, _clock.Now, cancellationToken);
        _logger.LogInformation("Room {RoomId} created.", room.RoomId);
        return CreatedAtAction(nameof(GetRoom), new { id = room.RoomId }, ToDto(room));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin")]
    [EndpointSummary("Updates a room without reducing capacity below upcoming membership")]
    public async Task<ActionResult<RoomDto>> Update(
        int id, RoomInputDto input, CancellationToken cancellationToken)
    {
        var room = await _roomRepository.SaveManaged(ToRoom(input), id, _clock.Now, cancellationToken);
        _logger.LogInformation("Room {RoomId} updated.", id);
        return Ok(ToDto(room));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    [EndpointSummary("Deletes a room with no bookings or study sessions")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        await _roomRepository.DeleteManaged(id, cancellationToken);
        _logger.LogInformation("Room {RoomId} deleted.", id);
        return NoContent();
    }

    private static Room ToRoom(RoomInputDto input) => new Room
    {
        Name = input.Name, Floor = input.Floor, Capacity = input.Capacity, IsAvailable = input.IsAvailable
    };

    private static RoomDto ToDto(Room room) => new RoomDto
    {
        RoomId = room.RoomId,
        Name = room.Name,
        Floor = room.Floor,
        Capacity = room.Capacity,
        IsAvailable = room.IsAvailable
    };
}
