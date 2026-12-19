using System.Collections.Generic;
using BookDB.Data;

namespace BookDB.Logic.Import;

/// <summary>
/// Bundles the 15 lookup caches used during a single import batch.
/// Populated by PreloadCachesAsync; consumed by BuildBookEntityAsync,
/// AddContributorsAsync, and AddCategoriesAsync. Names match ignoring case and composition, so a decomposed
/// name in the backup finds the row its composed twin was saved as.
/// </summary>
public sealed class ImportLookupCaches
{
    // FK lookups — 13 entity types
    public Dictionary<string, int> PublisherCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> SeriesCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> FormatCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> EditionCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> LanguageCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> ConditionCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> LocationCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> OwnerCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> StatusCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> SourceCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> PurchasePlaceCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> RatingCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> ReadingLevelCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);

    // Contributor and category caches — 2
    public Dictionary<string, int> PersonCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);
    public Dictionary<string, int> CategoryCache { get; } = new(TextNormalization.IgnoreCaseAndComposition);

    // Sentinel flag: PersonCache is populated lazily in AddContributorsAsync (not in PreloadCachesAsync)
    // because the People table may be large and is only needed when contributors are present.
    // Use this flag rather than Count == 0 to detect whether the bulk-load has already run.
    public bool PersonCacheLoaded { get; set; }

    private readonly List<(Dictionary<string, int> Cache, string Name)> _uncommitted = [];
    private readonly List<ImportMessage> _notes = [];

    /// <summary>Notes on the names found along the way, each once, for the run to report.</summary>
    public IReadOnlyList<ImportMessage> Notes => _notes;

    public void Note(ImportMessage note)
    {
        if (!_notes.Contains(note)) _notes.Add(note);
    }

    /// <summary>
    /// Adds a row written in the book's transaction, so the id goes with it if the transaction is rolled back: a later
    /// book given that id would fail on a row that is not there.
    /// </summary>
    public void AddUncommitted(Dictionary<string, int> cache, string name, int id)
    {
        cache[name] = id;
        _uncommitted.Add((cache, name));
    }

    public void KeepUncommitted() => _uncommitted.Clear();

    public void ForgetUncommitted()
    {
        foreach (var (cache, name) in _uncommitted)
            cache.Remove(name);
        _uncommitted.Clear();
    }
}
