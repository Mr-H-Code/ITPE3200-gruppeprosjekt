using ITPE3200.Infrastructure.Data;
using ITPE3200.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Web.Features.Dashboard;

[Route("dashboard")]
public sealed class DashboardController(ApplicationDbContext db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index() => View(new DashboardViewModel
    {
        Rooms = await db.Rooms.AsNoTracking().Where(room => room.IsAvailable)
            .OrderBy(room => room.Name).ToListAsync()
    });
}
