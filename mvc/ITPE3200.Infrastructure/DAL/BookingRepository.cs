using System.Data;
using ITPE3200.Core.Bookings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITPE3200.Infrastructure.Data;

public class BookingRepository : IBookingRepository
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<BookingRepository> _logger;

    public BookingRepository(ApplicationDbContext db, ILogger<BookingRepository> logger)
    {
        _db = db;
        _logger = logger;
    }

    private IQueryable<Booking> WithRelations() =>
        _db.Bookings.Include(b => b.Room).Include(b => b.StudySession);

    public async Task<IEnumerable<Booking>?> GetAll()
    {
        try
        {
            return await WithRelations().AsNoTracking().OrderBy(b => b.StartTime).ToListAsync();
        }
        catch (Exception e)
        {
            _logger.LogError("[BookingRepository] bookings ToListAsync() failed when GetAll(), error message: {e}", e.Message);
            return null;
        }
    }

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
            _logger.LogError("[BookingRepository] bookings ToListAsync() failed when GetByUser() for UserId {UserId}, error message: {e}", userId, e.Message);
            return null;
        }
    }

    public async Task<Booking?> GetBookingById(int id)
    {
        try
        {
            return await WithRelations().AsNoTracking().SingleOrDefaultAsync(b => b.BookingId == id);
        }
        catch (Exception e)
        {
            _logger.LogError("[BookingRepository] booking lookup failed when GetBookingById for BookingId {BookingId:0000}, error message: {e}", id, e.Message);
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
            _logger.LogError("[BookingRepository] booking lookup failed when GetOwnedById for BookingId {BookingId:0000}, error message: {e}", id, e.Message);
            return null;
        }
    }

    public async Task<bool> Create(Booking booking)
    {
        try
        {
            _db.Bookings.Add(booking);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[BookingRepository] booking creation failed for booking {@booking}, error message: {e}", booking, e.Message);
            return false;
        }
    }

    public async Task<bool> Update(Booking booking)
    {
        try
        {
            _db.Bookings.Update(booking);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[BookingRepository] booking update failed for BookingId {BookingId:0000}, error message: {e}", booking.BookingId, e.Message);
            return false;
        }
    }

    public async Task<bool> Delete(int id)
    {
        try
        {
            var booking = await _db.Bookings.FindAsync(id);
            if (booking == null)
            {
                _logger.LogError("[BookingRepository] booking not found for the BookingId {BookingId:0000}", id);
                return false;
            }

            _db.Bookings.Remove(booking);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[BookingRepository] booking deletion failed for the BookingId {BookingId:0000}, error message: {e}", id, e.Message);
            return false;
        }
    }

    public async Task<BookingSaveResult> SaveOwned(Booking booking, string userId, int? id)
    {
        try
        {
            // SQLite takes the write lock here, BEFORE checking for conflicts.
            await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            var existing = id.HasValue
                ? await WithRelations().SingleOrDefaultAsync(b => b.BookingId == id.Value && b.UserId == userId)
                : null;
            if (id.HasValue && existing == null)
                return new BookingSaveResult(BookingSaveStatus.NotFound);

            if (booking.StartTime <= DateTime.Now)
                return new BookingSaveResult(BookingSaveStatus.InThePast);
            var room = await _db.Rooms.AsNoTracking()
                .SingleOrDefaultAsync(r => r.RoomId == booking.RoomId && r.IsAvailable);
            if (room is null)
                return new BookingSaveResult(BookingSaveStatus.RoomUnavailable);
            if (existing is not null)
            {
                var memberCount = 1 + await _db.SessionParticipants
                    .CountAsync(p => p.StudySessionId == existing.StudySessionId);
                if (room.Capacity < memberCount)
                    return new BookingSaveResult(BookingSaveStatus.RoomTooSmall);
            }
            if (await _db.Bookings.AnyAsync(
                    BookingRules.ConflictsWith(booking.RoomId, booking.StartTime, booking.EndTime, id)))
                return new BookingSaveResult(BookingSaveStatus.Conflict);

            if (existing == null)
            {
                booking.UserId = userId;
                _db.Bookings.Add(booking);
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

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            return new BookingSaveResult(BookingSaveStatus.Saved, existing);
        }
        catch (Exception e)
        {
            _logger.LogError("[BookingRepository] SaveOwned failed for BookingId {BookingId}, error message: {e}", id, e.Message);
            _db.ChangeTracker.Clear();
            return new BookingSaveResult(BookingSaveStatus.Failed);
        }
    }

    public async Task<BookingDeleteStatus> DeleteOwned(string userId, int id)
    {
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var booking = await WithRelations().SingleOrDefaultAsync(b => b.BookingId == id && b.UserId == userId);
            if (booking == null)
                return BookingDeleteStatus.NotFound;

            _db.Bookings.Remove(booking);
            _db.StudySessions.Remove(booking.StudySession);
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            return BookingDeleteStatus.Deleted;
        }
        catch (Exception e)
        {
            _logger.LogError("[BookingRepository] DeleteOwned failed for BookingId {BookingId:0000}, error message: {e}", id, e.Message);
            _db.ChangeTracker.Clear();
            return BookingDeleteStatus.Failed;
        }
    }
}