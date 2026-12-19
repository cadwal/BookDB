namespace BookDB.Logic.Lookups;

/// <summary>The proposal kinds an ignore can dismiss; stored verbatim in <c>PersonCleanupIgnore.Kind</c>.</summary>
public static class CleanupIgnoreKind
{
    public const string Rename = "Rename";
    public const string Split = "Split";
    public const string Duplicate = "Duplicate";
}
