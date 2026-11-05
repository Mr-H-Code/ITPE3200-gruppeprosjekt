using ITPE3200.Core.Workflows;

namespace ITPE3200.Infrastructure.Services;

public interface IBookingService
{
    Task<IReadOnlyList<BookingSummary>> Mine(string userId, int page, int pageSize, CancellationToken ct);
    Task<BookingSummary> Get(string userId, int id, CancellationToken ct);
    Task<BookingSummary> Save(string userId, int? id, BookingCommand command, CancellationToken ct);
    Task Delete(string userId, int id, CancellationToken ct);
}
