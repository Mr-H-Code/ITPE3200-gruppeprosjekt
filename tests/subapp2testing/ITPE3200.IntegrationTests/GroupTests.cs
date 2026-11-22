using System.Net;
using System.Net.Http.Json;
using ITPE3200.Api.DTOs;
using ITPE3200.Core.Workflows;
using Microsoft.EntityFrameworkCore;
using Subapp2.Testing;
using static Subapp2.IntegrationTests.ApiChecks;
using static Subapp2.IntegrationTests.BookingTests;

namespace Subapp2.IntegrationTests;

public sealed class GroupTests
{
    [Fact]
    public async Task My_groups_lists_only_memberships_and_leaving_revokes_chat_access()
    {
        await using var app = await ApiApplication.StartAsync();
        using var owner = await app.SignedInAsync();
        using var student = await app.SignedInAsync(ApiApplication.Student);
        var closed = await CreateAsync(owner, Booking(app.RoomId, open: false));
        var open = await CreateAsync(owner, Booking(app.RoomId, slot: 2));
        const string mine = "/api/sessions/mine";
        Assert.Empty((await student.GetFromJsonAsync<SessionSummary[]>(mine))!);
        Assert.Contains((await owner.GetFromJsonAsync<SessionSummary[]>(mine))!, item => item.Id == closed.SessionId && item.IsOwner);
        Assert.Equal(open.SessionId, Assert.Single((await student.GetFromJsonAsync<SessionSummary[]>("/api/sessions"))!).Id);
        await ProblemAsync(await student.GetAsync($"/api/sessions/{closed.SessionId}"), HttpStatusCode.NotFound, "not_found");
        var path = $"/api/sessions/{open.SessionId}";
        await ProblemAsync(await student.GetAsync(path + "/messages"), HttpStatusCode.NotFound, "not_found");

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var joined = await ReadAsync<SessionSummary>(await student.PostAsync(path + "/participants", null));
            Assert.Equal(2, joined.MemberCount);
        }
        var membership = Assert.Single((await student.GetFromJsonAsync<SessionSummary[]>(mine))!);
        Assert.Equal(open.SessionId, membership.Id);
        Assert.True(membership.IsMember);
        Assert.False(membership.IsOwner);

        using var left = await student.DeleteAsync(path + "/participants/me");
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
        Assert.Empty((await student.GetFromJsonAsync<SessionSummary[]>(mine))!);
        await ProblemAsync(await student.GetAsync(path + "/messages"), HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Chat_cursor_and_write_permissions_follow_session_and_message_ownership()
    {
        await using var app = await ApiApplication.StartAsync();
        using var owner = await app.SignedInAsync();
        using var student = await app.SignedInAsync(ApiApplication.Student);
        var booking = await CreateAsync(owner, Booking(app.RoomId));
        var other = await CreateAsync(owner, Booking(app.RoomId, slot: 2));
        var session = $"/api/sessions/{booking.SessionId}";
        var chat = session + "/messages";
        await ProblemAsync(await student.PostAsJsonAsync(chat, new { content = "Before joining" }),
            HttpStatusCode.NotFound, "not_found");
        await ReadAsync<SessionSummary>(await student.PostAsync(session + "/participants", null));
        var first = await ReadAsync<SessionMessageSummary>(
            await owner.PostAsJsonAsync(chat, new { content = "First" }), HttpStatusCode.Created);
        var second = await ReadAsync<SessionMessageSummary>(
            await student.PostAsJsonAsync(chat, new { content = "Second" }), HttpStatusCode.Created);
        var page = Assert.Single((await student.GetFromJsonAsync<SessionMessageSummary[]>(chat + "?take=1"))!);
        Assert.Equal(first.Id, page.Id);
        Assert.False(page.IsMine);
        Assert.Equal(second.Id, Assert.Single((await student.GetFromJsonAsync<SessionMessageSummary[]>(
            chat + $"?afterId={first.Id}&take=1"))!).Id);

        await ProblemAsync(await student.PutAsJsonAsync($"{chat}/{first.Id}", new { content = "Denied" }),
            HttpStatusCode.NotFound, "not_found");
        await ProblemAsync(await student.DeleteAsync($"{chat}/{first.Id}"), HttpStatusCode.NotFound, "not_found");
        await ProblemAsync(await owner.GetAsync($"/api/sessions/{other.SessionId}/messages/{first.Id}"),
            HttpStatusCode.NotFound, "not_found");
        var edited = await ReadAsync<SessionMessageSummary>(
            await student.PutAsJsonAsync($"{chat}/{second.Id}", new { content = "  Updated  " }));
        Assert.Equal("Updated", edited.Content);
        using var deleted = await student.DeleteAsync($"{chat}/{second.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal("First", Assert.Single((await owner.GetFromJsonAsync<SessionMessageSummary[]>(chat))!).Content);
    }

    [Fact]
    public async Task Competing_joins_cannot_claim_the_same_last_seat()
    {
        await using var app = await ApiApplication.StartAsync();
        using var owner = await app.SignedInAsync();
        using var first = await app.SignedInAsync(ApiApplication.Student);
        using var second = await app.SignedInAsync(ApiApplication.Other);
        var booking = await CreateAsync(owner, Booking(app.RoomId));
        var path = $"/api/sessions/{booking.SessionId}/participants";
        var responses = await Task.WhenAll(first.PostAsync(path, null), second.PostAsync(path, null));
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
            await ProblemAsync(Assert.Single(responses, response => response.StatusCode != HttpStatusCode.OK),
                HttpStatusCode.Conflict, "session_full");
            await app.WithDatabaseAsync(async db => Assert.Equal(1, await db.SessionParticipants.CountAsync()));
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }
    }

    [Fact]
    public async Task Capacity_and_room_deletion_respect_active_groups_and_cancellation_cleans_the_graph()
    {
        await using var app = await ApiApplication.StartAsync();
        using var admin = await app.SignedInAsync(ApiApplication.Admin);
        using var owner = await app.SignedInAsync();
        using var student = await app.SignedInAsync(ApiApplication.Student);
        var input = new RoomInputDto { Name = "Managed test room", Capacity = 2, IsAvailable = true };
        var room = await ReadAsync<RoomDto>(await admin.PostAsJsonAsync("/api/rooms", input), HttpStatusCode.Created);
        var booking = await CreateAsync(owner, Booking(room.RoomId));
        var session = $"/api/sessions/{booking.SessionId}";
        await ReadAsync<SessionSummary>(await student.PostAsync(session + "/participants", null));
        await ReadAsync<SessionMessageSummary>(await student.PostAsJsonAsync(session + "/messages", new { content = "Temporary message" }),
            HttpStatusCode.Created);
        var path = $"/api/rooms/{room.RoomId}";
        await ProblemAsync(await admin.PutAsJsonAsync(path, input with { Capacity = 1 }),
            HttpStatusCode.Conflict, "room_too_small");
        Assert.Equal(2, (await admin.GetFromJsonAsync<RoomDto>(path))!.Capacity);
        await ProblemAsync(await admin.DeleteAsync(path), HttpStatusCode.Conflict, "room_in_use");
        using var cancelled = await owner.DeleteAsync($"/api/bookings/{booking.Id}");
        Assert.Equal(HttpStatusCode.NoContent, cancelled.StatusCode);
        Assert.Empty((await student.GetFromJsonAsync<SessionSummary[]>("/api/sessions/mine"))!);
        await app.WithDatabaseAsync(async db =>
        {
            Assert.Equal(0, await db.SessionParticipants.CountAsync());
            Assert.Equal(0, await db.SessionMessages.CountAsync());
        });
        using var deleted = await admin.DeleteAsync(path);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }
}
