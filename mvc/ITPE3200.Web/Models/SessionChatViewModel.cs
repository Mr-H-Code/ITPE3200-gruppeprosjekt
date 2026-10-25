using ITPE3200.Core.Sessions;

namespace ITPE3200.Web.Models;

// This class is used to represent a session chat view model.
public sealed class SessionChatViewModel
{
    public StudySession Session { get; init; } = null!;

    public string UserId { get; init; } = string.Empty;

    public int MemberCount => 1 + Session.Participants.Count;

    public bool IsOwner => Session.CreatedByUserId == UserId;

    public IReadOnlyList<SessionMessage> Messages { get; init; } = [];

    public IReadOnlyDictionary<string, string> SenderNames { get; init; } =
        new Dictionary<string, string>();
}
