using ITPE3200.Core.Bookings;
using ITPE3200.Core.Rooms;
using ITPE3200.Core.Sessions;
using ITPE3200.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Web.Features.Dashboard;

[Route("dashboard")]
public sealed class DashboardController : Controller
{
    [HttpGet("")]
    public IActionResult Index()
    {
        var startTime = DateTime.Now.AddHours(2);
        var endTime = DateTime.Now.AddHours(4);

        var model = new DashboardViewModel
        {
            Rooms =
            [
                new Room
                {
                    RoomId = 1,
                    Name = "Room A",
                    Building = "Main Building",
                    Floor = 1,
                    Capacity = 6,
                    HasProjector = true,
                    IsAvailable = true
                },
                new Room
                {
                    RoomId = 2,
                    Name = "Room B",
                    Building = "Main Building",
                    Floor = 2,
                    Capacity = 8,
                    HasProjector = false,
                    IsAvailable = false
                }
            ],
            StudySessions =
            [
                new StudySession
                {
                    StudySessionId = 1,
                    Title = "ITPE3200 Exam Prep",
                    Subject = "ITPE3200",
                    StartTime = startTime,
                    EndTime = endTime,
                    RoomId = 1,
                    CreatedByUserId = 1
                }
            ],
            Bookings =
            [
                new Booking
                {
                    BookingId = 1,
                    UserId = 1,
                    RoomId = 1,
                    StudySessionId = 1,
                    StartTime = startTime,
                    EndTime = endTime
                }
            ]
        };

        return View(model);
    }
}
