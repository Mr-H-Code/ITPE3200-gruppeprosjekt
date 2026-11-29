using System.Data;
using ITPE3200.Core.Rooms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITPE3200.Infrastructure.Data;

public class RoomRepository : IRoomRepository
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<RoomRepository> _logger;

    public RoomRepository(ApplicationDbContext db, ILogger<RoomRepository> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<IEnumerable<Room>?> GetAll()
    {
        try
        {
            return await _db.Rooms.AsNoTracking().OrderBy(r => r.Name).ToListAsync();
        }
        catch (Exception e)
        {
            _logger.LogError("[RoomRepository] rooms ToListAsync() failed when GetAll(), error message: {e}", e.Message);
            return null;
        }
    }

    public async Task<IEnumerable<Room>?> GetAvailable()
    {
        try
        {
            return await _db.Rooms.AsNoTracking()
                .Where(r => r.IsAvailable)
                .OrderBy(r => r.Name)
                .ToListAsync();
        }
        catch (Exception e)
        {
            _logger.LogError("[RoomRepository] rooms ToListAsync() failed when GetAvailable(), error message: {e}", e.Message);
            return null;
        }
    }

    public async Task<Room?> GetRoomById(int id)
    {
        try
        {
            return await _db.Rooms.FindAsync(id);
        }
        catch (Exception e)
        {
            _logger.LogError("[RoomRepository] room FindAsync(id) failed when GetRoomById for RoomId {RoomId:0000}, error message: {e}", id, e.Message);
            return null;
        }
    }

    public async Task<RoomSaveResult> SaveManaged(
        Room input, int? id, DateTime now, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            var room = id.HasValue
                ? await _db.Rooms.SingleOrDefaultAsync(
                    item => item.RoomId == id.Value, cancellationToken)
                : null;
            if (id.HasValue && room is null)
                return new RoomSaveResult(RoomSaveStatus.NotFound);

            if (id.HasValue && await _db.StudySessions.AnyAsync(session =>
                    session.RoomId == id.Value && session.EndTime > now &&
                    session.Participants.Count + 1 > input.Capacity,
                    cancellationToken))
                return new RoomSaveResult(RoomSaveStatus.RoomTooSmall);

            var name = input.Name.Trim();
            var foldedName = ApplicationDbContext.FoldCase(name);
            if (await _db.Rooms.AnyAsync(item =>
                    ApplicationDbContext.FoldCase(item.Name) == foldedName &&
                    item.RoomId != (id ?? 0),
                    cancellationToken))
                return new RoomSaveResult(RoomSaveStatus.NameTaken);

            room ??= new Room();
            room.Name = name;
            room.Floor = input.Floor;
            room.Capacity = input.Capacity;
            room.IsAvailable = input.IsAvailable;

            if (!id.HasValue)
                _db.Rooms.Add(room);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new RoomSaveResult(RoomSaveStatus.Saved, room);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(
                "[RoomRepository] managed room save failed for RoomId {RoomId}, error message: {e}",
                id, e.Message);
            _db.ChangeTracker.Clear();
            return new RoomSaveResult(RoomSaveStatus.Failed);
        }
    }

    public async Task<RoomDeleteStatus> DeleteManaged(
        int id, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            var room = await _db.Rooms.SingleOrDefaultAsync(
                item => item.RoomId == id, cancellationToken);
            if (room is null)
                return RoomDeleteStatus.NotFound;

            if (await _db.Bookings.AnyAsync(item => item.RoomId == id, cancellationToken) ||
                await _db.StudySessions.AnyAsync(item => item.RoomId == id, cancellationToken))
                return RoomDeleteStatus.InUse;

            _db.Rooms.Remove(room);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return RoomDeleteStatus.Deleted;
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(
                "[RoomRepository] managed room deletion failed for RoomId {RoomId}, error message: {e}",
                id, e.Message);
            _db.ChangeTracker.Clear();
            return RoomDeleteStatus.Failed;
        }
    }
}