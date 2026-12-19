using System.Collections.Generic;

namespace BookDB.Logic.Lookups;

/// <summary>A name that holds several people. <c>HasDetails</c>: the person has biographical details, which belong to no one fragment and go with the
/// person when the split is applied.</summary>
public sealed record SplitProposal(
    int PersonId,
    string CurrentDisplayName,
    IReadOnlyList<SplitFragment> Fragments,
    bool HasDetails = false);
