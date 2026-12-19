using CommunityToolkit.Mvvm.Messaging.Messages;

namespace BookDB.Desktop.Messages;

/// <summary>
/// Sent when collections are added, renamed, deleted, merged or reordered in the Manage Lookups
/// window, or added in the import wizard, so the main-window collection selector can reload and preserve the current
/// selection, and the book list its <em>Move to Collection</em> menu.
/// After a merge it names the collection merged away and the one kept, so a selection of the first moves to the second.
/// </summary>
public sealed class CollectionsChangedMessage : ValueChangedMessage<bool>
{
    public CollectionsChangedMessage() : base(true) { }

    public CollectionsChangedMessage(int mergedSourceId, int mergedTargetId) : base(true) =>
        Merged = (mergedSourceId, mergedTargetId);

    public (int SourceId, int TargetId)? Merged { get; }

    /// <summary>A collection just added to import into: it is selected, so the books show once they are there.</summary>
    public int? AddedForImport { get; init; }
}
