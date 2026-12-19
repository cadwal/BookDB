namespace BookDB.Desktop.Messages;

/// <summary>
/// Sent when an entry was merged into another of its list, before <see cref="LookupsChangedMessage"/>, so a filter on
/// the merged-away entry moves to the one kept. <paramref name="FacetKey"/> is the list's filter group; some lists have none.
/// </summary>
public sealed record LookupMergedMessage(string FacetKey, int SourceId, int TargetId);
