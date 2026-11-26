using ITPE3200.Core.Rooms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Data;
using ITPE3200.Core.Workflows;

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

    public async Task<IEnumerable<Room>?> GetAll(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _db.Rooms.AsNoTracking().OrderBy(r => r.Name).ToListAsync(cancellationToken);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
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

    public async Task<Room?> GetRoomById(int id, CancellationToken cancellationToken = default)
    {
        return await _db.Rooms.FindAsync(new object[] { id }, cancellationToken);
    }

    public async Task<bool> Create(Room room)
    {
        try
        {
            _db.Rooms.Add(room);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[RoomRepository] room creation failed for room {@room}, error message: {e}", room, e.Message);
            return false;
        }
    }

    public async Task<bool> Update(Room room)
    {
        try
        {
            _db.Rooms.Update(room);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[RoomRepository] room update failed for RoomId {RoomId:0000}, error message: {e}", room.RoomId, e.Message);
            return false;
        }
    }

    public async Task<bool> Delete(int id)
    {
        try
        {
            var room = await _db.Rooms.FindAsync(id);
            if (room == null)
            {
                _logger.LogError("[RoomRepository] room not found for the RoomId {RoomId:0000}", id);
                return false;
            }

            _db.Rooms.Remove(room);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[RoomRepository] room deletion failed for the RoomId {RoomId:0000}, error message: {e}", id, e.Message);
            return false;
        }

    }

    public async Task<Room> SaveManaged(Room input, int? id, DateTime now, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var room = id.HasValue
            ? await _db.Rooms.SingleOrDefaultAsync(r => r.RoomId == id.Value, cancellationToken)
                ?? throw StudyRoomPolicy.Missing()
            : new Room();

        if (id.HasValue && await _db.StudySessions.AnyAsync(
            session => session.RoomId == id.Value && session.EndTime > now &&
                session.Participants.Count + 1 > input.Capacity, cancellationToken))
            throw StudyRoomPolicy.Conflict("room_too_small",
                "The room must hold the owner and participants of its upcoming sessions.");

        var name = input.Name.Trim();
        var foldedName = ApplicationDbContext.FoldCase(name);
        if (await _db.Rooms.AnyAsync(r => ApplicationDbContext.FoldCase(r.Name) == foldedName && r.RoomId != (id ?? 0), cancellationToken))
            throw StudyRoomPolicy.Conflict("room_name_taken", $"A room named {name} already exists.");

        room.Name = name;
        room.Floor = input.Floor;
        room.Capacity = input.Capacity;
        room.IsAvailable = input.IsAvailable;
        if (!id.HasValue) _db.Rooms.Add(room);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return room;
    }

    public async Task DeleteManaged(int id, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var room = await _db.Rooms.SingleOrDefaultAsync(r => r.RoomId == id, cancellationToken)
            ?? throw StudyRoomPolicy.Missing();
        if (await _db.Bookings.AnyAsync(b => b.RoomId == id, cancellationToken) ||
            await _db.StudySessions.AnyAsync(s => s.RoomId == id, cancellationToken))
            throw StudyRoomPolicy.Conflict("room_in_use", "Rooms with bookings or study sessions cannot be deleted.");
        _db.Rooms.Remove(room);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}