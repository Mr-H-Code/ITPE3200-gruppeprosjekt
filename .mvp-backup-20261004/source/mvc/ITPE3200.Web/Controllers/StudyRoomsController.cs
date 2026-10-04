using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Web.Controllers;

public class StudyRoomsController : Controller
{
    public IActionResult Index()
    {
        return RedirectToAction("Index", "Dashboard");
    }

    public IActionResult Booking()
    {
        return View();
    }

    public IActionResult Sessions()
    {
        return View();
    }

    public IActionResult MyBookings()
    {
        return View();
    }

    public IActionResult Details()
    {
        return View();
    }

    public IActionResult Edit()
    {
        return View();
    }

    public IActionResult Delete()
    {
        return View();
    }
}