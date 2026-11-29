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
    public async Task Editing_the_topic_preserves_identity_and_does_not_conflict_with_its_own_interval()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var created = await BookAsync(client);
        var id = await BookingIdAsync(factory);
        using var noToken = await client.PostAsync($"/StudyRooms/Edit/{id}", new FormUrlEncodedContent(Fields()));
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        using var invalid = await EditAsync(client, id, overrides: new() { ["Topic"] = "" });
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        AssertValidationError(await invalid.Content.ReadAsStringAsync(), "Topic", null);
        await AssertOriginalBookingAsync(factory, id);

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

    [Fact]
    public async Task Update_preserves_ids_updates_both_rows_and_frees_the_old_interval()
    {
        const int roomId = 2;
        const int slot = 2;
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var created = await BookAsync(client);
        var id = await BookingIdAsync(factory);
        int sessionId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            sessionId = (await db.Bookings.SingleAsync()).StudySessionId;
            (await db.Rooms.SingleAsync(room => room.RoomId == roomId)).Capacity = 1;
            await db.SaveChangesAsync();
        }
        var date = FutureDate.AddDays(1);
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

    [Fact]
    public async Task Conflicting_update_leaves_the_original_booking_and_session_unchanged()
    {
        const int targetRoom = 1;
        const int targetSlot = 2;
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
    [InlineData(2, 2, false)]
    [InlineData(3, 2, true)]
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

    [Fact]
    public async Task Concurrent_updates_cannot_move_two_bookings_into_the_same_interval()
    {
        using var file = new TempDatabase();
        var writes = new ConcurrentWrites();
        await using var factory = new SecurityWebApplicationFactory(file.Path, interceptor: writes);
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
        writes.Arm();
        var responses = await Task.WhenAll(
            Task.Run(() => first.PostAsync($"/StudyRooms/Edit/{firstId}", new FormUrlEncodedContent(firstFields))),
            Task.Run(() => second.PostAsync($"/StudyRooms/Edit/{secondId}", new FormUrlEncodedContent(secondFields))));
        try
        {
            Assert.True(writes.BothArrived);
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

    private static Task<HttpResponseMessage> EditAsync(HttpClient client, int id, int roomId = 1, int slot = 1,
        Dictionary<string, string>? overrides = null) =>
        SubmitBookingAsync(client, $"/StudyRooms/Edit/{id}", roomId, slot, overrides);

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
