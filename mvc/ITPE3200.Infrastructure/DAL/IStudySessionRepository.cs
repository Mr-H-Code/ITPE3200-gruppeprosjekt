using ITPE3200.Core.Sessions;

namespace ITPE3200.Infrastructure.Data;

public interface IStudySessionRepository
{
    Task<IEnumerable<StudySession>?> GetAll();
    Task<IEnumerable<StudySession>?> GetOpenUpcoming();
    Task<IEnumerable<StudySession>?> GetByUser(string userId);
    Task<StudySession?> GetSessionById(int id);
    Task<StudySession?> GetForChat(int id, string userId);
    Task<bool> Create(StudySession session);
    Task<bool> Update(StudySession session);
    Task<bool> Delete(int id);
}