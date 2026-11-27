using ITPE3200.Core.Bookings;
using ITPE3200.Core.Sessions;
using ITPE3200.Infrastructure.Data;
using ITPE3200.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Web.Controllers;

[Authorize]
public sealed class StudyRoomsController(
    IRoomRepository rooms,
    IBookingRepository bookings,
    IStudySessionRepository sessions,
    ISessionParticipantRepository participants,
    ISessionMessageRepository messages,
    UserManager<IdentityUser> users) : Controller
{
    [HttpGet]
    public IActionResult Index() => RedirectToAction("Index", "Dashboard");

    [HttpGet]
    public async Task<IActionResult> Booking(int? roomId, CancellationToken cancellationToken)
    {
        return await BookingViewAsync(new BookingInput
        {
            RoomId = roomId ?? 0,
            Date = DateOnly.FromDateTime(DateTime.Today.AddDays(1))
        }, cancellationToken);
    }

    [HttpPost]
    public Task<IActionResult> Booking(BookingInput input, CancellationToken cancellationToken) =>
        SaveBookingAsync(input, null, cancellationToken);

    private async Task<IActionResult> SaveBookingAsync(BookingInput input, int? id, CancellationToken cancellationToken)
    {
        input.BookingId = id;
        var userId = users.GetUserId(User);
        if (!ModelState.IsValid)
        {
            if (id.HasValue && (userId is null ||
                await bookings.GetOwnedById(userId, id.Value) is null))
                return NotFound();
            return await BookingViewAsync(input, cancellationToken);
        }

        if (userId is null)
            return Challenge();

        // This single-time-zone MVP stores the app server's local wall-clock times.
        var (start, end) = BookingRules.GetSlot(input.Date!.Value, input.TimeSlot);
        var booking = new Booking
        {
            UserId = userId,
            RoomId = input.RoomId,
            StartTime = start,
            EndTime = end,
            StudySession = new StudySession
            {
                CreatedByUserId = userId,
                RoomId = input.RoomId,
                StartTime = start,
                EndTime = end,
                Title = input.Topic.Trim(),
                Subject = input.Subject.Trim(),
                AllowParticipants = input.AllowParticipants ? 1 : 0
            }
        };

        var result = await bookings.SaveOwned(booking, userId, id);
        return result.Status switch
        {
            BookingSaveStatus.Saved =>
                RedirectToAction(nameof(Details), new { id = result.Booking!.BookingId }),
            BookingSaveStatus.NotFound => NotFound(),
            BookingSaveStatus.InThePast =>
                await BookingFailureAsync(input, "The booking must start in the future.", cancellationToken),
            BookingSaveStatus.RoomUnavailable =>
                await BookingFailureAsync(input, "Choose an enabled room that exists.", cancellationToken),
            BookingSaveStatus.RoomTooSmall =>
                await BookingFailureAsync(input,
                    "Choose a room with enough seats for all group members, including you.", cancellationToken),
            BookingSaveStatus.Conflict =>
                await BookingFailureAsync(input,
                    "This room is already booked for that time. Choose another room or time.", cancellationToken),
            _ => await BookingFailureAsync(input,
                "The database is busy. Please try again shortly.", cancellationToken)
        };
    }

    [HttpGet]
    public async Task<IActionResult> MyBookings(CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();
        var mine = await bookings.GetByUser(userId);
        return mine is null
            ? StatusCode(503, "Your bookings could not be loaded. Please try again shortly.")
            : View(mine.ToList());
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();
        var booking = await bookings.GetOwnedById(userId, id);
        return booking is null ? NotFound() : View(booking);
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();
        var booking = await bookings.GetOwnedById(userId, id);
        return booking is null ? NotFound() : View(booking);
    }

    [HttpPost, ActionName(nameof(Delete))]
    public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        // The repository repeats the ownership check, even if the confirmation page was bypassed.
        var result = await bookings.DeleteOwned(userId, id);
        switch (result)
        {
            case BookingDeleteStatus.Deleted:
                return RedirectToAction(nameof(MyBookings));
            case BookingDeleteStatus.NotFound:
                return NotFound();
            default:
                ModelState.AddModelError(string.Empty, "The database is busy. Please try again shortly.");
                return await Delete(id, cancellationToken);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Sessions(CancellationToken cancellationToken)
    {
        var groups = await sessions.GetOpenUpcoming();
        if (groups is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "Open study groups could not be loaded. Please try again shortly.");

        ViewBag.UserId = users.GetUserId(User);
        return View(groups.ToList());
    }

    [HttpGet]
    public async Task<IActionResult> MyGroups(CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        var groups = await sessions.GetByUser(userId);
        if (groups is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "Your study groups could not be loaded. Please try again shortly.");

        ViewBag.UserId = userId;
        ViewData["MyGroups"] = true;
        return View("Sessions", groups.ToList());
    }

    [HttpPost]
    public async Task<IActionResult> Join(int id, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        var result = await participants.Join(id, userId);
        if (result is SessionJoinStatus.Closed or SessionJoinStatus.Full)
        {
            TempData["JoinError"] = result == SessionJoinStatus.Full
                ? "This study session is full. Choose another group."
                : "This study session is no longer open for participants. Choose another group.";
            return RedirectToAction(nameof(Sessions));
        }

        return result switch
        {
            SessionJoinStatus.NotFound => NotFound(),
            SessionJoinStatus.Failed => StatusCode(StatusCodes.Status503ServiceUnavailable,
                "The database is busy. Please try again shortly."),
            _ => RedirectToAction(nameof(Chat), new { id })
        };
    }

    [HttpPost]
    public async Task<IActionResult> Leave(int id, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        var result = await participants.Leave(id, userId);
        return result switch
        {
            SessionLeaveStatus.Left => RedirectToAction(nameof(Sessions)),
            SessionLeaveStatus.NotFound => NotFound(),
            _ => StatusCode(StatusCodes.Status503ServiceUnavailable,
                "The database is busy. Please try again shortly.")
        };
    }

    [HttpGet]
    public async Task<IActionResult> Chat(int id, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        var session = await sessions.GetForChat(id, userId);
        if (session is null)
            return NotFound();

        return await ChatViewAsync(session, userId, cancellationToken);
    }

    [HttpPost]
    public async Task<IActionResult> Chat(int id, SessionMessageInput input, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        var session = await sessions.GetForChat(id, userId);
        if (session is null)
            return NotFound();
        if (!ModelState.IsValid)
        {
            return await ChatViewAsync(session, userId, cancellationToken);
        }

        var created = await messages.CreateForMember(new SessionMessage
        {
            StudySessionId = id,
            UserId = userId,
            Content = input.Content.Trim()
        });
        if (created == SessionMessageMutationStatus.NotFound)
            return NotFound();
        if (created == SessionMessageMutationStatus.Failed)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "The message could not be sent. Please try again shortly.");
        return RedirectToAction(nameof(Chat), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> EditMessage(int id)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        var message = await messages.GetOwnedById(userId, id);
        return message is null
            ? NotFound()
            : View(new SessionMessageEditViewModel
            {
                SessionMessageId = message.SessionMessageId,
                StudySessionId = message.StudySessionId,
                Content = message.Content
            });
    }

    [HttpPost]
    public async Task<IActionResult> EditMessage(
        int id, SessionMessageEditViewModel input)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        var message = await messages.GetOwnedById(userId, id);
        if (message is null)
            return NotFound();

        var form = new SessionMessageEditViewModel
        {
            SessionMessageId = id,
            StudySessionId = message.StudySessionId,
            Content = input.Content
        };
        if (!ModelState.IsValid)
            return View(form);

        var result = await messages.UpdateOwned(userId, id, input.Content.Trim());
        return result switch
        {
            SessionMessageMutationStatus.Changed =>
                RedirectToAction(nameof(Chat), new { id = message.StudySessionId }),
            SessionMessageMutationStatus.NotFound => NotFound(),
            _ => MessageFailure(form, "The message could not be updated. Please try again shortly.")
        };
    }

    [HttpGet]
    public async Task<IActionResult> DeleteMessage(int id)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        var message = await messages.GetOwnedById(userId, id);
        return message is null ? NotFound() : View(message);
    }

    [HttpPost, ActionName(nameof(DeleteMessage))]
    public async Task<IActionResult> DeleteMessageConfirmed(int id)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        var message = await messages.GetOwnedById(userId, id);
        if (message is null)
            return NotFound();

        var result = await messages.DeleteOwned(userId, id);
        if (result == SessionMessageMutationStatus.Changed)
            return RedirectToAction(nameof(Chat), new { id = message.StudySessionId });
        if (result == SessionMessageMutationStatus.NotFound)
            return NotFound();

        ModelState.AddModelError(string.Empty,
            "The message could not be deleted. Please try again shortly.");
        return View(message);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();
        var booking = await bookings.GetOwnedById(userId, id);
        if (booking is null)
            return NotFound();
        return await BookingViewAsync(new BookingInput
        {
            BookingId = id,
            RoomId = booking.RoomId,
            Subject = booking.StudySession.Subject,
            Topic = booking.StudySession.Title,
            AllowParticipants = booking.StudySession.AllowParticipants > 0,
            Date = DateOnly.FromDateTime(booking.StartTime),
            TimeSlot = (booking.StartTime.Hour - 6) / 2
        }, cancellationToken);
    }

    [HttpPost]
    public Task<IActionResult> Edit(int id, BookingInput input, CancellationToken cancellationToken) =>
        SaveBookingAsync(input, id, cancellationToken);

    private async Task<IActionResult> BookingViewAsync(BookingInput input, CancellationToken cancellationToken)
    {
        var available = await rooms.GetAvailable();
        if (available is null)
            return StatusCode(503, "Available rooms could not be loaded. Please try again shortly.");
        input.Rooms = available.ToList();
        return View("Booking", input);
    }

    private async Task<IActionResult> ChatViewAsync(
        StudySession session, string userId,
        CancellationToken cancellationToken)
    {
        var chatMessages = (await messages.GetBySession(session.StudySessionId, userId))?.ToList();
        if (chatMessages is null)
            return StatusCode(503, "Chat messages could not be loaded. Please try again shortly.");

        var userIds = chatMessages.Select(message => message.UserId).Distinct().ToList();
        var senderNames = await users.Users
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(
                user => user.Id,
                user => user.Email ?? "Unknown user",
                cancellationToken);

        return View(new SessionChatViewModel
        {
            Session = session,
            UserId = users.GetUserId(User) ?? string.Empty,
            Messages = chatMessages,
            SenderNames = senderNames
        });
    }

    private Task<IActionResult> BookingFailureAsync(BookingInput input, string message, CancellationToken cancellationToken)
    {
        ModelState.AddModelError(string.Empty, message);
        return BookingViewAsync(input, cancellationToken);
    }

    private IActionResult MessageFailure(SessionMessageEditViewModel input, string message)
    {
        ModelState.AddModelError(string.Empty, message);
        return View(input);
    }
}