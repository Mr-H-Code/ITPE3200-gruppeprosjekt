using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ITPE3200.Infrastructure.Data;

public static class DBInit
{
    // Runs automatically in Development. Migrations keep the existing database and data
    // (EnsureDeleted/EnsureCreated would wipe it and bypass the migrations).
    public static void Seed(IApplicationBuilder app)
    {
        using var serviceScope = app.ApplicationServices.CreateScope();
        var context = serviceScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.Database.Migrate();
        RoomSeeder.SeedAsync(context).GetAwaiter().GetResult();
    }
}