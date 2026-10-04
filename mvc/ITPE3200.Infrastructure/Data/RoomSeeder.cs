using System.Data;
using ITPE3200.Core.Rooms;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Infrastructure.Data;

public static class RoomSeeder
{
    public static async Task SeedAsync(
        ApplicationDbContext db, CancellationToken cancellationToken = default)
    {
        // Lock before checking, so concurrent startup attempts cannot insert duplicates.
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var names = (await db.Rooms.Select(room => room.Name)
            .ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, floor, capacity) in SeedRooms)
        {
            if (names.Add(name))
                db.Rooms.Add(new Room
                {
                    Name = name,
                    Floor = floor,
                    Capacity = capacity,
                    IsAvailable = true
                });
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static readonly (string Name, int Floor, int Capacity)[] SeedRooms =
    {
        ("A101", 1, 2), ("A102", 1, 2), ("A103", 1, 4), ("A104", 1, 4), ("A105", 1, 6),
        ("B201", 2, 2), ("B202", 2, 4), ("B203", 2, 4), ("B204", 2, 6), ("B205", 2, 8),
        ("C301", 3, 2), ("C302", 3, 4), ("C303", 3, 6), ("C304", 3, 8), ("C310", 3, 10),
        ("D401", 4, 4), ("D402", 4, 6), ("D403", 4, 8), ("D404", 4, 10), ("D405", 4, 12)
    };
}
