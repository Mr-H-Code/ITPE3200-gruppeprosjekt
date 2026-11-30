using ITPE3200.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ITPE3200.IntegrationTests.Rooms;

public sealed class BookingMigrationTests
{
    [Fact]
    public async Task New_migration_keeps_existing_rooms_users_and_booking_rows()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261003143309_AddRoomStudySessionAndBooking");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Rooms (RoomId, Name, Floor, Capacity, IsAvailable) VALUES (1, 'Existing room', 1, 9, 1);
            INSERT INTO AspNetUsers (Id, EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
                VALUES ('existing-user', 0, 0, 0, 0, 0);
            INSERT INTO StudySessions (StudySessionId, Title, Subject, StartTime, EndTime, RoomId, CreatedByUserId, AllowParticipants)
                VALUES (1, 'Legacy session', 'Testing', '2030-01-01 08:00:00', '2030-01-01 10:00:00', 1, 'existing-user', 0);
            INSERT INTO Bookings (BookingId, UserId, RoomId, StudySessionId, StartTime, EndTime)
                VALUES (1, 17, 1, 1, '2030-01-01 08:00:00', '2030-01-01 10:00:00');
            """);
        await migrator.MigrateAsync();
        Assert.Equal("17", (await db.Bookings.SingleAsync()).UserId);
        Assert.Equal("Existing room", (await db.Rooms.SingleAsync()).Name);
        Assert.Equal("existing-user", (await db.Users.SingleAsync()).Id);
        Assert.Equal("Legacy session", (await db.StudySessions.SingleAsync()).Title);
        Assert.False(db.Database.HasPendingModelChanges());

        var duplicate = await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Bookings (UserId, RoomId, StudySessionId, StartTime, EndTime)
            SELECT UserId, RoomId, StudySessionId, StartTime, EndTime FROM Bookings LIMIT 1
            """));
        Assert.Equal(2067, duplicate.SqliteExtendedErrorCode); // SQLITE_CONSTRAINT_UNIQUE
    }
}
