using ITPE3200.Core.Sessions;

namespace ITPE3200.Infrastructure.Data;

public interface ISessionMessageRepository
{
    Task<IEnumerable<SessionMessage>?> GetAll();
    Task<IEnumerable<SessionMessage>?> GetBySession(int sessionId);
    Task<SessionMessage?> GetMessageById(int id);
    Task<bool> Create(SessionMessage message);
    Task<bool> Update(SessionMessage message);
    Task<bool> Delete(int id);
}