using ITPE3200.Core.Rooms;

namespace ITPE3200.Infrastructure.Data;

public interface IRoomRepository
{
    Task<IEnumerable<Room>?> GetAll(CancellationToken cancellationToken = default);
    Task<Room?> GetRoomById(int id, CancellationToken cancellationToken = default);
    Task<Room> SaveManaged(Room room, int? id, DateTime now, CancellationToken cancellationToken);
    Task DeleteManaged(int id, CancellationToken cancellationToken);
}