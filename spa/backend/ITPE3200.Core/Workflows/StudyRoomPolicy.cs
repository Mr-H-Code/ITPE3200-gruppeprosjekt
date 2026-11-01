using ITPE3200.Core.Bookings;

namespace ITPE3200.Core.Workflows;

public static class StudyRoomPolicy
{
    public static BusinessRuleException Invalid(string code, string message) => new(RuleFailure.InvalidInput, code, message);
    public static BusinessRuleException Missing() => new(RuleFailure.NotFound, "not_found", "The resource was not found.");
    public static BusinessRuleException Conflict(string code, string message) => new(RuleFailure.Conflict, code, message);

    public static (DateTime Start, DateTime End) Slot(BookingCommand command, DateTime now)
    {
        if (command.RoomId <= 0) throw Invalid("invalid_room", "Choose a room.");
        Text(command.Subject, 100, "subject");
        Text(command.Topic, 100, "topic");
        if (command.TimeSlot is < 1 or > 5) throw Invalid("invalid_slot", "Choose a slot from 1 to 5.");
        var slot = BookingRules.GetSlot(command.Date, command.TimeSlot);
        if (slot.Start <= now) throw Invalid("booking_in_past", "The booking must start in the future.");
        return slot;
    }

    public static string Text(string? value, int maximum, string field)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximum)
            throw Invalid("invalid_" + field, $"{field} is required and must contain at most {maximum} characters.");
        return value.Trim();
    }

    public static int Skip(int page, int pageSize)
    {
        if (page is < 1 or > 1000000 || pageSize is < 1 or > 100)
            throw Invalid("invalid_page", "Page must be 1-1000000 and pageSize must be 1-100.");
        return (page - 1) * pageSize;
    }

    public static void Capacity(int participantsExcludingOwner, int capacity)
    {
        if (1 + participantsExcludingOwner > capacity)
            throw Conflict("room_too_small", "The room cannot hold the owner and existing participants.");
    }
}
