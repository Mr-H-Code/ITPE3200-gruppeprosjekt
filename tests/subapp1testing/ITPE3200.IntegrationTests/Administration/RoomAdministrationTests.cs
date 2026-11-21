using System.Net;
using ITPE3200.Core.Sessions;
using ITPE3200.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.MvcAuthTestHelpers;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Administration;

public sealed class RoomAdministrationTests
{
    [Fact]
    public async Task Admin_can_create_edit_and_delete_rooms()
    {
        await using var factory = new Authentication.SecurityWebApplicationFactory();
        await factory.CreateAdminAsync(Admin, Password);
        using var admin = await SignedInAsync(factory, Admin);

        using var created = await FormAsync(admin, "/admin/rooms/create", RoomForm(
            "Library A", 2, 6, enabled: true));
        Assert.Equal("/admin/rooms", created.Headers.Location?.OriginalString);

        int roomId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var room = await db.Rooms.SingleAsync(item => item.Name == "Library A");
            roomId = room.RoomId;
            Assert.Equal("Library A", room.Name);
            Assert.Equal(6, room.Capacity);
            Assert.True(room.IsAvailable);
        }

        using var edited = await FormAsync(admin, $"/admin/rooms/{roomId}/edit", RoomForm(
            "Library B", 3, 8, enabled: false));
        Assert.Equal("/admin/rooms", edited.Headers.Location?.OriginalString);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var room = await db.Rooms.SingleAsync(item => item.RoomId == roomId);
            Assert.Equal("Library B", room.Name);
            Assert.Equal(3, room.Floor);
            Assert.Equal(8, room.Capacity);
            Assert.False(room.IsAvailable);
        }

        using var deleted = await FormAsync(admin, $"/admin/rooms/{roomId}/delete", new());
        Assert.Equal("/admin/rooms", deleted.Headers.Location?.OriginalString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Null(await db.Rooms.SingleOrDefaultAsync(item => item.RoomId == roomId));
        }
    }

    [Fact]
    public async Task Room_management_requires_admin_and_antiforgery()
    {
        await using var factory = new Authentication.SecurityWebApplicationFactory();
        await factory.CreateAdminAsync(Admin, Password);
        await factory.CreateStudentAsync(Student, Password);
        using var student = await SignedInAsync(factory);
        using var admin = await SignedInAsync(factory, Admin);

        using var denied = await student.GetAsync("/admin/rooms");
        Assert.Equal("/account/denied", denied.Headers.Location?.AbsolutePath);
        using var createDenied = await FormAsync(student, "/admin/rooms/create", RoomForm("Room X", 1, 2));
        Assert.Equal("/account/denied", createDenied.Headers.Location?.AbsolutePath);
        using var withoutToken = await FormAsync(
            admin, "/admin/rooms/create", RoomForm("Room X", 1, 2), csrf: false);
        Assert.Equal(HttpStatusCode.BadRequest, withoutToken.StatusCode);
    }

    [Fact]
    public async Task Admin_cannot_shrink_or_delete_a_room_used_by_an_upcoming_session()
    {
        await using var factory = new Authentication.SecurityWebApplicationFactory();
        await factory.CreateAdminAsync(Admin, Password);
        using var admin = await SignedInAsync(factory, Admin);
        using var created = await FormAsync(admin, "/admin/rooms/create", RoomForm(
            "Group Room", 1, 3));

        int roomId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var room = await db.Rooms.SingleAsync(item => item.Name == "Group Room");
            roomId = room.RoomId;
            var session = new StudySession
            {
                Title = "Exam preparation",
                Subject = "ITPE3200",
                RoomId = roomId,
                CreatedByUserId = "owner",
                StartTime = DateTime.Now.AddDays(1),
                EndTime = DateTime.Now.AddDays(1).AddHours(2),
                Participants =
                [
                    new SessionParticipant { UserId = "student-1" },
                    new SessionParticipant { UserId = "student-2" }
                ]
            };
            db.StudySessions.Add(session);
            await db.SaveChangesAsync();
        }

        using var refusedEdit = await FormAsync(admin, $"/admin/rooms/{roomId}/edit", RoomForm(
            "Group Room", 1, 2));
        Assert.Equal(HttpStatusCode.OK, refusedEdit.StatusCode);
        Assert.Contains("owner and participants", await refusedEdit.Content.ReadAsStringAsync());

        using var refusedDelete = await FormAsync(admin, $"/admin/rooms/{roomId}/delete", new());
        Assert.Equal(HttpStatusCode.OK, refusedDelete.StatusCode);
        Assert.Contains("bookings or study sessions", await refusedDelete.Content.ReadAsStringAsync());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(3,
                (await db.Rooms.SingleAsync(item => item.RoomId == roomId)).Capacity);
        }
    }

    private static Dictionary<string, string> RoomForm(
        string name, int floor, int capacity, bool enabled = true)
    {
        var fields = new Dictionary<string, string>
        {
            ["Name"] = name,
            ["Floor"] = floor.ToString(),
            ["Capacity"] = capacity.ToString()
        };
        fields["IsAvailable"] = enabled ? "true" : "false";
        return fields;
    }
}
