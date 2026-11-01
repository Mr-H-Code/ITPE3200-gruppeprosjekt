using System.Data;
using ITPE3200.Core.Sessions;
using ITPE3200.Core.Workflows;
using ITPE3200.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Infrastructure.Services;

public sealed class SessionService(ApplicationDbContext db, BookingClock clock)
{
    private IQueryable<StudySession> Related() => db.StudySessions.Include(s => s.Room).Include(s => s.Participants);
    private static bool Member(StudySession session, string userId) =>
        session.CreatedByUserId == userId || session.Participants.Any(p => p.UserId == userId);

    public async Task<IReadOnlyList<SessionSummary>> Browse(string userId, int page, int pageSize, CancellationToken ct)
    {
        var skip = StudyRoomPolicy.Skip(page, pageSize);
        var now = clock.Now;
        var sessions = await Related().AsNoTracking()
            .Where(s => s.EndTime > now && (s.AllowParticipants > 0 || s.CreatedByUserId == userId || s.Participants.Any(p => p.UserId == userId)))
            .OrderBy(s => s.StartTime).ThenBy(s => s.StudySessionId).Skip(skip).Take(pageSize).ToListAsync(ct);
        return sessions.Select(s => Summary(s, userId)).ToArray();
    }

    public async Task<SessionSummary> Join(string userId, int id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var session = await Related().SingleOrDefaultAsync(s => s.StudySessionId == id, ct) ?? throw StudyRoomPolicy.Missing();
        if (!Member(session, userId))
        {
            if (session.AllowParticipants <= 0 || session.EndTime <= clock.Now || !session.Room.IsAvailable)
                throw StudyRoomPolicy.Conflict("session_closed", "This session is not open for new participants.");
            if (1 + session.Participants.Count >= session.Room.Capacity)
                throw StudyRoomPolicy.Conflict("session_full", "This session is full.");
            session.Participants.Add(new SessionParticipant { UserId = userId, JoinedAt = clock.UtcNow });
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return Summary(session, userId);
    }

    public async Task Leave(string userId, int id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var session = await Related().SingleOrDefaultAsync(s => s.StudySessionId == id, ct) ?? throw StudyRoomPolicy.Missing();
        if (session.CreatedByUserId == userId)
            throw StudyRoomPolicy.Conflict("owner_cannot_leave", "The owner must cancel the booking instead of leaving.");
        var participant = session.Participants.SingleOrDefault(p => p.UserId == userId);
        if (participant is not null)
        {
            db.SessionParticipants.Remove(participant);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<ChatMessage>> Messages(string userId, int id, int afterId, int take, CancellationToken ct)
    {
        if (afterId < 0 || take is < 1 or > 100)
            throw StudyRoomPolicy.Invalid("invalid_cursor", "afterId must be nonnegative and take must be 1-100.");
        await RequireMembership(userId, id, ct);
        return await (from m in db.SessionMessages.AsNoTracking()
                      join user in db.Users.AsNoTracking() on m.UserId equals user.Id into senders
                      from sender in senders.DefaultIfEmpty()
                      where m.StudySessionId == id && m.SessionMessageId > afterId
                      orderby m.SessionMessageId
                      select new ChatMessage(m.SessionMessageId, m.Content, DateTime.SpecifyKind(m.CreatedAt, DateTimeKind.Utc),
                          sender == null ? "Unknown user" : sender.Email ?? "Unknown user"))
            .Take(take).ToListAsync(ct);
    }

    public async Task<ChatMessage> Send(string userId, int id, string content, CancellationToken ct)
    {
        content = StudyRoomPolicy.Text(content, 1000, "content");
        // Membership check and write share the lock with Leave/Delete.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await RequireMembership(userId, id, ct);
        var message = new SessionMessage { StudySessionId = id, UserId = userId, Content = content, CreatedAt = clock.UtcNow };
        db.SessionMessages.Add(message);
        await db.SaveChangesAsync(ct);
        var name = await db.Users.Where(u => u.Id == userId).Select(u => u.Email).SingleOrDefaultAsync(ct) ?? "Unknown user";
        await transaction.CommitAsync(ct);
        return new ChatMessage(message.SessionMessageId, content, message.CreatedAt, name);
    }

    private async Task RequireMembership(string userId, int id, CancellationToken ct)
    {
        if (!await db.StudySessions.AnyAsync(s => s.StudySessionId == id &&
            (s.CreatedByUserId == userId || s.Participants.Any(p => p.UserId == userId)), ct))
            throw StudyRoomPolicy.Missing();
    }

    private SessionSummary Summary(StudySession s, string userId) => new(s.StudySessionId, s.Title, s.Subject,
        new RoomSummary(s.RoomId, s.Room.Name, s.Room.Floor, s.Room.Capacity), DateOnly.FromDateTime(s.StartTime),
        (s.StartTime.Hour - 6) / 2, clock.TimeZoneId, 1 + s.Participants.Count, s.CreatedByUserId == userId,
        Member(s, userId), 1 + s.Participants.Count >= s.Room.Capacity, s.AllowParticipants > 0);
}
