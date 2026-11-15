using ITPE3200.Core.Bookings;

namespace ITPE3200.Infrastructure.Data;

public enum BookingSaveStatus { Saved, NotFound, InThePast, RoomUnavailable, Conflict, RoomTooSmall, Failed }

public sealed record BookingSaveResult(BookingSaveStatus Status, Booking? Booking = null);

public enum BookingDeleteStatus { Deleted, NotFound, Failed }

public interface IBookingRepository
{
    Task<IEnumerable<Booking>?> GetAll();
    Task<IEnumerable<Booking>?> GetByUser(string userId);
    Task<Booking?> GetBookingById(int id);
    Task<Booking?> GetOwnedById(string userId, int id);
    Task<bool> Create(Booking booking);
    Task<bool> Update(Booking booking);
    Task<bool> Delete(int id);

    // Business rules (future start, enabled room, capacity on edit, no overlap) run in one transaction.
    Task<BookingSaveResult> SaveOwned(Booking booking, string userId, int? id);
    Task<BookingDeleteStatus> DeleteOwned(string userId, int id);
}