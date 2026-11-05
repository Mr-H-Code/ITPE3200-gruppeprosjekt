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
}