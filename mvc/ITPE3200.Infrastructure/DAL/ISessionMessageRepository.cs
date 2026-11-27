using ITPE3200.Core.Sessions;

namespace ITPE3200.Infrastructure.Data;

public enum SessionMessageMutationStatus { Changed, NotFound, Failed }

public interface ISessionMessageRepository
{
    Task<IEnumerable<SessionMessage>?> GetAll();
    Task<IEnumerable<SessionMessage>?> GetBySession(int sessionId, string userId);
    Task<SessionMessage?> GetMessageById(int id);
    Task<SessionMessage?> GetOwnedById(string userId, int id);
    Task<SessionMessageMutationStatus> CreateForMember(SessionMessage message);
    Task<bool> Update(SessionMessage message);
    Task<bool> Delete(int id);
    Task<SessionMessageMutationStatus> UpdateOwned(string userId, int id, string content);
    Task<SessionMessageMutationStatus> DeleteOwned(string userId, int id);
}