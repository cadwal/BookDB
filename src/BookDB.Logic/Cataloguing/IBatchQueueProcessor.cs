using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Models.Entities;

namespace BookDB.Logic.Cataloguing;

public interface IBatchQueueProcessor
{
    bool IsPaused { get; }
    Task<IReadOnlyList<BatchQueueItem>> ReloadPendingFromDatabaseAsync(CancellationToken ct = default);
    Task EnqueueAsync(IReadOnlyList<BatchQueueItem> items, bool priority = false);

    /// <summary>
    /// Says that the caller shows this item's outcome and runs its review itself, until the result is disposed: the
    /// run then neither names it among its failures nor counts it as waiting for review. Taken before the item is queued.
    /// </summary>
    IDisposable Attend(int itemId);
    bool IsAttended(int itemId);

    Task CancelBatchAsync();
    Task PauseAsync();
    void Resume();
    Task StopAsync(CancellationToken ct);
}
