using System.Data;
using ITPE3200.Core.Bookings;
using ITPE3200.Core.Sessions;
using ITPE3200.Core.Workflows;
using ITPE3200.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Infrastructure.Services;

public sealed class BookingService(ApplicationDbContext db, BookingClock clock) : IBookingService
{
    private IQueryable<Booking> Related() => db.Bookings.Include(b => b.Room).Include(b => b.StudySession);

    public async Task<IReadOnlyList<BookingSummary>> Mine(string userId, int page, int pageSize, CancellationToken ct)
    {
        var skip = StudyRoomPolicy.Skip(page, pageSize);
        var bookings = await Related().AsNoTracking().Where(b => b.UserId == userId)
            .OrderBy(b => b.StartTime).ThenBy(b => b.BookingId).Skip(skip).Take(pageSize).ToListAsync(ct);
        return bookings.Select(Summary).ToArray();
    }

    public async Task<BookingSummary> Get(string userId, int id, CancellationToken ct) =>
        Summary(await Related().AsNoTracking().SingleOrDefaultAsync(b => b.BookingId == id && b.UserId == userId, ct)
            ?? throw StudyRoomPolicy.Missing());

    public async Task<BookingSummary> Save(string userId, int? id, BookingCommand command, CancellationToken ct)
    {
        // Acquire SQLite's write reservation before any ownership/conflict/capacity reads.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var existing = id.HasValue
            ? await Related().Include(b => b.StudySession).ThenInclude(s => s.Participants)
                .SingleOrDefaultAsync(b => b.BookingId == id.Value && b.UserId == userId, ct)
            : null;
        if (id.HasValue && existing is null) throw StudyRoomPolicy.Missing();
        var (start, end) = StudyRoomPolicy.Slot(command, clock.Now);
        var room = await db.Rooms.SingleOrDefaultAsync(r => r.RoomId == command.RoomId && r.IsAvailable, ct)
            ?? throw StudyRoomPolicy.Conflict("room_unavailable", "Choose an enabled room that exists.");
        if (await db.Bookings.AnyAsync(BookingRules.ConflictsWith(command.RoomId, start, end, id), ct))
            throw StudyRoomPolicy.Conflict("booking_conflict", "This room is already booked for that time.");
        StudyRoomPolicy.Capacity(existing?.StudySession.Participants.Count ?? 0, room.Capacity);
        var booking = existing ?? new Booking
        {
            UserId = userId,
            StudySession = new StudySession { CreatedByUserId = userId }
        };
        booking.RoomId = room.RoomId;
        booking.Room = room;
        booking.StartTime = start;
        booking.EndTime = end;
        booking.StudySession.RoomId = room.RoomId;
        booking.StudySession.Room = room;
        booking.StudySession.StartTime = start;
        booking.StudySession.EndTime = end;
        booking.StudySession.Subject = command.Subject.Trim();
        booking.StudySession.Title = command.Topic.Trim();
        booking.StudySession.AllowParticipants = command.AllowParticipants ? 1 : 0;
        if (existing is null) db.Bookings.Add(booking);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Summary(booking);
    }

    public async Task Delete(string userId, int id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var booking = await Related().SingleOrDefaultAsync(b => b.BookingId == id && b.UserId == userId, ct)
            ?? throw StudyRoomPolicy.Missing();
        db.Bookings.Remove(booking);
        db.StudySessions.Remove(booking.StudySession);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private BookingSummary Summary(Booking booking) => new(booking.BookingId, booking.StudySessionId,
        new RoomSummary(booking.RoomId, booking.Room.Name, booking.Room.Floor, booking.Room.Capacity),
        DateOnly.FromDateTime(booking.StartTime), (booking.StartTime.Hour - 6) / 2, clock.TimeZoneId,
        booking.StudySession.Subject, booking.StudySession.Title, booking.StudySession.AllowParticipants > 0,
        booking.StartTime <= clock.Now);
}
