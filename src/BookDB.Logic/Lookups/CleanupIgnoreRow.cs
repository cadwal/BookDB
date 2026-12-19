using System;

namespace BookDB.Logic.Lookups;

/// <summary>An ignored person-name cleanup proposal, joined with the person's current display name for the UI.</summary>
public sealed record CleanupIgnoreRow(
    int IgnoreId,
    int PersonId,
    string PersonDisplayName,
    string Kind,
    string ProposedContent,
    DateTime CreatedAt);
