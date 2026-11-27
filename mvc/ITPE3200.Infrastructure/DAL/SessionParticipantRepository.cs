using System.Data;
using ITPE3200.Core.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITPE3200.Infrastructure.Data;

public class SessionParticipantRepository : ISessionParticipantRepository
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<SessionParticipantRepository> _logger;

    public SessionParticipantRepository(ApplicationDbContext db, ILogger<SessionParticipantRepository> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<IEnumerable<SessionParticipant>?> GetAll()
    {
        try
        {
            return await _db.SessionParticipants.AsNoTracking().ToListAsync();
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionParticipantRepository] participants ToListAsync() failed when GetAll(), error message: {e}", e.Message);
            return null;
        }
    }

    public async Task<SessionParticipant?> GetParticipantById(int id)
    {
        try
        {
            return await _db.SessionParticipants.FindAsync(id);
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionParticipantRepository] participant FindAsync(id) failed when GetParticipantById for SessionParticipantId {SessionParticipantId:0000}, error message: {e}", id, e.Message);
            return null;
        }
    }

    public async Task<bool> Create(SessionParticipant participant)
    {
        try
        {
            _db.SessionParticipants.Add(participant);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionParticipantRepository] participant creation failed for participant {@participant}, error message: {e}", participant, e.Message);
            return false;
        }
    }

    public async Task<bool> Update(SessionParticipant participant)
    {
        try
        {
            _db.SessionParticipants.Update(participant);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionParticipantRepository] participant update failed for SessionParticipantId {SessionParticipantId:0000}, error message: {e}", participant.SessionParticipantId, e.Message);
            return false;
        }
    }

    public async Task<bool> Delete(int id)
    {
        try
        {
            var participant = await _db.SessionParticipants.FindAsync(id);
            if (participant == null)
            {
                _logger.LogError("[SessionParticipantRepository] participant not found for the SessionParticipantId {SessionParticipantId:0000}", id);
                return false;
            }

            _db.SessionParticipants.Remove(participant);
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionParticipantRepository] participant deletion failed for the SessionParticipantId {SessionParticipantId:0000}, error message: {e}", id, e.Message);
            return false;
        }
    }

    public async Task<SessionJoinStatus> Join(int sessionId, string userId)
    {
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var session = await _db.StudySessions
                .Include(s => s.Room)
                .Include(s => s.Participants)
                .SingleOrDefaultAsync(s => s.StudySessionId == sessionId);
            if (session == null)
                return SessionJoinStatus.NotFound;
            if (!session.Room.IsAvailable || session.AllowParticipants <= 0 || session.EndTime <= DateTime.Now)
                return SessionJoinStatus.Closed;
            if (session.CreatedByUserId == userId || session.Participants.Any(p => p.UserId == userId))
                return SessionJoinStatus.AlreadyMember;
            // The creator always occupies one place in the room.
            if (1 + session.Participants.Count >= session.Room.Capacity)
                return SessionJoinStatus.Full;

            _db.SessionParticipants.Add(new SessionParticipant
            {
                StudySessionId = sessionId,
                UserId = userId
            });
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            return SessionJoinStatus.Joined;
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionParticipantRepository] Join failed for StudySessionId {StudySessionId:0000}, error message: {e}", sessionId, e.Message);
            _db.ChangeTracker.Clear();
            return SessionJoinStatus.Failed;
        }
    }

    public async Task<SessionLeaveStatus> Leave(int sessionId, string userId)
    {
        try
        {
            var participant = await _db.SessionParticipants.SingleOrDefaultAsync(
                p => p.StudySessionId == sessionId && p.UserId == userId);
            if (participant == null)
                return SessionLeaveStatus.NotFound;

            _db.SessionParticipants.Remove(participant);
            await _db.SaveChangesAsync();
            return SessionLeaveStatus.Left;
        }
        catch (Exception e)
        {
            _logger.LogError("[SessionParticipantRepository] Leave failed for StudySessionId {StudySessionId:0000}, error message: {e}", sessionId, e.Message);
            return SessionLeaveStatus.Failed;
        }
    }
}