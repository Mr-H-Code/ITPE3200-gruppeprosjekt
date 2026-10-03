using ITPE3200.Core.Bookings;
using ITPE3200.Core.Rooms;
using ITPE3200.Core.Sessions;
using ITPE3200.Web.Models;
using Microsoft.AspNetCore.Mvc;
using ITPE3200.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Web.Features.Dashboard;

[Route("dashboard")]
public sealed class DashboardController(
    ApplicationDbContext db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var model = new DashboardViewModel
        {
            Rooms = await db.Rooms
                .AsNoTracking()
                .ToListAsync(),

            StudySessions = await db.StudySessions
                .Include(session => session.Room)
                .AsNoTracking()
                .ToListAsync(),

            Bookings = await db.Bookings
                .Include(booking => booking.Room)
                .Include(booking => booking.StudySession)
                .AsNoTracking()
                .ToListAsync()
        };

        return View(model);
    }
}
