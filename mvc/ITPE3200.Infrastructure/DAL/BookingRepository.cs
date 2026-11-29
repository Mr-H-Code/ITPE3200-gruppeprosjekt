using System.Data;
using ITPE3200.Core.Bookings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITPE3200.Infrastructure.Data;

public enum BookingSaveStatus { Saved, NotFound, InThePast, RoomUnavailable, Conflict, RoomTooSmall, Failed }

public sealed record BookingSaveResult(BookingSaveStatus Status, Booking? Booking = null);

public enum BookingDeleteStatus { Deleted, NotFound, Failed }

public class BookingRepository(
    ApplicationDbContext db,
    ILogger<BookingRepository> logger)
{
    private IQueryable<Booking> WithRelations() =>
        db.Bookings.Include(b => b.Room).Include(b => b.StudySession);

    public async Task<IEnumerable<Booking>?> GetByUser(string userId)
    {
        try
        {
            return await WithRelations().AsNoTracking()
                .Where(b => b.UserId == userId)
                .OrderBy(b => b.StartTime)
                .ToListAsync();
        }
        catch (Exception e)
        {
            logger.LogError("[BookingRepository] bookings ToListAsync() failed when GetByUser() for UserId {UserId}, error message: {e}", userId, e.Message);
            return null;
        }
    }

    // Ownership is part of the query, so a user can never read another user's booking.
    public async Task<Booking?> GetOwnedById(string userId, int id)
    {
        try
        {
            return await WithRelations().AsNoTracking()
                .Include(b => b.StudySession).ThenInclude(s => s.Participants)
                .SingleOrDefaultAsync(b => b.BookingId == id && b.UserId == userId);
        }
        catch (Exception e)
        {
            logger.LogError("[BookingRepository] booking lookup failed when GetOwnedById for BookingId {BookingId:0000}, error message: {e}", id, e.Message);
            return null;
        }
    }

    public async Task<BookingSaveResult> SaveOwned(Booking booking, string userId, int? id)
    {
        try
        {
            // SQLite takes the write lock here, BEFORE checking for conflicts.
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            var existing = id.HasValue
                ? await WithRelations().SingleOrDefaultAsync(b => b.BookingId == id.Value && b.UserId == userId)
                : null;
            if (id.HasValue && existing == null)
                return new BookingSaveResult(BookingSaveStatus.NotFound);

            if (booking.StartTime <= DateTime.Now)
                return new BookingSaveResult(BookingSaveStatus.InThePast);
            var room = await db.Rooms.AsNoTracking()
                .SingleOrDefaultAsync(r => r.RoomId == booking.RoomId && r.IsAvailable);
            if (room is null)
                return new BookingSaveResult(BookingSaveStatus.RoomUnavailable);
            if (existing is not null)
            {
                var memberCount = 1 + await db.SessionParticipants
                    .CountAsync(p => p.StudySessionId == existing.StudySessionId);
                if (room.Capacity < memberCount)
                    return new BookingSaveResult(BookingSaveStatus.RoomTooSmall);
            }
            if (await db.Bookings.AnyAsync(
                    BookingRules.ConflictsWith(booking.RoomId, booking.StartTime, booking.EndTime, id)))
                return new BookingSaveResult(BookingSaveStatus.Conflict);

            if (existing == null)
            {
                booking.UserId = userId;
                db.Bookings.Add(booking);
                existing = booking;
            }
            else
            {
                existing.RoomId = booking.RoomId;
                existing.StartTime = booking.StartTime;
                existing.EndTime = booking.EndTime;
                existing.StudySession.RoomId = booking.StudySession.RoomId;
                existing.StudySession.StartTime = booking.StudySession.StartTime;
                existing.StudySession.EndTime = booking.StudySession.EndTime;
                existing.StudySession.Title = booking.StudySession.Title;
                existing.StudySession.Subject = booking.StudySession.Subject;
                existing.StudySession.AllowParticipants = booking.StudySession.AllowParticipants;
            }

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return new BookingSaveResult(BookingSaveStatus.Saved, existing);
        }
        catch (Exception e)
        {
            logger.LogError("[BookingRepository] SaveOwned failed for BookingId {BookingId}, error message: {e}", id, e.Message);
            db.ChangeTracker.Clear();
            return new BookingSaveResult(BookingSaveStatus.Failed);
        }
    }

    public async Task<BookingDeleteStatus> DeleteOwned(string userId, int id)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var booking = await WithRelations().SingleOrDefaultAsync(b => b.BookingId == id && b.UserId == userId);
            if (booking == null)
                return BookingDeleteStatus.NotFound;

            db.Bookings.Remove(booking);
            db.StudySessions.Remove(booking.StudySession);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return BookingDeleteStatus.Deleted;
        }
        catch (Exception e)
        {
            logger.LogError("[BookingRepository] DeleteOwned failed for BookingId {BookingId:0000}, error message: {e}", id, e.Message);
            db.ChangeTracker.Clear();
            return BookingDeleteStatus.Failed;
        }
    }
}