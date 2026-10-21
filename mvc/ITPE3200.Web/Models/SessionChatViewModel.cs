using ITPE3200.Core.Sessions;

namespace ITPE3200.Web.Models;

// This class is used to represent a session chat view model.
public sealed class SessionChatViewModel
{
    public StudySession Session { get; init; } = null!;

    public IReadOnlyList<SessionMessage> Messages { get; init; } = [];

    public IReadOnlyDictionary<string, string> SenderNames { get; init; } =
        new Dictionary<string, string>();
}
