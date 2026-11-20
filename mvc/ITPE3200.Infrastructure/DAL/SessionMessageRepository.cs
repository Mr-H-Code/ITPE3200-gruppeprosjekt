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

    public async Task<IEnumerable<SessionMessage>?> GetAll()
    {
        try
        {
            return await _db.SessionMessages.AsNoTracking().OrderBy(m => m.CreatedAt).ToListAsync();
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionMessageRepository] messages ToListAsync() failed when GetAll(), error message: {e}", e.Message);
            return null;
        }
    }

    public async Task<IEnumerable<SessionMessage>?> GetBySession(int sessionId)
    {
        try
        {
            return await _db.SessionMessages.AsNoTracking()
                .Where(m => m.StudySessionId == sessionId)
                .OrderBy(m => m.CreatedAt)
                .ToListAsync();
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionMessageRepository] messages ToListAsync() failed when GetBySession() for StudySessionId {StudySessionId:0000}, error message: {e}", sessionId, e.Message);
            return null;
        }
    }

    public async Task<SessionMessage?> GetMessageById(int id)
    {
        try
        {
            return await _db.SessionMessages.FindAsync(id);
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionMessageRepository] message FindAsync(id) failed when GetMessageById for SessionMessageId {SessionMessageId:0000}, error message: {e}", id, e.Message);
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

    public async Task<bool> Create(SessionMessage message)
    {
        try
        {
            _db.SessionMessages.Add(message);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionMessageRepository] message creation failed for message {@message}, error message: {e}", message, e.Message);
            return false;
        }
    }

    public async Task<bool> Update(SessionMessage message)
    {
        try
        {
            _db.SessionMessages.Update(message);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionMessageRepository] message update failed for SessionMessageId {SessionMessageId:0000}, error message: {e}", message.SessionMessageId, e.Message);
            return false;
        }
    }

    public async Task<bool> Delete(int id)
    {
        try
        {
            var message = await _db.SessionMessages.FindAsync(id);
            if (message == null)
            {
                _logger.LogError("[SessionMessageRepository] message not found for the SessionMessageId {SessionMessageId:0000}", id);
                return false;
            }

            _db.SessionMessages.Remove(message);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionMessageRepository] message deletion failed for the SessionMessageId {SessionMessageId:0000}, error message: {e}", id, e.Message);
            return false;
        }
    }

    public async Task<SessionMessageMutationStatus> UpdateOwned(
        string userId, int id, string content)
    {
        try
        {
            var message = await OwnedMessages(userId)
                .SingleOrDefaultAsync(item => item.SessionMessageId == id);
            if (message is null)
                return SessionMessageMutationStatus.NotFound;

            message.Content = content;
            await _db.SaveChangesAsync();
            return SessionMessageMutationStatus.Changed;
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
            var message = await OwnedMessages(userId)
                .SingleOrDefaultAsync(item => item.SessionMessageId == id);
            if (message is null)
                return SessionMessageMutationStatus.NotFound;

            _db.SessionMessages.Remove(message);
            await _db.SaveChangesAsync();
            return SessionMessageMutationStatus.Changed;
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