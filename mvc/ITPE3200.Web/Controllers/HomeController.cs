using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ITPE3200.Models;
using ITPE3200.Web.Features.Authentication.Setup;

namespace ITPE3200.Controllers;

public class HomeController(InitialSetupAccess setup) : Controller
{
    [AllowAnonymous]
    public async Task<IActionResult> Index()
    {
        if (await setup.IsAvailableAsync())
            return RedirectToAction("Index", "Setup");

        return View();
    }

    [AllowAnonymous]
    public IActionResult Privacy()
    {
        return View();
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
