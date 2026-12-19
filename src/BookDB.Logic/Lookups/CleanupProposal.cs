namespace BookDB.Logic.Lookups;

public sealed record CleanupProposal(
    int PersonId,
    string CurrentDisplayName,
    string CurrentSortName,
    string ProposedDisplayName,
    string SuggestedSortName);
