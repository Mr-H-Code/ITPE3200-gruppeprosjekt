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
}