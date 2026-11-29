using System.Data;
using ITPE3200.Core.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITPE3200.Infrastructure.Data;

public enum SessionJoinStatus { Joined, NotFound, Closed, AlreadyMember, Full, Failed }

public enum SessionLeaveStatus { Left, NotFound, Failed }

public class SessionParticipantRepository(
    ApplicationDbContext db,
    ILogger<SessionParticipantRepository> logger)
{
    public async Task<SessionJoinStatus> Join(int sessionId, string userId)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var session = await db.StudySessions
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

            db.SessionParticipants.Add(new SessionParticipant
            {
                StudySessionId = sessionId,
                UserId = userId
            });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return SessionJoinStatus.Joined;
        }
        catch (Exception e)
        {
            logger.LogError("[SessionParticipantRepository] Join failed for StudySessionId {StudySessionId:0000}, error message: {e}", sessionId, e.Message);
            db.ChangeTracker.Clear();
            return SessionJoinStatus.Failed;
        }
    }

    public async Task<SessionLeaveStatus> Leave(int sessionId, string userId)
    {
        try
        {
            var participant = await db.SessionParticipants.SingleOrDefaultAsync(
                p => p.StudySessionId == sessionId && p.UserId == userId);
            if (participant == null)
                return SessionLeaveStatus.NotFound;

            db.SessionParticipants.Remove(participant);
            await db.SaveChangesAsync();
            return SessionLeaveStatus.Left;
        }
        catch (Exception e)
        {
            logger.LogError("[SessionParticipantRepository] Leave failed for StudySessionId {StudySessionId:0000}, error message: {e}", sessionId, e.Message);
            return SessionLeaveStatus.Failed;
        }
    }
}