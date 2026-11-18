using ITPE3200.Core.Workflows;

namespace ITPE3200.Infrastructure.Services;

public interface ISessionService
{
    Task<IReadOnlyList<SessionSummary>> Search(string userId, SessionSearch filters, int page, int pageSize, CancellationToken ct);
    Task<IReadOnlyList<SessionSummary>> Mine(string userId, int page, int pageSize, CancellationToken ct);
    Task<SessionSummary> Get(string userId, int id, CancellationToken ct);
    Task<SessionSummary> Join(string userId, int id, CancellationToken ct);
    Task Leave(string userId, int id, CancellationToken ct);
    Task<IReadOnlyList<SessionMessageSummary>> ListMessages(string userId, int id, int afterId, int take, CancellationToken ct);
    Task<SessionMessageSummary> GetMessage(string userId, int id, int messageId, CancellationToken ct);
    Task<SessionMessageSummary> CreateMessage(string userId, int id, string content, CancellationToken ct);
    Task<SessionMessageSummary> UpdateMessage(string userId, int id, int messageId, string content, CancellationToken ct);
    Task DeleteMessage(string userId, int id, int messageId, CancellationToken ct);
}
