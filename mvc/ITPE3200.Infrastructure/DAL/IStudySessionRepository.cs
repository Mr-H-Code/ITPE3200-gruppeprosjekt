using ITPE3200.Core.Sessions;

namespace ITPE3200.Infrastructure.Data;

public interface IStudySessionRepository
{
    Task<IEnumerable<StudySession>?> GetOpenUpcoming();
    Task<IEnumerable<StudySession>?> GetByUser(string userId);
    Task<StudySession?> GetForChat(int id, string userId);
}