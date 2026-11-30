using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ITPE3200.Core.Bookings;
using ITPE3200.Core.Rooms;
using ITPE3200.Core.Sessions;
using ITPE3200.Infrastructure.Data;
using ITPE3200.IntegrationTests.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Bookings;

public sealed partial class BookingMvpTests
{
    private const string Email = "owner@example.test";
    private const string Password = "a long booking test password";
    private static DateOnly FutureDate => DateOnly.FromDateTime(DateTime.Today.AddDays(7));

    [Fact]
    public async Task Restart_preserves_rooms_and_bookings_and_restores_only_missing_seed_rooms()
    {
        using var file = new TempDatabase();
        int bookingId;
        await using (var first = new SecurityWebApplicationFactory(file.Path))
        {
            using var client = await SignInAsync(first);
            using var response = await BookAsync(client);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            using var scope = first.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            bookingId = (await db.Bookings.SingleAsync()).BookingId;
            var existing = await db.Rooms.SingleAsync(room => room.Name == "A101");
            existing.Capacity = 99;
            existing.IsAvailable = false;
            db.Rooms.Remove(await db.Rooms.SingleAsync(room => room.Name == "A102"));
            db.Rooms.Add(new Room { Name = "Custom room", Floor = 5, Capacity = 15, IsAvailable = true });
            await db.SaveChangesAsync();
        }
        await using var restarted = new SecurityWebApplicationFactory(file.Path);
        using var visitor = CreateClient(restarted);
        using var login = await PostLoginAsync(visitor, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync($"/StudyRooms/Details/{bookingId}")).StatusCode);
        Assert.Contains("Custom room", await visitor.GetStringAsync("/dashboard"));
        using var restartedScope = restarted.Services.CreateScope();
        var restartedDb = restartedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(21, await restartedDb.Rooms.CountAsync());
        Assert.Equal(99, (await restartedDb.Rooms.SingleAsync(room => room.Name == "A101")).Capacity);
        Assert.False((await restartedDb.Rooms.SingleAsync(room => room.Name == "A101")).IsAvailable);
        Assert.Equal(1, await restartedDb.Rooms.CountAsync(room => room.Name == "A102"));
        Assert.Equal(1, await restartedDb.Bookings.CountAsync());
    }

    [Fact]
    public async Task Creating_the_same_booking_twice_persists_one_matching_booking_and_session()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var noToken = await client.PostAsync("/StudyRooms/Booking", new FormUrlEncodedContent(Fields()));
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        await AssertCountsAsync(factory, 0);
        using var response = await BookAsync(client, overrides: new()
        {
            ["UserId"] = "some-other-user", ["StudySessionId"] = "987",
            ["StartTime"] = "2000-01-01T08:00:00", ["EndTime"] = "2000-01-01T07:00:00"
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var booking = await db.Bookings.Include(booking => booking.StudySession).SingleAsync();
        var user = await db.Users.SingleAsync(user => user.Email == Email);
        Assert.Equal(user.Id, booking.UserId);
        Assert.Equal(user.Id, booking.StudySession.CreatedByUserId);
        var start = FutureDate.ToDateTime(new TimeOnly(8, 0));
        Assert.Equal(start, booking.StartTime);
        Assert.Equal(start.AddHours(2), booking.EndTime);
        Assert.Equal(booking.RoomId, booking.StudySession.RoomId);
        Assert.Equal(booking.StartTime, booking.StudySession.StartTime);
        Assert.Equal(booking.EndTime, booking.StudySession.EndTime);
        Assert.Equal(0, booking.StudySession.AllowParticipants);
        Assert.Equal("Exam preparation", booking.StudySession.Title);
        Assert.Equal("ITPE3200", booking.StudySession.Subject);
        var details = await client.GetStringAsync(response.Headers.Location!);
        Assert.Contains("A101", details);
        Assert.Contains(FutureDate.ToString("dddd d MMMM yyyy"), WebUtility.HtmlDecode(details));
        using var duplicate = await BookAsync(client);
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Contains("already booked", await duplicate.Content.ReadAsStringAsync());
        await AssertCountsAsync(factory, 1);
    }

    [Fact]
    public async Task My_groups_and_open_groups_filter_the_same_sessions_by_different_rules()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userId = (await db.Users.SingleAsync()).Id;
        foreach (var open in new[] { true, false })
        foreach (var ended in new[] { true, false })
        {
            var start = DateTime.Today.AddDays(ended ? -7 : 7);
            foreach (var membership in new[] { "owned", "joined", "unrelated" })
            {
                var group = new StudySession
                {
                    Title = $"{membership}-{open}-{ended}", Subject = "Test", RoomId = 1,
                    CreatedByUserId = membership == "owned" ? userId : "another-owner",
                    StartTime = start, EndTime = start.AddHours(2), AllowParticipants = open ? 1 : 0
                };
                if (membership == "joined")
                    group.Participants.Add(new SessionParticipant { UserId = userId });
                db.StudySessions.Add(group);
            }
        }
        await db.SaveChangesAsync();

        var mine = await client.GetStringAsync("/StudyRooms/MyGroups");
        var available = await client.GetStringAsync("/StudyRooms/Sessions");
        Assert.Contains(">Private<", mine);
        Assert.Contains(">Ended<", mine);
        Assert.Matches("""aria-current="page"[^>]*>My groups</a>""", mine);
        Assert.Matches("""aria-current="page"[^>]*>Open groups</a>""", available);
        foreach (var group in await db.StudySessions.ToListAsync())
        {
            Assert.Equal(!group.Title.StartsWith("unrelated"), mine.Contains(group.Title));
            Assert.Equal(group.AllowParticipants == 1 && group.EndTime > DateTime.Today, available.Contains(group.Title));
        }
    }

    [Fact]
    public async Task Two_requests_for_the_last_group_seat_admit_exactly_one_participant()
    {
        using var file = new TempDatabase();
        var writes = new ConcurrentWrites();
        await using var factory = new SecurityWebApplicationFactory(file.Path, interceptor: writes);
        using var owner = await SignInAsync(factory);
        using var created = await BookAsync(owner, overrides: new() { ["AllowParticipants"] = "true" });
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var session = await db.StudySessions.Include(s => s.Room).SingleAsync();
        session.Room.Capacity = 2;
        await db.SaveChangesAsync();

        using var first = await SignInAsync(factory, "first@example.test");
        using var second = await SignInAsync(factory, "second@example.test");
        var firstForm = JoinForm(await first.GetStringAsync("/StudyRooms/Sessions"));
        var secondForm = JoinForm(await second.GetStringAsync("/StudyRooms/Sessions"));
        var path = $"/StudyRooms/Join/{session.StudySessionId}";
        writes.Arm();
        var requests = await Task.WhenAll(first.PostAsync(path, firstForm), second.PostAsync(path, secondForm));
        using var firstResponse = requests[0];
        using var secondResponse = requests[1];
        Assert.True(writes.BothArrived);
        Assert.All(requests, response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
        Assert.Single(requests, response => response.Headers.Location?.OriginalString == $"/StudyRooms/Chat/{session.StudySessionId}");
        Assert.Single(requests, response => response.Headers.Location?.OriginalString == "/StudyRooms/Sessions");
        Assert.Single(await db.SessionParticipants.Where(p => p.StudySessionId == session.StudySessionId).ToListAsync());

        static FormUrlEncodedContent JoinForm(string page) => new(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadAntiforgeryToken(page)
        });
    }

    [Fact]
    public async Task Student_can_create_read_update_and_delete_own_session_messages()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var owner = await SignInAsync(factory);
        using var other = await SignInAsync(factory, "other@example.test");

        int sessionId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ownerUser = await db.Users.SingleAsync(user => user.Email == Email);
            var otherUser = await db.Users.SingleAsync(user => user.Email == "other@example.test");
            var session = new StudySession
            {
                Title = "CRUD chat",
                Subject = "ITPE3200",
                RoomId = (await db.Rooms.FirstAsync()).RoomId,
                CreatedByUserId = ownerUser.Id,
                StartTime = DateTime.Now.AddDays(1),
                EndTime = DateTime.Now.AddDays(1).AddHours(2),
                AllowParticipants = 1,
                Participants =
                [
                    new SessionParticipant { UserId = otherUser.Id }
                ]
            };
            db.StudySessions.Add(session);
            await db.SaveChangesAsync();
            sessionId = session.StudySessionId;
        }

        var chat = await owner.GetStringAsync($"/StudyRooms/Chat/{sessionId}");
        using var created = await owner.PostAsync($"/StudyRooms/Chat/{sessionId}",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Content"] = "Original message",
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(chat)
            }));
        Assert.Equal($"/StudyRooms/Chat/{sessionId}", created.Headers.Location?.OriginalString);

        int messageId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var message = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .SessionMessages.SingleAsync();
            messageId = message.SessionMessageId;
            Assert.Equal("Original message", message.Content);
        }

        var listing = await owner.GetStringAsync($"/StudyRooms/Chat/{sessionId}");
        Assert.Contains("Original message", listing);
        Assert.Contains($"/StudyRooms/EditMessage/{messageId}", listing);
        Assert.Contains($"/StudyRooms/DeleteMessage/{messageId}", listing);

        var edit = await owner.GetStringAsync($"/StudyRooms/EditMessage/{messageId}");
        Assert.Contains("Original message", edit);
        using var updated = await owner.PostAsync($"/StudyRooms/EditMessage/{messageId}",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Content"] = "Updated message",
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(edit)
            }));
        Assert.Equal($"/StudyRooms/Chat/{sessionId}", updated.Headers.Location?.OriginalString);

        var otherChat = await other.GetStringAsync($"/StudyRooms/Chat/{sessionId}");
        Assert.DoesNotContain($"/StudyRooms/EditMessage/{messageId}", otherChat);
        using var deniedEditPage = await other.GetAsync($"/StudyRooms/EditMessage/{messageId}");
        Assert.Equal(HttpStatusCode.NotFound, deniedEditPage.StatusCode);
        using var deniedDeletePage = await other.GetAsync($"/StudyRooms/DeleteMessage/{messageId}");
        Assert.Equal(HttpStatusCode.NotFound, deniedDeletePage.StatusCode);
        using var deniedUpdate = await other.PostAsync($"/StudyRooms/EditMessage/{messageId}",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Content"] = "Forged update",
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(otherChat)
            }));
        Assert.Equal(HttpStatusCode.NotFound, deniedUpdate.StatusCode);
        using var deniedDelete = await other.PostAsync($"/StudyRooms/DeleteMessage/{messageId}",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(otherChat)
            }));
        Assert.Equal(HttpStatusCode.NotFound, deniedDelete.StatusCode);

        var delete = await owner.GetStringAsync($"/StudyRooms/DeleteMessage/{messageId}");
        Assert.Contains("Updated message", delete);
        using var deleted = await owner.PostAsync($"/StudyRooms/DeleteMessage/{messageId}",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(delete)
            }));
        Assert.Equal($"/StudyRooms/Chat/{sessionId}", deleted.Headers.Location?.OriginalString);

        await using (var scope = factory.Services.CreateAsyncScope())
            Assert.Empty(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .SessionMessages.ToListAsync());
    }

    [Theory]
    [InlineData("full", "This study session is full. Choose another group.")]
    [InlineData("private", "This study session is no longer open for participants. Choose another group.")]
    [InlineData("disabled", "This study session is no longer open for participants. Choose another group.")]
    [InlineData("ended", "This study session is no longer open for participants. Choose another group.")]
    public async Task Join_from_a_stale_group_list_returns_to_groups_with_a_one_time_warning(
        string state, string warning)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var owner = await SignInAsync(factory);
        using var created = await BookAsync(owner, overrides: new() { ["AllowParticipants"] = "true" });
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        using var visitor = await SignInAsync(factory, "joining@example.test");
        var listing = await visitor.GetStringAsync("/StudyRooms/Sessions");
        int sessionId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var session = await db.StudySessions.Include(session => session.Room).SingleAsync();
            sessionId = session.StudySessionId;
            if (state == "full")
                session.Room.Capacity = 1;
            else if (state == "disabled")
                session.Room.IsAvailable = false;
            else if (state == "private")
                session.AllowParticipants = 0;
            else
            {
                session.StartTime = DateTime.Now.AddHours(-2);
                session.EndTime = DateTime.Now.AddHours(-1);
            }
            await db.SaveChangesAsync();
        }

        using var response = await visitor.PostAsync($"/StudyRooms/Join/{sessionId}",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(listing)
            }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/StudyRooms/Sessions", response.Headers.Location!.OriginalString);
        var updatedListing = await visitor.GetStringAsync(response.Headers.Location);
        Assert.Contains(warning, updatedListing);
        Assert.Contains("role=\"alert\"", updatedListing);
        Assert.DoesNotContain(warning, await visitor.GetStringAsync("/StudyRooms/Sessions"));
        using var verifyScope = factory.Services.CreateScope();
        Assert.Empty(await verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .SessionParticipants.ToListAsync());
    }

    [Fact]
    public async Task Repeated_join_creates_one_membership_and_leaving_revokes_chat_access()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var owner = await SignInAsync(factory);
        using var created = await BookAsync(owner, overrides: new() { ["AllowParticipants"] = "true" });
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        using var visitor = await SignInAsync(factory, "joining@example.test");
        var listing = await visitor.GetStringAsync("/StudyRooms/Sessions");
        int sessionId;
        using (var scope = factory.Services.CreateScope())
            sessionId = (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .StudySessions.SingleAsync()).StudySessionId;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await visitor.PostAsync($"/StudyRooms/Join/{sessionId}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ReadAntiforgeryToken(listing)
                }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal($"/StudyRooms/Chat/{sessionId}", response.Headers.Location!.OriginalString);
            Assert.Contains("Exam preparation", await visitor.GetStringAsync(response.Headers.Location));
        }
        using var verifyScope = factory.Services.CreateScope();
        Assert.Single(await verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .SessionParticipants.ToListAsync());

        var chat = await visitor.GetStringAsync($"/StudyRooms/Chat/{sessionId}");
        using var left = await visitor.PostAsync($"/StudyRooms/Leave/{sessionId}", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = ReadAntiforgeryToken(chat) }));
        Assert.Equal(HttpStatusCode.Redirect, left.StatusCode);
        Assert.DoesNotContain("Exam preparation", await visitor.GetStringAsync("/StudyRooms/MyGroups"));
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/StudyRooms/Chat/{sessionId}")).StatusCode);
    }

    [Fact]
    public async Task Group_cards_show_full_dates_and_mark_only_sessions_that_are_ongoing()
    {
        const string path = "/StudyRooms/Sessions";
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        var now = DateTime.Now;
        var firstDate = DateTime.Today.AddDays(7).AddHours(8);
        StudySession Group(string title, DateTime start, DateTime end) => new()
        {
            Title = title,
            Subject = "ITPE3200",
            RoomId = 1,
            StartTime = start,
            EndTime = end,
            AllowParticipants = 1
        };
        var groups = new[]
        {
            Group("First week", firstDate, firstDate.AddHours(2)),
            Group("Second week", firstDate.AddDays(7), firstDate.AddDays(7).AddHours(2)),
            Group("Ongoing session", now.AddHours(-1), now.AddHours(1)),
            Group("Ended session", now.AddHours(-3), now.AddHours(-2))
        };
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await db.Users.SingleAsync(user => user.Email == Email);
            foreach (var group in groups)
                group.CreatedByUserId = user.Id;
            db.StudySessions.AddRange(groups);
            await db.SaveChangesAsync();
        }

        var html = WebUtility.HtmlDecode(await client.GetStringAsync(path));
        var cards = Regex.Split(html, "<div class=\"room\"").Skip(1).ToList();
        foreach (var group in groups.Where(group => group.EndTime > now))
        {
            var card = Assert.Single(cards, card => card.Contains(group.Title, StringComparison.Ordinal));
            Assert.Contains(group.StartTime.ToString("ddd d MMM yyyy"), card);
            Assert.Contains($"{group.StartTime:HH:mm}–{group.EndTime:HH:mm}", card);
            Assert.Equal(group.Title == "Ongoing session", card.Contains(">Ongoing<", StringComparison.Ordinal));
        }
        Assert.DoesNotContain("Ended session", html);
    }

    [Fact]
    // Also fixed so that booking details are not perceived as missing if the database is temporarily unavailable.
    public async Task Booking_details_distinguish_a_missing_booking_from_a_database_failure()
    {
        await using var factory = new SecurityWebApplicationFactory(environment: "Production");
        using var client = await SignInAsync(factory);
        const string path = "/StudyRooms/Details/1";
        using var missing = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.ExecuteSqlRawAsync("DROP TABLE Bookings");
        using var failed = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
    }

    [Fact]
    public async Task Group_lists_distinguish_an_empty_result_from_a_database_failure()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        const string openPath = "/StudyRooms/Sessions";
        const string minePath = "/StudyRooms/MyGroups";
        const string openEmpty = "No open study sessions yet.";
        const string mineEmpty = "You haven't created or joined";
        Assert.Contains(openEmpty, await client.GetStringAsync(openPath));
        Assert.Contains(mineEmpty, WebUtility.HtmlDecode(await client.GetStringAsync(minePath)));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.ExecuteSqlRawAsync("DROP TABLE SessionParticipants");

        await AssertUnavailableAsync(openPath, "Open study groups could not be loaded. Please try again shortly.");
        await AssertUnavailableAsync(minePath, "Your study groups could not be loaded. Please try again shortly.");

        async Task AssertUnavailableAsync(string path, string message)
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
            Assert.Contains(message, html);
            Assert.DoesNotContain(openEmpty, html);
            Assert.DoesNotContain(mineEmpty, html);
            Assert.DoesNotContain("SQLite", html);
            Assert.DoesNotContain("SessionParticipants", html);
        }
    }

    [Theory]
    [InlineData("RoomId", "999999", "Choose an enabled room that exists.")]
    [InlineData("Date", "not-a-date")]
    [InlineData("Date", "2000-01-01", "The booking must start in the future.")]
    public async Task Invalid_input_creates_no_booking_or_session(string field, string value, string? modelError = null)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var response = await BookAsync(client, overrides: new() { [field] = value });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertValidationError(await response.Content.ReadAsStringAsync(), field, modelError);
        await AssertCountsAsync(factory, 0);
    }

    private static void AssertValidationError(string html, string field, string? modelError)
    {
        if (modelError is not null)
        {
            Assert.Contains(modelError, html);
            return;
        }

        Assert.Matches(
            $"""<span\b(?=[^>]*\bdata-valmsg-for="{Regex.Escape(field)}")(?=[^>]*\bclass="[^"]*\bfield-validation-error\b)[^>]*>\s*\S""",
            html);
    }

    [Fact]
    public async Task Disabling_a_room_hides_it_and_rejects_creates_and_moves()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var created = await BookAsync(client);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var id = await BookingIdAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            (await db.Rooms.SingleAsync(room => room.Name == "A102")).IsAvailable = false;
            await db.SaveChangesAsync();
        }
        Assert.DoesNotContain("<b>A102</b>", await client.GetStringAsync("/dashboard"));
        Assert.DoesNotContain(">A102</option>", await client.GetStringAsync("/StudyRooms/Booking"));
        using var response = await BookAsync(client, roomId: 2);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("enabled room", await response.Content.ReadAsStringAsync());
        using var move = await EditAsync(client, id, roomId: 2);
        Assert.Equal(HttpStatusCode.OK, move.StatusCode);
        Assert.Contains("enabled room", await move.Content.ReadAsStringAsync());
        await AssertOriginalBookingAsync(factory, id);
        await AssertCountsAsync(factory, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Other_students_and_admins_cannot_read_edit_or_cancel_an_owned_booking(bool admin)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var owner = await SignInAsync(factory);
        using var created = await BookAsync(owner);
        int id;
        using (var scope = factory.Services.CreateScope())
            id = (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Bookings.SingleAsync()).BookingId;
        if (admin)
            await factory.CreateAdminAsync("other@example.test", Password);
        else
            await factory.CreateStudentAsync("other@example.test", Password);
        using var other = CreateClient(factory);
        using var login = await PostLoginAsync(other, "other@example.test", Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.DoesNotContain("Exam preparation", await other.GetStringAsync("/StudyRooms/MyBookings"));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/StudyRooms/Details/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/StudyRooms/Delete/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/StudyRooms/Edit/{id}")).StatusCode);
        var token = ReadAntiforgeryToken(await other.GetStringAsync("/StudyRooms/Booking"));
        var fields = Fields(roomId: 2);
        fields["__RequestVerificationToken"] = token;
        using var update = await other.PostAsync($"/StudyRooms/Edit/{id}", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        fields["Subject"] = "";
        using var invalidUpdate = await other.PostAsync($"/StudyRooms/Edit/{id}", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.NotFound, invalidUpdate.StatusCode);
        using var deletion = await other.PostAsync($"/StudyRooms/Delete/{id}", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.NotFound, deletion.StatusCode);
        await AssertOriginalBookingAsync(factory, id);
        await AssertCountsAsync(factory, 1);
    }

    [Fact]
    public async Task Cancellation_removes_the_group_invalidates_open_edit_forms_and_frees_the_slot()
    {
        const int participantCount = 2;
        await using var factory = new SecurityWebApplicationFactory();
        using var client = await SignInAsync(factory);
        using var created = await BookAsync(client);
        int id;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var booking = await db.Bookings.SingleAsync();
            id = booking.BookingId;
            db.SessionMessages.Add(new SessionMessage
            {
                StudySessionId = booking.StudySessionId, UserId = booking.UserId, Content = "Before cancellation"
            });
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
        var editForm = Fields();
        editForm["__RequestVerificationToken"] = ReadAntiforgeryToken(await client.GetStringAsync($"/StudyRooms/Edit/{id}"));
        var html = await client.GetStringAsync($"/StudyRooms/Delete/{id}");
        using var noToken = await client.PostAsync($"/StudyRooms/Delete/{id}", new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        Assert.Contains("Exam preparation", html);
        Assert.Contains("2 other students have joined and will lose their spot.", html);
        await AssertCountsAsync(factory, 1);
        using (var scope = factory.Services.CreateScope())
            Assert.Equal(participantCount, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .SessionParticipants.CountAsync());
        using var deleted = await client.PostAsync($"/StudyRooms/Delete/{id}", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = ReadAntiforgeryToken(html) }));
        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        await AssertCountsAsync(factory, 0);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Empty(await db.SessionParticipants.ToListAsync());
            Assert.Empty(await db.SessionMessages.ToListAsync());
        }
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/StudyRooms/Details/{id}")).StatusCode);
        using var stale = await client.PostAsync($"/StudyRooms/Edit/{id}", new FormUrlEncodedContent(editForm));
        Assert.Equal(HttpStatusCode.NotFound, stale.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/StudyRooms/Edit/{id}")).StatusCode);
        await AssertCountsAsync(factory, 0);
        using var replacement = await BookAsync(client);
        Assert.Equal(HttpStatusCode.Redirect, replacement.StatusCode);
    }

    [Fact]
    public async Task Simultaneous_requests_on_independent_connections_create_only_one_booking()
    {
        using var file = new TempDatabase();
        var writes = new ConcurrentWrites();
        await using var factory = new SecurityWebApplicationFactory(file.Path, interceptor: writes);
        using var first = await SignInAsync(factory);
        using var second = await SignInAsync(factory, "second@example.test");
        var firstFields = Fields();
        var secondFields = Fields();
        firstFields["__RequestVerificationToken"] = ReadAntiforgeryToken(await first.GetStringAsync("/StudyRooms/Booking"));
        secondFields["__RequestVerificationToken"] = ReadAntiforgeryToken(await second.GetStringAsync("/StudyRooms/Booking"));
        writes.Arm();
        var responses = await Task.WhenAll(
            Task.Run(() => first.PostAsync("/StudyRooms/Booking", new FormUrlEncodedContent(firstFields))),
            Task.Run(() => second.PostAsync("/StudyRooms/Booking", new FormUrlEncodedContent(secondFields))));
        try
        {
            Assert.True(writes.BothArrived);
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Redirect);
            var rejected = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
            Assert.Contains("already booked", await rejected.Content.ReadAsStringAsync());
            await AssertCountsAsync(factory, 1);
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }
    }

    private static async Task<HttpClient> SignInAsync(SecurityWebApplicationFactory factory, string email = Email)
    {
        await factory.CreateStudentAsync(email, Password);
        var client = CreateClient(factory);
        using var response = await PostLoginAsync(client, email, Password);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return client;
    }

    private static Dictionary<string, string> Fields(int roomId = 1, int slot = 1) => new()
    {
        ["RoomId"] = roomId.ToString(CultureInfo.InvariantCulture),
        ["Subject"] = "ITPE3200",
        ["Topic"] = "Exam preparation",
        ["Date"] = FutureDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["TimeSlot"] = slot.ToString(CultureInfo.InvariantCulture)
    };

    private static Task<HttpResponseMessage> BookAsync(HttpClient client, int roomId = 1, int slot = 1,
        Dictionary<string, string>? overrides = null) =>
        SubmitBookingAsync(client, "/StudyRooms/Booking", roomId, slot, overrides);

    private static async Task<HttpResponseMessage> SubmitBookingAsync(HttpClient client, string path,
        int roomId, int slot, Dictionary<string, string>? overrides)
    {
        var fields = Fields(roomId, slot);
        if (overrides is not null)
            foreach (var (key, value) in overrides)
                fields[key] = value;
        fields["__RequestVerificationToken"] = ReadAntiforgeryToken(await client.GetStringAsync(path));
        return await client.PostAsync(path, new FormUrlEncodedContent(fields));
    }

    private static async Task AssertCountsAsync(SecurityWebApplicationFactory factory, int count)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(count, await db.Bookings.CountAsync());
        Assert.Equal(count, await db.StudySessions.CountAsync());
    }

    private sealed class TempDatabase : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"itpe3200-booking-{Guid.NewGuid():N}.db");
        public void Dispose()
        {
            foreach (var suffix in new[] { "", "-shm", "-wal" })
                File.Delete(Path + suffix);
        }
    }
}
