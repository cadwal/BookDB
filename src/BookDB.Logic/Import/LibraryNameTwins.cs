using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.DbContexts;
using Microsoft.EntityFrameworkCore;

namespace BookDB.Logic.Import;

/// <summary>
/// The backup's names that the database files under a name of the library's lists differing by more than letter case,
/// as MySQL's and MariaDB's collation takes a name with and without its accents, or its trailing space, as one. Such
/// a name cannot be added beside the library's, so the import uses the library's and says so.
/// </summary>
internal static class LibraryNameTwins
{
    private const int QueryChunkSize = 500;

    /// <summary>The note for a backup name filed under the library's, or null when the two differ only by case.</summary>
    public static ImportMessage? Note(string backupName, string libraryName) =>
        TextNormalization.IgnoreCaseAndComposition.Equals(backupName, libraryName)
            ? null
            : new ImportMessage(ImportMessageKind.FiledUnderLibraryName, Value: backupName, LibraryValue: libraryName);

    /// <summary>
    /// What the import will note for the names it adds to the library's lists: those of the books it adds, and the
    /// list fields it fills in. Each pair is named once.
    /// </summary>
    public static async Task<List<ImportMessage>> FindAsync(
        BookDbContext db, IReadOnlyList<ParsedBook> newBooks, IReadOnlyList<ImportFill> fills, CancellationToken cancellationToken)
    {
        (ImportFillField Field, IQueryable<string> Names, Func<ParsedBook, string?> Name)[] lists =
        [
            (ImportFillField.Publisher, db.Publishers.Select(row => row.Name), book => book.PublisherName),
            (ImportFillField.Series, db.Series.Select(row => row.Name), book => book.SeriesName),
            (ImportFillField.Format, db.Formats.Select(row => row.Name), book => book.FormatName),
            (ImportFillField.Edition, db.Editions.Select(row => row.Name), book => book.EditionName),
            (ImportFillField.Language, db.Languages.Select(row => row.Name), book => book.LanguageName),
            (ImportFillField.Rating, db.Ratings.Select(row => row.Name), book => book.RatingName),
            (ImportFillField.Condition, db.Conditions.Select(row => row.Name), book => book.ConditionName),
            (ImportFillField.CoverCondition, db.Conditions.Select(row => row.Name), book => book.CoverConditionName),
            (ImportFillField.Location, db.Locations.Select(row => row.Name), book => book.LocationName),
            (ImportFillField.Owner, db.Owners.Select(row => row.Name), book => book.OwnerName),
            (ImportFillField.Status, db.Statuses.Select(row => row.Name), book => book.StatusName),
            (ImportFillField.Source, db.Sources.Select(row => row.Name), book => book.SourceName),
            (ImportFillField.PurchasePlace, db.PurchasePlaces.Select(row => row.Name), book => book.PurchasePlaceName),
            (ImportFillField.ReadingLevel, db.ReadingLevels.Select(row => row.Name), book => book.ReadingLevelName),
        ];

        var notes = new List<ImportMessage>();
        foreach (var (field, names, name) in lists)
        {
            var backupNames = newBooks.Select(name)
                .Concat(fills.Where(fill => fill.Field == field).Select(fill => fill.Value as string))
                .Where(backupName => !string.IsNullOrWhiteSpace(backupName))
                .Select(backupName => backupName!)
                .Distinct(StringComparer.Ordinal)
                .Select(backupName => (Backup: backupName, Composed: TextNormalization.ToComposedForm(backupName)!))
                .ToList();

            // The names the library holds exactly need no note. Of the rest, asked in one query per chunk, the engine
            // finds none on SQLite and PostgreSQL; only where it pairs one with a library name are they asked one by
            // one, to learn which name it paired each with.
            var libraryNames = await LibraryNamesAsync(names, backupNames.Select(pair => pair.Composed), cancellationToken);
            var candidates = backupNames.Where(pair => !libraryNames.Contains(pair.Composed)).ToList();
            if (candidates.Count == 0
                || (await LibraryNamesAsync(names, candidates.Select(pair => pair.Composed), cancellationToken)).Count == 0)
                continue;

            foreach (var (backupName, composed) in candidates)
            {
                var libraryName = await names.FirstOrDefaultAsync(row => row == composed, cancellationToken);
                if (libraryName is not null && Note(backupName, libraryName) is { } note && !notes.Contains(note))
                    notes.Add(note);
            }
        }
        return notes;
    }

    /// <summary>The library's names the engine takes as equal to any of these, in one query per chunk.</summary>
    private static async Task<HashSet<string>> LibraryNamesAsync(
        IQueryable<string> names, IEnumerable<string> composedNames, CancellationToken cancellationToken)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chunk in composedNames.Distinct(StringComparer.Ordinal).Chunk(QueryChunkSize))
            found.UnionWith(await names.Where(row => chunk.Contains(row)).ToListAsync(cancellationToken));
        return found;
    }
}
