using ITPE3200.Core.Bookings;
using ITPE3200.Core.Workflows;
using ITPE3200.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ITPE3200.Infrastructure.Services;

public sealed class RoomSearchService(ApplicationDbContext db, BookingClock clock) : IRoomSearchService
{
    public async Task<IReadOnlyList<RoomSummary>> Search(RoomSearch search, int page, int pageSize, CancellationToken ct)
    {
        var skip = StudyRoomPolicy.Skip(page, pageSize);
        if (search.Date.HasValue != search.TimeSlot.HasValue)
            throw StudyRoomPolicy.Invalid("incomplete_slot", "Supply both date and timeSlot, or neither.");
        if (search.MinCapacity is < 1 or > 1000 || search.Floor is < 0 or > 100 || search.Name?.Length > 100)
            throw StudyRoomPolicy.Invalid("invalid_filter", "Check the capacity, floor, and name filters.");
        var query = db.Rooms.AsNoTracking().Where(r => r.IsAvailable);
        if (search.MinCapacity.HasValue) query = query.Where(r => r.Capacity >= search.MinCapacity.Value);
        if (search.Floor.HasValue) query = query.Where(r => r.Floor == search.Floor.Value);
        if (!string.IsNullOrWhiteSpace(search.Name))
        {
            var name = ApplicationDbContext.FoldCase(search.Name.Trim());
            query = query.Where(r => ApplicationDbContext.FoldCase(r.Name).Contains(name));
        }
        if (search.Date is { } date && search.TimeSlot is { } slot)
        {
            if (slot is < 1 or > 5) throw StudyRoomPolicy.Invalid("invalid_slot", "Choose a slot from 1 to 5.");
            var (start, end) = BookingRules.GetSlot(date, slot);
            if (start <= clock.Now)
                throw StudyRoomPolicy.Invalid("booking_in_past", "The requested time slot must start in the future.");
            var occupied = db.Bookings.Where(b => b.StartTime < end && b.EndTime > start).Select(b => b.RoomId);
            query = query.Where(r => !occupied.Contains(r.RoomId));
        }
        return await query.OrderBy(r => r.Name).ThenBy(r => r.RoomId).Skip(skip).Take(pageSize)
            .Select(r => new RoomSummary(r.RoomId, r.Name, r.Floor, r.Capacity)).ToListAsync(ct);
    }
}
