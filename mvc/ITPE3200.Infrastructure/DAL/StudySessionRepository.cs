using ITPE3200.Core.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITPE3200.Infrastructure.Data;

public class StudySessionRepository : IStudySessionRepository
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<StudySessionRepository> _logger;

    public StudySessionRepository(ApplicationDbContext db, ILogger<StudySessionRepository> logger)
    {
        _db = db;
        _logger = logger;
    }

    private IQueryable<StudySession> WithRelations() =>
        _db.StudySessions.Include(s => s.Room).Include(s => s.Participants);

    public async Task<IEnumerable<StudySession>?> GetAll()
    {
        try
        {
            return await WithRelations().AsNoTracking().OrderBy(s => s.StartTime).ToListAsync();
        }
        catch (Exception e)
        {
            _logger.LogError("[StudySessionRepository] sessions ToListAsync() failed when GetAll(), error message: {e}", e.Message);
            return null;
        }
    }

    public async Task<IEnumerable<StudySession>?> GetOpenUpcoming()
    {
        try
        {
            return await WithRelations().AsNoTracking()
                .Where(s => s.AllowParticipants > 0 && s.Room.IsAvailable && s.EndTime > DateTime.Now)
                .OrderBy(s => s.StartTime)
                .ToListAsync();
        }
        catch (Exception e)
        {
            _logger.LogError("[StudySessionRepository] sessions ToListAsync() failed when GetOpenUpcoming(), error message: {e}", e.Message);
            return null;
        }
    }

    public async Task<IEnumerable<StudySession>?> GetByUser(string userId)
    {
        try
        {
            return await WithRelations().AsNoTracking()
                .Where(s => s.CreatedByUserId == userId || s.Participants.Any(p => p.UserId == userId))
                .OrderBy(s => s.StartTime)
                .ToListAsync();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "[StudySessionRepository] GetByUser failed.");
            return null;
        }
    }

    public async Task<StudySession?> GetSessionById(int id)
    {
        try
        {
            return await WithRelations().SingleOrDefaultAsync(s => s.StudySessionId == id);
        }
        catch (Exception e)
        {
            _logger.LogError("[StudySessionRepository] session lookup failed when GetSessionById for StudySessionId {StudySessionId:0000}, error message: {e}", id, e.Message);
            return null;
        }
    }

    // Only the creator or a participant may open the session chat.
    public async Task<StudySession?> GetForChat(int id, string userId)
    {
        try
        {
            return await WithRelations().SingleOrDefaultAsync(s => s.StudySessionId == id &&
                (s.CreatedByUserId == userId || s.Participants.Any(p => p.UserId == userId)));
        }
        catch (Exception e)
        {
            _logger.LogError("[StudySessionRepository] session lookup failed when GetForChat for StudySessionId {StudySessionId:0000}, error message: {e}", id, e.Message);
            return null;
        }
    }

    public async Task<bool> Create(StudySession session)
    {
        try
        {
            _db.StudySessions.Add(session);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[StudySessionRepository] session creation failed for session {@session}, error message: {e}", session, e.Message);
            return false;
        }
    }

    public async Task<bool> Update(StudySession session)
    {
        try
        {
            _db.StudySessions.Update(session);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[StudySessionRepository] session update failed for StudySessionId {StudySessionId:0000}, error message: {e}", session.StudySessionId, e.Message);
            return false;
        }
    }

    public async Task<bool> Delete(int id)
    {
        try
        {
            var session = await _db.StudySessions.FindAsync(id);
            if (session == null)
            {
                _logger.LogError("[StudySessionRepository] session not found for the StudySessionId {StudySessionId:0000}", id);
                return false;
            }

            _db.StudySessions.Remove(session);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[StudySessionRepository] session deletion failed for the StudySessionId {StudySessionId:0000}, error message: {e}", id, e.Message);
            return false;
        }
    }
}