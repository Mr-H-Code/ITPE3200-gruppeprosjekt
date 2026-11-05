using ITPE3200.Api.DTOs;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Api.Controllers;

[ApiController]
[Route("api/rooms")]
public class RoomsController : ControllerBase
{
    private readonly IRoomRepository _roomRepository;
    private readonly ILogger<RoomsController> _logger;

    public RoomsController(IRoomRepository roomRepository, ILogger<RoomsController> logger)
    {
        _roomRepository = roomRepository;
        _logger = logger;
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

        var roomDtos = rooms.Select(room => new RoomDto
        {
            RoomId = room.RoomId,
            Name = room.Name,
            Floor = room.Floor,
            Capacity = room.Capacity,
            IsAvailable = room.IsAvailable
        });

        return Ok(roomDtos);
    }
}
