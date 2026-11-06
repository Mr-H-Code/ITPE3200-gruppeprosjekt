namespace ITPE3200.Core.Workflows;

public enum RuleFailure { InvalidInput, NotFound, Conflict }

// Business outcomes contain no HTTP dependencies. The API decides status codes.
public sealed class BusinessRuleException(RuleFailure failure, string code, string message) : Exception(message)
{
    public RuleFailure Failure { get; } = failure;
    public string Code { get; } = code;
}

public sealed record BookingCommand(int RoomId, DateOnly Date, int TimeSlot,
    string Subject, string Topic, bool AllowParticipants);
public sealed record RoomSearch(DateOnly? Date, int? TimeSlot, int? MinCapacity, int? Floor, string? Name);
public sealed record RoomSummary(int Id, string Name, int Floor, int Capacity);
public sealed record BookingSummary(int Id, int SessionId, RoomSummary Room, DateOnly Date,
    int TimeSlot, string TimeZone, string Subject, string Topic, bool AllowParticipants);
public sealed record SessionSummary(int Id, string Title, string Subject, RoomSummary Room,
    DateOnly Date, int TimeSlot, string TimeZone, int MemberCount, bool IsOwner,
    bool IsMember, bool IsFull, bool AllowParticipants);
public sealed record ChatMessage(int Id, string Content, DateTime CreatedAtUtc, string SenderName);
public sealed record SessionSearch(string? Subject, int? RoomId, int? Floor,
    DateOnly? From, DateOnly? To, int? MinFreeSeats);
public sealed record SessionMessageSummary(
    int Id, string Content, DateTimeOffset CreatedAtUtc, string SenderName, bool IsMine);
