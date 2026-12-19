using System.Collections.Generic;

namespace BookDB.Logic.Cataloguing;

/// <summary>
/// Sent by BatchQueueProcessor during and after batch ISBN processing.
/// </summary>
public sealed class BatchQueueProgressMessage
{
    public int Current { get; init; }
    public int Total { get; init; }
    public string? CurrentIsbn { get; init; }
    public bool IsRunning { get; init; }
    public BatchProgressStatus StatusCode { get; init; }
    /// <summary>Number of source results — used when StatusCode is ProcessingResults.</summary>
    public int ResultCount { get; init; }
    /// <summary>Items this run has routed to PendingReview so far, less those whose caller reviews them itself.</summary>
    public int ToReviewCount { get; init; }
    /// <summary>Items this run has marked Failed so far.</summary>
    public int FailedCount { get; init; }
    /// <summary>The queue items this run has marked Failed so far, in the order they failed, less those whose caller says so itself.</summary>
    public IReadOnlyList<int> FailedItemIds { get; init; } = [];
}
