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

   
}