using ITPE3200.Core.Bookings;
using ITPE3200.Core.Rooms;
using ITPE3200.Core.Sessions;

namespace ITPE3200.Web.Models;

public class DashboardViewModel
{
    public List<Room> Rooms { get; set;} = new List<Room>();

    public List<StudySession> StudySessions { get; set;} = new List<StudySession>();
    public List<Booking> Bookings { get; set;} = new List<Booking>();

    // Vi kan legge til en midlertidlig teller som teller antall ledige rom
    public int AvailableRoomCount => Rooms.Count(room => room.IsAvailable);

    
} 