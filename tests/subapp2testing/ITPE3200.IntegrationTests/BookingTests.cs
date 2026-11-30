using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ITPE3200.Api.DTOs;
using ITPE3200.Core.Workflows;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Subapp2.Testing;
using static Subapp2.IntegrationTests.ApiChecks;

namespace Subapp2.IntegrationTests;

public sealed class BookingTests
{
    [Fact]
    public async Task Creating_moving_and_cancelling_a_booking_updates_its_session()
    {
        await using var app = await ApiApplication.StartAsync();
        using var owner = await app.SignedInAsync();
        var input = Booking(app.RoomId);
        using var response = await owner.PostAsJsonAsync("/api/bookings", new
        {
            input.RoomId, input.Date, input.TimeSlot, input.Subject, input.Topic,
            input.AllowParticipants, userId = "ignored", studySessionId = 999
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var created = (await response.Content.ReadFromJsonAsync<BookingSummary>())!;
        Assert.Equal(created, await owner.GetFromJsonAsync<BookingSummary>(response.Headers.Location));
        var path = $"/api/bookings/{created.Id}";
        var moved = await ReadAsync<BookingSummary>(await owner.PutAsJsonAsync(path,
            input with { RoomId = app.OtherRoomId, TimeSlot = 2, Topic = "Moved booking" }));
        Assert.Equal(created.Id, moved.Id);
        Assert.Equal(created.SessionId, moved.SessionId);

        var user = (await owner.GetFromJsonAsync<CurrentUserDto>("/api/auth/me"))!;
        await app.WithDatabaseAsync(async db =>
        {
            var booking = await db.Bookings.Include(row => row.StudySession).SingleAsync();
            Assert.Equal(user.UserId, booking.UserId);
            Assert.Equal(user.UserId, booking.StudySession.CreatedByUserId);
            Assert.Equal(app.OtherRoomId, booking.RoomId);
            Assert.Equal(booking.RoomId, booking.StudySession.RoomId);
            Assert.Equal(booking.StartTime, booking.StudySession.StartTime);
            Assert.Equal("Moved booking", booking.StudySession.Title);

            var duplicate = await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlRawAsync("""
                INSERT INTO Bookings (UserId, RoomId, StudySessionId, StartTime, EndTime)
                SELECT UserId, RoomId, StudySessionId, StartTime, EndTime FROM Bookings LIMIT 1
                """));
            Assert.Equal(2067, duplicate.SqliteExtendedErrorCode); // SQLITE_CONSTRAINT_UNIQUE
        });

        using var cancelled = await owner.DeleteAsync(path);
        Assert.Equal(HttpStatusCode.NoContent, cancelled.StatusCode);
        await app.WithDatabaseAsync(async db =>
        {
            Assert.Equal(0, await db.Bookings.CountAsync());
            Assert.Equal(0, await db.StudySessions.CountAsync());
        });
    }

    [Fact]
    public async Task Other_students_and_admins_cannot_read_change_or_cancel_an_owned_booking()
    {
        await using var app = await ApiApplication.StartAsync();
        using var owner = await app.SignedInAsync();
        var booking = await CreateAsync(owner, Booking(app.RoomId));
        var path = $"/api/bookings/{booking.Id}";
        foreach (var email in new[] { ApiApplication.Student, ApiApplication.Admin })
        {
            using var other = await app.SignedInAsync(email);
            Assert.Empty((await other.GetFromJsonAsync<BookingSummary[]>("/api/bookings"))!);
            await ProblemAsync(await other.GetAsync(path), HttpStatusCode.NotFound, "not_found");
            await ProblemAsync(await other.PutAsJsonAsync(path, Booking(app.OtherRoomId)), HttpStatusCode.NotFound, "not_found");
            await ProblemAsync(await other.DeleteAsync(path), HttpStatusCode.NotFound, "not_found");
        }
        Assert.Equal(booking, await owner.GetFromJsonAsync<BookingSummary>(path));
    }

    [Fact]
    public async Task Conflict_on_create_or_update_leaves_existing_rows_unchanged()
    {
        await using var app = await ApiApplication.StartAsync();
        using var owner = await app.SignedInAsync();
        using var student = await app.SignedInAsync(ApiApplication.Student);
        var input = Booking(app.RoomId);
        await CreateAsync(owner, input);
        var adjacent = await CreateAsync(student, input with { TimeSlot = 2 });
        var path = $"/api/bookings/{adjacent.Id}";
        await ProblemAsync(await student.PostAsJsonAsync("/api/bookings", input), HttpStatusCode.Conflict, "booking_conflict");
        await ProblemAsync(await student.PutAsJsonAsync(path, input with { Topic = "Rejected" }), HttpStatusCode.Conflict, "booking_conflict");
        Assert.Equal(adjacent, await student.GetFromJsonAsync<BookingSummary>(path));
        await app.WithDatabaseAsync(async db =>
        {
            Assert.Equal(2, await db.Bookings.CountAsync());
            Assert.Equal(2, await db.StudySessions.CountAsync());
        });
    }

    [Fact]
    public async Task Model_binding_and_business_errors_both_return_400_without_a_write()
    {
        await using var app = await ApiApplication.StartAsync();
        using var owner = await app.SignedInAsync();
        var model = await ReadAsync<JsonElement>(await owner.PostAsJsonAsync("/api/bookings", new
        {
            roomId = app.RoomId, date = ApiApplication.BookingDate, timeSlot = "bad", subject = "Test", topic = "Test"
        }), HttpStatusCode.BadRequest);
        Assert.Contains(model.GetProperty("errors").EnumerateObject(),
            error => error.Name.EndsWith("timeSlot", StringComparison.OrdinalIgnoreCase));
        await ProblemAsync(await owner.PostAsJsonAsync("/api/bookings", Booking(app.RoomId) with { Date = new DateOnly(2000, 1, 1) }),
            HttpStatusCode.BadRequest, "booking_in_past");
        await app.WithDatabaseAsync(async db =>
        {
            Assert.Equal(0, await db.Bookings.CountAsync());
            Assert.Equal(0, await db.StudySessions.CountAsync());
        });
    }

    [Fact]
    public async Task Room_search_and_duplicate_checks_support_Norwegian_letters()
    {
        await using var app = await ApiApplication.StartAsync();
        using var admin = await app.SignedInAsync(ApiApplication.Admin);
        var room = new RoomInputDto { Name = "Øst", Capacity = 3, IsAvailable = true };
        var created = await ReadAsync<RoomDto>(await admin.PostAsJsonAsync("/api/rooms", room), HttpStatusCode.Created);
        var matches = await admin.GetFromJsonAsync<RoomDto[]>("/api/rooms/search?name=%C3%B8st");
        Assert.Equal(created.RoomId, Assert.Single(matches!).RoomId);
        await ProblemAsync(await admin.PostAsJsonAsync("/api/rooms", room with { Name = "øst" }),
            HttpStatusCode.Conflict, "room_name_taken");
    }

    [Fact]
    public async Task Search_combines_room_filters_pagination_and_availability()
    {
        await using var app = await ApiApplication.StartAsync();
        using var owner = await app.SignedInAsync();
        const string search = "/api/rooms/search?name=Test";
        Assert.Equal(app.RoomId, Assert.Single((await owner.GetFromJsonAsync<RoomDto[]>(search + "&pageSize=1&page=1"))!).RoomId);
        Assert.Equal(app.OtherRoomId, Assert.Single((await owner.GetFromJsonAsync<RoomDto[]>(search + "&pageSize=1&page=2"))!).RoomId);
        Assert.Equal(app.OtherRoomId, Assert.Single((await owner.GetFromJsonAsync<RoomDto[]>(search + "&floor=2&minCapacity=4"))!).RoomId);
        await CreateAsync(owner, Booking(app.RoomId));
        var date = search + $"&date={ApiApplication.BookingDate:yyyy-MM-dd}";
        Assert.Equal(app.OtherRoomId, Assert.Single((await owner.GetFromJsonAsync<RoomDto[]>(date + "&timeSlot=1"))!).RoomId);
        Assert.Equal(2, (await owner.GetFromJsonAsync<RoomDto[]>(date + "&timeSlot=2"))!.Length);
        await ProblemAsync(await owner.GetAsync(date), HttpStatusCode.BadRequest, "incomplete_slot");
    }

    [Fact]
    public async Task Room_search_rejects_slots_that_have_already_started()
    {
        await using var app = await ApiApplication.StartAsync();
        using var owner = await app.SignedInAsync();
        var pastDate = ApiApplication.BookingDate.AddDays(-2);
        var path = $"/api/rooms/search?date={pastDate:yyyy-MM-dd}&timeSlot=1";

        await ProblemAsync(await owner.GetAsync(path), HttpStatusCode.BadRequest, "booking_in_past");
    }

    [Fact]
    public async Task Competing_reservations_commit_only_one_booking_and_session()
    {
        await using var app = await ApiApplication.StartAsync();
        using var first = await app.SignedInAsync();
        using var second = await app.SignedInAsync(ApiApplication.Student);
        var input = Booking(app.RoomId);
        var responses = await Task.WhenAll(
            first.PostAsJsonAsync("/api/bookings", input), second.PostAsJsonAsync("/api/bookings", input));
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
            await ProblemAsync(Assert.Single(responses, response => response.StatusCode != HttpStatusCode.Created),
                HttpStatusCode.Conflict, "booking_conflict");
            await app.WithDatabaseAsync(async db =>
            {
                Assert.Equal(1, await db.Bookings.CountAsync());
                Assert.Equal(1, await db.StudySessions.CountAsync());
            });
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }
    }

    internal static BookingInputDto Booking(int roomId, int slot = 1, bool open = true, string topic = "Test topic") => new()
    {
        RoomId = roomId, Date = ApiApplication.BookingDate, TimeSlot = slot,
        Subject = "Test subject", Topic = topic, AllowParticipants = open
    };

    internal static async Task<BookingSummary> CreateAsync(HttpClient owner, BookingInputDto input) =>
        await ReadAsync<BookingSummary>(await owner.PostAsJsonAsync("/api/bookings", input), HttpStatusCode.Created);
}
