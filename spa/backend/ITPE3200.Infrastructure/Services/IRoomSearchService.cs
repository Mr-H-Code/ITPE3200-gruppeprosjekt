using ITPE3200.Core.Workflows;

namespace ITPE3200.Infrastructure.Services;

public interface IRoomSearchService
{
    Task<IReadOnlyList<RoomSummary>> Search(
        RoomSearch search, int page, int pageSize, CancellationToken cancellationToken);
}
