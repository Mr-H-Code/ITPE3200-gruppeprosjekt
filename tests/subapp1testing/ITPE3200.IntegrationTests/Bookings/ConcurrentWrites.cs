using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ITPE3200.IntegrationTests.Bookings;

// Release two independent requests just before SQLite takes their transaction locks.
internal sealed class ConcurrentWrites : DbTransactionInterceptor
{
    private readonly TaskCompletionSource _bothReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _remaining;

    internal void Arm() => Volatile.Write(ref _remaining, 2);
    internal bool BothArrived => _bothReady.Task.IsCompletedSuccessfully;

    public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
        DbConnection connection, TransactionStartingEventData eventData,
        InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _remaining) > 0)
        {
            if (Interlocked.Decrement(ref _remaining) == 0)
                _bothReady.TrySetResult();
            await _bothReady.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        }
        return result;
    }
}
