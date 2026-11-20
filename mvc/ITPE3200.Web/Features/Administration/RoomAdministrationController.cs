using ITPE3200.Core.Rooms;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Web.Features.Administration;

[Authorize(Policy = "AdminOnly")]
[Route("admin/rooms")]
public sealed class RoomAdministrationController(IRoomRepository rooms) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var allRooms = await rooms.GetAll();
        return allRooms is null
            ? StatusCode(StatusCodes.Status503ServiceUnavailable,
                "Rooms could not be loaded. Please try again shortly.")
            : View(allRooms.ToList());
    }

    [HttpGet("create")]
    public IActionResult Create() => View(new RoomInput());

    [HttpPost("create")]
    public Task<IActionResult> Create(RoomInput input, CancellationToken cancellationToken) =>
        Save(input, null, cancellationToken);

    [HttpGet("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var room = await rooms.GetRoomById(id);
        if (room is null)
            return NotFound();

        return View("Edit", new RoomInput
        {
            RoomId = room.RoomId,
            Name = room.Name,
            Floor = room.Floor,
            Capacity = room.Capacity,
            IsAvailable = room.IsAvailable
        });
    }

    [HttpPost("{id:int}/edit")]
    public Task<IActionResult> Edit(
        int id, RoomInput input, CancellationToken cancellationToken) =>
        Save(input, id, cancellationToken);

    [HttpGet("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var room = await rooms.GetRoomById(id);
        return room is null ? NotFound() : View("Delete", room);
    }

    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken cancellationToken)
    {
        var result = await rooms.DeleteManaged(id, cancellationToken);
        if (result == RoomDeleteStatus.Deleted)
            return RedirectToAction(nameof(Index));
        if (result == RoomDeleteStatus.NotFound)
            return NotFound();
        if (result == RoomDeleteStatus.InUse)
        {
            ModelState.AddModelError(string.Empty,
                "Rooms with bookings or study sessions cannot be deleted.");
            return await Delete(id);
        }

        ModelState.AddModelError(string.Empty,
            "The room could not be deleted. Please try again shortly.");
        return await Delete(id);
    }

    private async Task<IActionResult> Save(
        RoomInput input, int? id, CancellationToken cancellationToken)
    {
        input.RoomId = id;
        if (!ModelState.IsValid)
            return View(id.HasValue ? "Edit" : "Create", input);

        var result = await rooms.SaveManaged(new Room
        {
            Name = input.Name,
            Floor = input.Floor,
            Capacity = input.Capacity,
            IsAvailable = input.IsAvailable
        }, id, DateTime.Now, cancellationToken);

        if (result.Status == RoomSaveStatus.Saved)
            return RedirectToAction(nameof(Index));
        if (result.Status == RoomSaveStatus.NotFound)
            return NotFound();

        var message = result.Status switch
        {
            RoomSaveStatus.NameTaken => "A room with this name already exists.",
            RoomSaveStatus.RoomTooSmall =>
                "The capacity cannot be lower than the owner and participants of an upcoming session.",
            _ => "The room could not be saved. Please try again shortly."
        };
        ModelState.AddModelError(string.Empty, message);
        return View(id.HasValue ? "Edit" : "Create", input);
    }
}
