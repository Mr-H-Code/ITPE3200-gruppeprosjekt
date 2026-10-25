using ITPE3200.Infrastructure.Data;
using ITPE3200.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Web.Features.Dashboard;

[Route("dashboard")]
public sealed class DashboardController(IRoomRepository rooms) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index() =>
        View(new DashboardViewModel { Rooms = (await rooms.GetAvailable())?.ToList() ?? [] });
}