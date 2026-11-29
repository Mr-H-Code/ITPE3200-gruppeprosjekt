using ITPE3200.Core.Sessions;

namespace ITPE3200.Infrastructure.Data;

public enum SessionMessageMutationStatus { Changed, NotFound, Failed }

public interface ISessionMessageRepository
{
    Task<IEnumerable<SessionMessage>?> GetBySession(int sessionId, string userId);
    Task<SessionMessage?> GetOwnedById(string userId, int id);
    Task<SessionMessageMutationStatus> CreateForMember(SessionMessage message);
    Task<SessionMessageMutationStatus> UpdateOwned(string userId, int id, string content);
    Task<SessionMessageMutationStatus> DeleteOwned(string userId, int id);
}