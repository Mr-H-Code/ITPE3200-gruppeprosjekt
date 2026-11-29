using ITPE3200.Core.Sessions;

namespace ITPE3200.Infrastructure.Data;

public enum SessionJoinStatus { Joined, NotFound, Closed, AlreadyMember, Full, Failed }

public enum SessionLeaveStatus { Left, NotFound, Failed }

public interface ISessionParticipantRepository
{

    // Capacity and double-join checks run in one transaction.
    Task<SessionJoinStatus> Join(int sessionId, string userId);
    Task<SessionLeaveStatus> Leave(int sessionId, string userId);
}