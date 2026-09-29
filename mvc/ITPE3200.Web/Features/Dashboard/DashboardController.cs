using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Web.Features.Dashboard;

[Route("dashboard")]
public sealed class DashboardController : Controller
{
    [HttpGet("")]
    public IActionResult Index() => View();
}
