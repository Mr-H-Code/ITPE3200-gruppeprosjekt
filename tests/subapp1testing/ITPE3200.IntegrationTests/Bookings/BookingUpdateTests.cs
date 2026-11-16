using System.Net;
using ITPE3200.Core.Sessions;
using ITPE3200.Infrastructure.Data;
using ITPE3200.IntegrationTests.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Bookings;

public sealed partial class BookingMvpTests
{
    [Fact]
    public async Task Edit_form_prefills_values_and_unchanged_interval_does_not_conflict_with_itself()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var created = await BookAsync(client);
        var id = await BookingIdAsync(factory);
        var listing = await client.GetStringAsync("/StudyRooms/MyBookings");
        Assert.Contains($"/StudyRooms/Edit/{id}", listing);
        var html = await client.GetStringAsync($"/StudyRooms/Edit/{id}");
        Assert.Contains("Edit booking", html);
        Assert.Contains("Exam preparation", html);
        Assert.Contains("ITPE3200", html);
        Assert.Contains(FutureDate.ToString("yyyy-MM-dd"), html);
        Assert.Contains("selected=\"selected\" value=\"1\"", html);
        using var updated = await EditAsync(client, id, overrides: new()
        {
            ["Topic"] = "Updated topic", ["Subject"] = "Updated subject",
            ["BookingId"] = "999999", ["UserId"] = "another-user"
        });
        Assert.Equal(HttpStatusCode.Redirect, updated.StatusCode);
        var details = await client.GetStringAsync(updated.Headers.Location!);
        Assert.Contains("Updated topic", details);
        Assert.Contains("Updated subject", details);
        await AssertCountsAsync(factory, 1);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var booking = await db.Bookings.Include(booking => booking.StudySession).SingleAsync();
        Assert.Equal(id, booking.BookingId);
        Assert.Equal((await db.Users.SingleAsync()).Id, booking.UserId);
        Assert.Equal(booking.UserId, booking.StudySession.CreatedByUserId);
    }

    [Theory]
    [InlineData(2, 1, 0)] // Another room.
    [InlineData(1, 2, 0)] // Adjacent time slot.
    [InlineData(1, 1, 1)] // Another date.
    public async Task Update_preserves_ids_updates_both_rows_and_frees_the_old_interval(int roomId, int slot, int dateOffset)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var created = await BookAsync(client);
        var id = await BookingIdAsync(factory);
        int sessionId;
        using (var scope = factory.Services.CreateScope())
            sessionId = (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Bookings.SingleAsync()).StudySessionId;
        var date = FutureDate.AddDays(dateOffset);
        using var updated = await EditAsync(client, id, roomId, slot,
            new() { ["Date"] = date.ToString("yyyy-MM-dd") });
        Assert.Equal(HttpStatusCode.Redirect, updated.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var booking = await db.Bookings.Include(booking => booking.StudySession).SingleAsync();
            Assert.Equal(id, booking.BookingId);
            Assert.Equal(sessionId, booking.StudySessionId);
            Assert.Equal(roomId, booking.RoomId);
            Assert.Equal(roomId, booking.StudySession.RoomId);
            Assert.Equal(date.ToDateTime(new TimeOnly(6 + 2 * slot, 0)), booking.StartTime);
            Assert.Equal(booking.StartTime, booking.StudySession.StartTime);
            Assert.Equal(booking.StartTime.AddHours(2), booking.EndTime);
            Assert.Equal(booking.EndTime, booking.StudySession.EndTime);
        }
        using var freed = await BookAsync(client);
        Assert.Equal(HttpStatusCode.Redirect, freed.StatusCode);
        await AssertCountsAsync(factory, 2);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public async Task Conflicting_update_leaves_the_original_booking_and_session_unchanged(int targetRoom, int targetSlot)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var created = await BookAsync(client);
        var id = await BookingIdAsync(factory);
        using var occupied = await BookAsync(client, targetRoom, targetSlot);
        using var updated = await EditAsync(client, id, targetRoom, targetSlot,
            new() { ["Topic"] = "Rejected changes" });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var html = await updated.Content.ReadAsStringAsync();
        Assert.Contains("already booked", html);
        Assert.Contains("Rejected changes", html);
        Assert.Contains($"action=\"/StudyRooms/Edit/{id}\"", html);
        await AssertOriginalBookingAsync(factory, id);
        await AssertCountsAsync(factory, 2);
    }

    [Theory]
    [InlineData("Date", "2000-01-01", "The booking must start in the future.")]
    [InlineData("TimeSlot", "6")]
    [InlineData("RoomId", "999999", "Choose an enabled room that exists.")]
    [InlineData("Subject", "")]
    [InlineData("Topic", "")]
    public async Task Invalid_update_is_rejected_without_changing_the_saved_booking(string field, string value, string? modelError = null)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var created = await BookAsync(client);
        var id = await BookingIdAsync(factory);
        using var updated = await EditAsync(client, id, overrides: new() { [field] = value });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        AssertValidationError(await updated.Content.ReadAsStringAsync(), field, modelError);
        await AssertOriginalBookingAsync(factory, id);
    }

    [Fact]
    public async Task Moving_to_a_disabled_room_is_rejected()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var created = await BookAsync(client);
        var id = await BookingIdAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            (await db.Rooms.SingleAsync(room => room.RoomId == 2)).IsAvailable = false;
            await db.SaveChangesAsync();
        }
        using var updated = await EditAsync(client, id, roomId: 2);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Contains("enabled room", await updated.Content.ReadAsStringAsync());
        await AssertOriginalBookingAsync(factory, id);
    }

    [Theory]
    [InlineData(1, 1, false)]
    [InlineData(2, 2, false)]
    [InlineData(3, 2, true)]
    [InlineData(4, 2, true)]
    [InlineData(1, 0, true)]
    public async Task Moving_rooms_requires_capacity_for_the_owner_and_existing_participants(
        int capacity, int participantCount, bool allowed)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var created = await BookAsync(client);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var id = await BookingIdAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var booking = await db.Bookings.SingleAsync();
            (await db.Rooms.SingleAsync(room => room.RoomId == 2)).Capacity = capacity;
            for (var index = 0; index < participantCount; index++)
            {
                db.SessionParticipants.Add(new SessionParticipant
                {
                    StudySessionId = booking.StudySessionId,
                    UserId = $"participant-{index}"
                });
            }
            await db.SaveChangesAsync();
        }

        using var updated = await EditAsync(client, id, roomId: 2,
            overrides: new() { ["Topic"] = "Room change" });
        Assert.Equal(allowed ? HttpStatusCode.Redirect : HttpStatusCode.OK, updated.StatusCode);
        if (!allowed)
        {
            var html = await updated.Content.ReadAsStringAsync();
            Assert.Contains("Choose a room with enough seats for all group members, including you.", html);
            Assert.Contains("Room change", html);
            Assert.Contains($"action=\"/StudyRooms/Edit/{id}\"", html);
            await AssertOriginalBookingAsync(factory, id);
        }

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await verifyDb.Bookings.Include(booking => booking.StudySession).SingleAsync();
        Assert.Equal(allowed ? 2 : 1, saved.RoomId);
        Assert.Equal(saved.RoomId, saved.StudySession.RoomId);
        Assert.Equal(participantCount, await verifyDb.SessionParticipants
            .CountAsync(participant => participant.StudySessionId == saved.StudySessionId));
        if (allowed)
            Assert.Equal("Room change", saved.StudySession.Title);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Other_students_and_admins_cannot_edit_the_owners_booking(bool admin)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var owner = await SignInAsync(factory);
        using var created = await BookAsync(owner);
        var id = await BookingIdAsync(factory);
        if (admin)
            await factory.CreateAdminAsync("other@example.test", Password);
        else
            await factory.CreateStudentAsync("other@example.test", Password);
        using var other = CreateClient(factory);
        using var login = await PostLoginAsync(other, "other@example.test", Password);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/StudyRooms/Edit/{id}")).StatusCode);
        var fields = Fields(roomId: 2);
        fields["__RequestVerificationToken"] = ReadAntiforgeryToken(await other.GetStringAsync("/StudyRooms/Booking"));
        using var update = await other.PostAsync($"/StudyRooms/Edit/{id}", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        fields["Subject"] = "";
        using var invalidUpdate = await other.PostAsync($"/StudyRooms/Edit/{id}", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.NotFound, invalidUpdate.StatusCode);
        await AssertOriginalBookingAsync(factory, id);
    }

    [Fact]
    public async Task Update_requires_antiforgery_and_handles_deleted_bookings()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var created = await BookAsync(client);
        var id = await BookingIdAsync(factory);
        using var noToken = await client.PostAsync($"/StudyRooms/Edit/{id}", new FormUrlEncodedContent(Fields()));
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        await AssertOriginalBookingAsync(factory, id);
        var editHtml = await client.GetStringAsync($"/StudyRooms/Edit/{id}");
        var deletionHtml = await client.GetStringAsync($"/StudyRooms/Delete/{id}");
        using var deleted = await client.PostAsync($"/StudyRooms/Delete/{id}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadAntiforgeryToken(deletionHtml)
        }));
        var fields = Fields();
        fields["__RequestVerificationToken"] = ReadAntiforgeryToken(editHtml);
        using var stale = await client.PostAsync($"/StudyRooms/Edit/{id}", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.NotFound, stale.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/StudyRooms/Edit/{id}")).StatusCode);
        await AssertCountsAsync(factory, 0);
    }

    [Fact]
    public async Task Concurrent_updates_cannot_move_two_bookings_into_the_same_interval()
    {
        using var file = new TempDatabase();
        await using var factory = new SecurityWebApplicationFactory(file.Path);
        using var first = await SignInAsync(factory);
        using var second = await SignInAsync(factory, "second@example.test");
        using var firstCreated = await BookAsync(first, roomId: 1);
        using var secondCreated = await BookAsync(second, roomId: 2);
        int firstId, secondId;
        using (var scope = factory.Services.CreateScope())
        {
            var saved = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Bookings.OrderBy(booking => booking.BookingId).ToListAsync();
            firstId = saved[0].BookingId;
            secondId = saved[1].BookingId;
        }
        var firstFields = Fields(roomId: 3);
        var secondFields = Fields(roomId: 3);
        firstFields["__RequestVerificationToken"] = ReadAntiforgeryToken(await first.GetStringAsync($"/StudyRooms/Edit/{firstId}"));
        secondFields["__RequestVerificationToken"] = ReadAntiforgeryToken(await second.GetStringAsync($"/StudyRooms/Edit/{secondId}"));
        var responses = await Task.WhenAll(
            Task.Run(() => first.PostAsync($"/StudyRooms/Edit/{firstId}", new FormUrlEncodedContent(firstFields))),
            Task.Run(() => second.PostAsync($"/StudyRooms/Edit/{secondId}", new FormUrlEncodedContent(secondFields))));
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Redirect);
            Assert.Contains("already booked", await Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK).Content.ReadAsStringAsync());
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, await db.Bookings.CountAsync(booking => booking.RoomId == 3));
            foreach (var booking in await db.Bookings.Include(booking => booking.StudySession).ToListAsync())
            {
                Assert.Equal(booking.RoomId, booking.StudySession.RoomId);
                Assert.Equal(booking.StartTime, booking.StudySession.StartTime);
                Assert.Equal(booking.EndTime, booking.StudySession.EndTime);
            }
            await AssertCountsAsync(factory, 2);
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }
    }

    private static async Task<int> BookingIdAsync(SecurityWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Bookings.SingleAsync()).BookingId;
    }

    private static async Task<HttpResponseMessage> EditAsync(HttpClient client, int id, int roomId = 1, int slot = 1,
        Dictionary<string, string>? overrides = null)
    {
        var fields = Fields(roomId, slot);
        if (overrides is not null)
            foreach (var (key, value) in overrides)
                fields[key] = value;
        fields["__RequestVerificationToken"] = ReadAntiforgeryToken(await client.GetStringAsync($"/StudyRooms/Edit/{id}"));
        return await client.PostAsync($"/StudyRooms/Edit/{id}", new FormUrlEncodedContent(fields));
    }

    private static async Task AssertOriginalBookingAsync(SecurityWebApplicationFactory factory, int id)
    {
        using var scope = factory.Services.CreateScope();
        var booking = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Bookings
            .Include(booking => booking.StudySession).SingleAsync(booking => booking.BookingId == id);
        Assert.Equal(1, booking.RoomId);
        Assert.Equal(FutureDate.ToDateTime(new TimeOnly(8, 0)), booking.StartTime);
        Assert.Equal(booking.StartTime.AddHours(2), booking.EndTime);
        Assert.Equal("Exam preparation", booking.StudySession.Title);
        Assert.Equal("ITPE3200", booking.StudySession.Subject);
        Assert.Equal(booking.RoomId, booking.StudySession.RoomId);
        Assert.Equal(booking.StartTime, booking.StudySession.StartTime);
        Assert.Equal(booking.EndTime, booking.StudySession.EndTime);
    }
}
