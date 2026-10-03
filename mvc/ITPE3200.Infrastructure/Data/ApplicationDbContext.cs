using ITPE3200.Core.Rooms;
using ITPE3200.Core.Sessions;
using ITPE3200.Core.Bookings;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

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
    
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Booking>(entity =>
        {
            entity.HasKey(booking => booking.BookingId);

            // En Booking har en Room og at en Room kan ha mange Bookings
            entity.HasOne(booking => booking.Room)
                .WithMany(room => room.Bookings)
                .HasForeignKey(booking => booking.RoomId)
                .OnDelete(DeleteBehavior.Restrict);
            
            entity.HasOne(booking => booking.StudySession)
                .WithMany(studySession => studySession.Bookings)
                .HasForeignKey(booking => booking.StudySessionId)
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
    }
}