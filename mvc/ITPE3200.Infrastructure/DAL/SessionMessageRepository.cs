using ITPE3200.Core.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITPE3200.Infrastructure.Data;

public class SessionMessageRepository : ISessionMessageRepository
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<SessionMessageRepository> _logger;

    public SessionMessageRepository(ApplicationDbContext db, ILogger<SessionMessageRepository> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<IEnumerable<SessionMessage>?> GetBySession(int sessionId, string userId)
    {
        try
        {
            return await _db.SessionMessages.AsNoTracking()
                .Where(m => m.StudySessionId == sessionId &&
                    (m.StudySession.CreatedByUserId == userId ||
                     m.StudySession.Participants.Any(p => p.UserId == userId)))
                .OrderBy(m => m.CreatedAt)
                .ToListAsync();
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionMessageRepository] messages ToListAsync() failed when GetBySession() for StudySessionId {StudySessionId:0000}, error message: {e}", sessionId, e.Message);
            return null;
        }
    }

    public async Task<SessionMessage?> GetOwnedById(string userId, int id)
    {
        try
        {
            return await OwnedMessages(userId).AsNoTracking()
                .SingleOrDefaultAsync(message => message.SessionMessageId == id);
        }
        catch (Exception e)
        {
            _logger.LogError(e,
                "[SessionMessageRepository] owned message lookup failed for SessionMessageId {SessionMessageId:0000}.",
                id);
            return null;
        }
    }

    public async Task<SessionMessageMutationStatus> CreateForMember(SessionMessage message)
    {
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync();
            var member = await _db.StudySessions.AnyAsync(s => s.StudySessionId == message.StudySessionId &&
                (s.CreatedByUserId == message.UserId || s.Participants.Any(p => p.UserId == message.UserId)));
            if (!member)
                return SessionMessageMutationStatus.NotFound;

            _db.SessionMessages.Add(message);
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            return SessionMessageMutationStatus.Changed;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Could not save a message for session {SessionId}.", message.StudySessionId);
            return SessionMessageMutationStatus.Failed;
        }
    }

    public async Task<SessionMessageMutationStatus> UpdateOwned(
        string userId, int id, string content)
    {
        try
        {
            var affected = await OwnedMessages(userId)
                .Where(m => m.SessionMessageId == id)
                .ExecuteUpdateAsync(update => update.SetProperty(m => m.Content, content));
            return affected == 0 ? SessionMessageMutationStatus.NotFound : SessionMessageMutationStatus.Changed;
        }
        catch (Exception e)
        {
            _logger.LogError(e,
                "[SessionMessageRepository] owned message update failed for SessionMessageId {SessionMessageId:0000}.",
                id);
            _db.ChangeTracker.Clear();
            return SessionMessageMutationStatus.Failed;
        }
    }

    public async Task<SessionMessageMutationStatus> DeleteOwned(string userId, int id)
    {
        try
        {
            var affected = await OwnedMessages(userId)
                .Where(m => m.SessionMessageId == id)
                .ExecuteDeleteAsync();
            return affected == 0 ? SessionMessageMutationStatus.NotFound : SessionMessageMutationStatus.Changed;
        }
        catch (Exception e)
        {
            _logger.LogError(e,
                "[SessionMessageRepository] owned message deletion failed for SessionMessageId {SessionMessageId:0000}.",
                id);
            _db.ChangeTracker.Clear();
            return SessionMessageMutationStatus.Failed;
        }
    }

    private IQueryable<SessionMessage> OwnedMessages(string userId) =>
        _db.SessionMessages.Where(message =>
            message.UserId == userId &&
            (message.StudySession.CreatedByUserId == userId ||
             message.StudySession.Participants.Any(participant =>
                 participant.UserId == userId)));
}