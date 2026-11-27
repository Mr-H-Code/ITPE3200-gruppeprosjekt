using ITPE3200.Infrastructure.Data;
using ITPE3200.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Web.Features.Dashboard;

[Route("dashboard")]
public sealed class DashboardController(IRoomRepository rooms) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var available = await rooms.GetAvailable();
        return available is null
            ? StatusCode(503, "Available rooms could not be loaded. Please try again shortly.")
            : View(new DashboardViewModel { Rooms = available.ToList() });
    }
}