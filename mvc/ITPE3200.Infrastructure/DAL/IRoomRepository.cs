using ITPE3200.Core.Rooms;

namespace ITPE3200.Infrastructure.Data;

public enum RoomSaveStatus { Saved, NotFound, NameTaken, RoomTooSmall, Failed }

public sealed record RoomSaveResult(RoomSaveStatus Status, Room? Room = null);

public enum RoomDeleteStatus { Deleted, NotFound, InUse, Failed }

public interface IRoomRepository
{
    Task<IEnumerable<Room>?> GetAll();
    Task<IEnumerable<Room>?> GetAvailable();
    Task<Room?> GetRoomById(int id);
    Task<bool> Create(Room room);
    Task<bool> Update(Room room);
    Task<bool> Delete(int id);
    Task<RoomSaveResult> SaveManaged(Room room, int? id, DateTime now, CancellationToken cancellationToken);
    Task<RoomDeleteStatus> DeleteManaged(int id, CancellationToken cancellationToken);
}