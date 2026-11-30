using ITPE3200.Core.Rooms;
using ITPE3200.Core.Sessions;
using ITPE3200.Core.Bookings;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;

namespace ITPE3200.Infrastructure.Data;

public sealed class ApplicationDbContext : IdentityDbContext<IdentityUser>
{
    public DbSet<InitialSetupCompletion> InitialSetupCompletions =>
        Set<InitialSetupCompletion>();

    public DbSet<Room> Rooms => 
        Set<Room>();

    public DbSet<StudySession> StudySessions =>
        Set<StudySession>();

    public DbSet<Booking> Bookings =>
        Set<Booking>();

    public DbSet<SessionParticipant> SessionParticipants =>
        Set<SessionParticipant>();

    public DbSet<SessionMessage> SessionMessages =>
        Set<SessionMessage>();
    
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
        if (Database.GetDbConnection() is SqliteConnection sqlite)
            sqlite.CreateFunction<string, string>("itpe_upper", FoldCase, isDeterministic: true);
    }

    // Use identical Unicode casing for SQLite columns and incoming search text.
    [DbFunction("itpe_upper", IsBuiltIn = true)]
    public static string FoldCase(string text) => text.ToUpperInvariant();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Booking>(entity =>
        {
            entity.HasKey(booking => booking.BookingId);

            // A booking has one room and a room can have many bookings.
            entity.HasOne(booking => booking.Room)
                .WithMany(room => room.Bookings)
                .HasForeignKey(booking => booking.RoomId)
                .OnDelete(DeleteBehavior.Restrict);
            
            entity.HasOne(booking => booking.StudySession)
                .WithOne(studySession => studySession.Booking)
                .HasForeignKey<Booking>(booking => booking.StudySessionId)
                .OnDelete(DeleteBehavior.Cascade);
            
            entity.Property(booking => booking.UserId)
                .IsRequired();
        });

        modelBuilder.Entity<StudySession>(entity =>
        {
            entity.HasOne(studySession => studySession.Room)
                .WithMany(room => room.StudySessions)
                .HasForeignKey(studySession => studySession.RoomId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SessionParticipant>(entity =>
        {
            entity.HasOne(participant => participant.StudySession)
                .WithMany(session => session.Participants)
                .HasForeignKey(participant => participant.StudySessionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(participant => new { participant.StudySessionId, participant.UserId })
                .IsUnique();
        });

        modelBuilder.Entity<SessionMessage>(entity =>
        {
            entity.HasOne(message => message.StudySession)
                .WithMany(session => session.Messages)
                .HasForeignKey(message => message.StudySessionId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}