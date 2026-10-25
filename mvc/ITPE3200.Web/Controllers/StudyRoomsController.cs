using System.Data;
using ITPE3200.Core.Bookings;
using ITPE3200.Core.Sessions;
using ITPE3200.Infrastructure.Data;
using ITPE3200.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Web.Controllers;

[Authorize]
public sealed class StudyRoomsController(ApplicationDbContext db, UserManager<IdentityUser> users) : Controller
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
        if (!ModelState.IsValid)
        {
            if (id.HasValue && !await OwnedBookings().AnyAsync(booking => booking.BookingId == id.Value, cancellationToken))
                return NotFound();
            return await BookingViewAsync(input, cancellationToken);
        }

        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        // Slots 1..5 start at 08:00, 10:00, 12:00, 14:00 and 16:00.
        // This single-time-zone MVP stores the app server's local wall-clock times.
        var start = input.Date!.Value.ToDateTime(new TimeOnly(6 + 2 * input.TimeSlot, 0));
        var end = start.AddHours(2);
        try
        {
            // SQLite takes the write lock here, BEFORE checking for conflicts.
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var booking = id.HasValue
                ? await OwnedBookings().SingleOrDefaultAsync(booking => booking.BookingId == id.Value, cancellationToken)
                : null;
            if (id.HasValue && booking is null)
                return NotFound();

            if (start <= DateTime.Now)
                return await BookingFailureAsync(input, "The booking must start in the future.", cancellationToken);
            if (!await db.Rooms.AnyAsync(room => room.RoomId == input.RoomId && room.IsAvailable, cancellationToken))
                return await BookingFailureAsync(input, "Choose an enabled room that exists.", cancellationToken);
            if (await db.Bookings.AnyAsync(existing => existing.BookingId != (id ?? 0) &&
                    existing.RoomId == input.RoomId && existing.StartTime < end && existing.EndTime > start, cancellationToken))
                return await BookingFailureAsync(input,
                    "This room is already booked for that time. Choose another room or time.", cancellationToken);

            booking ??= new Booking
            {
                UserId = userId,
                StudySession = new StudySession { CreatedByUserId = userId }
            };
            booking.RoomId = booking.StudySession.RoomId = input.RoomId;
            booking.StartTime = booking.StudySession.StartTime = start;
            booking.EndTime = booking.StudySession.EndTime = end;
            booking.StudySession.Title = input.Topic.Trim();
            booking.StudySession.Subject = input.Subject.Trim();
            booking.StudySession.AllowParticipants = input.AllowParticipants ? 1 : 0;
            if (!id.HasValue)
                db.Bookings.Add(booking);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return RedirectToAction(nameof(Details), new { id = booking.BookingId });
        }
        catch (Exception exception) when (IsDatabaseBusy(exception))
        {
            return await BookingFailureAsync(input, "The database is busy. Please try again shortly.", cancellationToken);
        }
    }

    [HttpGet]
    public async Task<IActionResult> MyBookings(CancellationToken cancellationToken) =>
        View(await OwnedBookings().AsNoTracking().OrderBy(booking => booking.StartTime).ToListAsync(cancellationToken));

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var booking = await OwnedBookings().AsNoTracking()
            .SingleOrDefaultAsync(booking => booking.BookingId == id, cancellationToken);
        return booking is null ? NotFound() : View(booking);
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var booking = await OwnedBookings().AsNoTracking()
            .SingleOrDefaultAsync(booking => booking.BookingId == id, cancellationToken);
        return booking is null ? NotFound() : View(booking);
    }

    [HttpPost, ActionName(nameof(Delete))]
    public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            // Repeat the ownership check on POST, even if the confirmation page was bypassed.
            var booking = await OwnedBookings()
                .SingleOrDefaultAsync(booking => booking.BookingId == id, cancellationToken);
            if (booking is null)
                return NotFound();
            db.Bookings.Remove(booking);
            db.StudySessions.Remove(booking.StudySession);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return RedirectToAction(nameof(MyBookings));
        }
        catch (Exception exception) when (IsDatabaseBusy(exception))
        {
            db.ChangeTracker.Clear();
            ModelState.AddModelError(string.Empty, "The database is busy. Please try again shortly.");
            return await Delete(id, cancellationToken);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Sessions(CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        var sessions = await db.StudySessions.AsNoTracking()
            .Include(session => session.Room)
            .Include(session => session.Participants)
            .Where(session => session.AllowParticipants > 0 &&
                session.EndTime > DateTime.Now)
            .OrderBy(session => session.StartTime)
            .ToListAsync(cancellationToken);

        ViewBag.UserId = userId;
        return View(sessions);
    }

    [HttpPost]
    public async Task<IActionResult> Join(int id, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            var session = await db.StudySessions
                .Include(studySession => studySession.Room)
                .Include(studySession => studySession.Participants)
                .SingleOrDefaultAsync(studySession => studySession.StudySessionId == id, cancellationToken);
            if (session is null)
                return NotFound();
            if (session.AllowParticipants <= 0 || session.EndTime <= DateTime.Now)
                return BadRequest("This study session is not open for participants.");
            if (session.CreatedByUserId == userId ||
                session.Participants.Any(participant => participant.UserId == userId))
                return RedirectToAction(nameof(Chat), new { id });
            if (MemberCount(session) >= session.Room.Capacity)
                return BadRequest("This study session is full.");

            db.SessionParticipants.Add(new SessionParticipant
            {
                StudySessionId = id,
                UserId = userId
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (IsDatabaseBusy(exception))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "The database is busy. Please try again shortly.");
        }
        return RedirectToAction(nameof(Chat), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Leave(int id, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        var participant = await db.SessionParticipants.SingleOrDefaultAsync(
            p => p.StudySessionId == id && p.UserId == userId, cancellationToken);
        if (participant is null)
            return NotFound();

        db.SessionParticipants.Remove(participant);
        await db.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Sessions));
    }

    // The creator always occupies one place in the room.
    private static int MemberCount(StudySession session) => 1 + session.Participants.Count;

    [HttpGet]
    public async Task<IActionResult> Chat(int id, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        var session = await SessionForChatAsync(id, userId, cancellationToken);
        if (session is null)
            return NotFound();

        var messages = await db.SessionMessages.AsNoTracking()
            .Where(message => message.StudySessionId == id)
            .OrderBy(message => message.CreatedAt)
            .ToListAsync(cancellationToken);
        return View(await ChatViewModelAsync(session, messages, cancellationToken));
    }

    [HttpPost]
    public async Task<IActionResult> Chat(int id, SessionMessageInput input, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null)
            return Challenge();

        var session = await SessionForChatAsync(id, userId, cancellationToken);
        if (session is null)
            return NotFound();
        if (!ModelState.IsValid)
        {
            var messages = await db.SessionMessages.AsNoTracking()
                .Where(message => message.StudySessionId == id)
                .OrderBy(message => message.CreatedAt)
                .ToListAsync(cancellationToken);
            return View(await ChatViewModelAsync(session, messages, cancellationToken));
        }

        db.SessionMessages.Add(new SessionMessage
        {
            StudySessionId = id,
            UserId = userId,
            Content = input.Content.Trim()
        });
        await db.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Chat), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var booking = await OwnedBookings().AsNoTracking()
            .SingleOrDefaultAsync(booking => booking.BookingId == id, cancellationToken);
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

    private IQueryable<Booking> OwnedBookings()
    {
        var userId = users.GetUserId(User);
        return db.Bookings.Where(booking => booking.UserId == userId)
            .Include(booking => booking.Room).Include(booking => booking.StudySession);
    }

    private async Task<IActionResult> BookingViewAsync(BookingInput input, CancellationToken cancellationToken)
    {
        input.Rooms = await db.Rooms.AsNoTracking().Where(room => room.IsAvailable)
            .OrderBy(room => room.Name).ToListAsync(cancellationToken);
        return View("Booking", input);
    }

    private async Task<StudySession?> SessionForChatAsync(
        int id, string userId, CancellationToken cancellationToken)
    {
        return await db.StudySessions
            .Include(session => session.Room)
            .Include(session => session.Participants)
            .SingleOrDefaultAsync(session => session.StudySessionId == id &&
                (session.CreatedByUserId == userId ||
                 session.Participants.Any(participant => participant.UserId == userId)),
                cancellationToken);
    }

    private async Task<SessionChatViewModel> ChatViewModelAsync(
        StudySession session, IReadOnlyList<SessionMessage> messages,
        CancellationToken cancellationToken)
    {
        var userIds = messages.Select(message => message.UserId).Distinct().ToList();
        var senderNames = await users.Users
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(
                user => user.Id,
                user => user.Email ?? "Unknown user",
                cancellationToken);

        return new SessionChatViewModel
        {
            Session = session,
            UserId = users.GetUserId(User) ?? string.Empty,
            Messages = messages,
            SenderNames = senderNames
        };
    }

    private Task<IActionResult> BookingFailureAsync(BookingInput input, string message, CancellationToken cancellationToken)
    {
        ModelState.AddModelError(string.Empty, message);
        return BookingViewAsync(input, cancellationToken);
    }

    private static bool IsDatabaseBusy(Exception exception) => exception is SqliteException { SqliteErrorCode: 5 or 6 } ||
        exception is DbUpdateException { InnerException: SqliteException { SqliteErrorCode: 5 or 6 } };
}
