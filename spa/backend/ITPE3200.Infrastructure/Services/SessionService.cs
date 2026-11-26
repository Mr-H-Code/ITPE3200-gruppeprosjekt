using System.Data;
using ITPE3200.Core.Sessions;
using ITPE3200.Core.Workflows;
using ITPE3200.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Infrastructure.Services;

public sealed class SessionService(ApplicationDbContext db, BookingClock clock) : ISessionService
{
    private IQueryable<StudySession> Related() => db.StudySessions.Include(s => s.Room).Include(s => s.Participants);
    private static bool Member(StudySession session, string userId) =>
        session.CreatedByUserId == userId || session.Participants.Any(p => p.UserId == userId);

    public async Task<IReadOnlyList<SessionSummary>> Search(
        string userId, SessionSearch filters, int page, int pageSize, CancellationToken ct)
    {
        var skip = StudyRoomPolicy.Skip(page, pageSize);
        if (filters.Subject?.Length > 100 || filters.RoomId is <= 0 ||
            filters.Floor is < 0 or > 100 || filters.MinFreeSeats is < 0 or > 1000 ||
            filters.From > filters.To)
            throw StudyRoomPolicy.Invalid("invalid_filter", "Check the subject, room, floor, date range and free seats.");

        var now = clock.Now;
        var query = Related().AsNoTracking().Where(s => s.EndTime > now && s.AllowParticipants > 0 && s.Room.IsAvailable);
        if (!string.IsNullOrWhiteSpace(filters.Subject))
        {
            var subject = filters.Subject.Trim().ToLower();
            query = query.Where(s => s.Subject.ToLower().Contains(subject));
        }
        if (filters.RoomId.HasValue) query = query.Where(s => s.RoomId == filters.RoomId.Value);
        if (filters.Floor.HasValue) query = query.Where(s => s.Room.Floor == filters.Floor.Value);
        if (filters.From.HasValue)
        {
            var from = filters.From.Value.ToDateTime(TimeOnly.MinValue);
            query = query.Where(s => s.StartTime >= from);
        }
        if (filters.To.HasValue)
        {
            var to = filters.To.Value.ToDateTime(TimeOnly.MaxValue);
            query = query.Where(s => s.StartTime <= to);
        }
        if (filters.MinFreeSeats.HasValue)
        {
            var seats = filters.MinFreeSeats.Value;
            query = query.Where(s => s.Room.Capacity - 1 - s.Participants.Count >= seats);
        }
        var sessions = await query.OrderBy(s => s.StartTime).ThenBy(s => s.StudySessionId)
            .Skip(skip).Take(pageSize).ToListAsync(ct);
        return sessions.Select(s => Summary(s, userId)).ToArray();
    }

    public async Task<SessionSummary> Get(string userId, int id, CancellationToken ct)
    {
        var session = await Related().AsNoTracking().SingleOrDefaultAsync(s => s.StudySessionId == id &&
            (s.AllowParticipants > 0 || s.CreatedByUserId == userId || s.Participants.Any(p => p.UserId == userId)), ct)
            ?? throw StudyRoomPolicy.Missing();
        return Summary(session, userId);
    }

    public async Task<IReadOnlyList<SessionSummary>> Mine(string userId, int page, int pageSize, CancellationToken ct)
    {
        var skip = StudyRoomPolicy.Skip(page, pageSize);
        var now = clock.Now;
        var sessions = await Related().AsNoTracking()
            .Where(s => s.CreatedByUserId == userId || s.Participants.Any(p => p.UserId == userId))
            .OrderByDescending(s => s.EndTime > now)
            .ThenBy(s => s.StartTime).ThenBy(s => s.StudySessionId)
            .Skip(skip).Take(pageSize).ToListAsync(ct);
        return sessions.Select(s => Summary(s, userId)).ToArray();
    }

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

    public async Task<IReadOnlyList<SessionMessageSummary>> ListMessages(
        string userId, int id, int afterId, int take, CancellationToken ct)
    {
        if (afterId < 0 || take is < 1 or > 100)
            throw StudyRoomPolicy.Invalid("invalid_cursor", "afterId must be nonnegative and take must be 1-100.");
        await RequireMembership(userId, id, ct);
        var messages = await MemberMessages(userId, id)
            .Where(m => m.SessionMessageId > afterId)
            .OrderBy(m => m.SessionMessageId).Take(take).ToListAsync(ct);
        var authorIds = messages.Select(m => m.UserId).Distinct().ToArray();
        var authors = await db.Users.AsNoTracking().Where(u => authorIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Email ?? "Unknown user", ct);
        return messages.Select(m => MessageSummary(m, userId,
            authors.GetValueOrDefault(m.UserId, "Unknown user"))).ToArray();
    }

    public async Task<SessionMessageSummary> GetMessage(string userId, int id, int messageId, CancellationToken ct)
    {
        await RequireMembership(userId, id, ct);
        var message = await MemberMessages(userId, id)
            .SingleOrDefaultAsync(m => m.SessionMessageId == messageId, ct)
            ?? throw StudyRoomPolicy.Missing();
        return await MessageSummary(message, userId, ct);
    }

    public async Task<SessionMessageSummary> CreateMessage(
        string userId, int id, string content, CancellationToken ct)
    {
        var message = await Send(userId, id, content, ct);
        return new SessionMessageSummary(message.Id, message.Content,
            new DateTimeOffset(message.CreatedAtUtc, TimeSpan.Zero), message.SenderName, true);
    }

    public async Task<SessionMessageSummary> UpdateMessage(
        string userId, int id, int messageId, string content, CancellationToken ct)
    {
        content = StudyRoomPolicy.Text(content, 1000, "content");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await RequireMembership(userId, id, ct);
        var message = await OwnedMessage(userId, id, messageId, ct);
        message.Content = content;
        await db.SaveChangesAsync(ct);
        var result = await MessageSummary(message, userId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task DeleteMessage(string userId, int id, int messageId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await RequireMembership(userId, id, ct);
        db.SessionMessages.Remove(await OwnedMessage(userId, id, messageId, ct));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private IQueryable<SessionMessage> MemberMessages(string userId, int sessionId) =>
        db.SessionMessages.AsNoTracking().Where(m => m.StudySessionId == sessionId &&
            (m.StudySession.CreatedByUserId == userId ||
             m.StudySession.Participants.Any(p => p.UserId == userId)));

    private async Task<SessionMessage> OwnedMessage(string userId, int id, int messageId, CancellationToken ct) =>
        await db.SessionMessages.SingleOrDefaultAsync(m =>
            m.SessionMessageId == messageId && m.StudySessionId == id && m.UserId == userId, ct)
        ?? throw StudyRoomPolicy.Missing();

    private async Task<SessionMessageSummary> MessageSummary(SessionMessage message, string userId, CancellationToken ct)
    {
        var author = await db.Users.Where(u => u.Id == message.UserId).Select(u => u.Email)
            .SingleOrDefaultAsync(ct) ?? "Unknown user";
        return MessageSummary(message, userId, author);
    }

    private static SessionMessageSummary MessageSummary(SessionMessage message, string userId, string author) =>
        new(message.SessionMessageId, message.Content,
            new DateTimeOffset(DateTime.SpecifyKind(message.CreatedAt, DateTimeKind.Utc)),
            author, message.UserId == userId);

    private SessionSummary Summary(StudySession s, string userId) => new(s.StudySessionId, s.Title, s.Subject,
        new RoomSummary(s.RoomId, s.Room.Name, s.Room.Floor, s.Room.Capacity), DateOnly.FromDateTime(s.StartTime),
        (s.StartTime.Hour - 6) / 2, clock.TimeZoneId, 1 + s.Participants.Count, s.CreatedByUserId == userId,
        Member(s, userId), 1 + s.Participants.Count >= s.Room.Capacity, s.AllowParticipants > 0);
}
