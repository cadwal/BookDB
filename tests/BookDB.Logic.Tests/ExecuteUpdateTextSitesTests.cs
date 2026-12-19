using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Logic.Tests;

/// <summary>
/// <c>ExecuteUpdate</c> writes past <c>SaveChanges</c>, so the context's composing of text (NFC) never sees it.
/// Every call site is listed here with what it sets, and a new one fails this test until it is listed: one that
/// sets a string composes the value itself (<c>TextNormalization.ToComposedForm</c>), and a test of that method
/// reads a decomposed value back composed.
/// </summary>
public sealed partial class ExecuteUpdateTextSitesTests
{
    private enum Sets
    {
        NoText,
        ConstantText,
        ComposedText,
        // An ISO 4217 code the currency catalogue holds, three ASCII letters and so already composed, or null.
        CatalogueCode,
    }

    private static readonly (string File, string Method, Sets Sets)[] _sites =
    [
        ("BookDB.Logic/Books/BookImageService.cs", "ReorderBookImageAsync", Sets.NoText),
        ("BookDB.Logic/Books/BookImageService.cs", "ClearPrimaryAsync", Sets.NoText),
        ("BookDB.Logic/Books/BookImageService.cs", "KeepPrimaryOnAFrontCoverAsync", Sets.NoText),
        ("BookDB.Logic/Books/BookImageService.cs", "ReassignBookImageTypeAsync", Sets.NoText),
        // Generic over the value, but every caller passes a lookup id.
        ("BookDB.Logic/Books/BookService.cs", "BulkSetPropertyAsync", Sets.NoText),
        ("BookDB.Logic/Books/BookService.cs", "UpdateSavedSearchAsync", Sets.ComposedText),
        ("BookDB.Logic/Cataloguing/BatchQueueService.cs", "EnqueueAsync", Sets.NoText),
        ("BookDB.Logic/Cataloguing/BatchQueueService.cs", "ResetProcessingItemsAsync", Sets.ConstantText),
        ("BookDB.Logic/Cataloguing/BatchQueueService.cs", "UpdateStatusAsync", Sets.ComposedText),
        ("BookDB.Logic/Cataloguing/BookMetadataService.cs", "AddCopyForReviewedItemAsync", Sets.ConstantText),
        ("BookDB.Logic/Cataloguing/BookMetadataService.cs", "CountCopyAsync", Sets.NoText),
        ("BookDB.Logic/Library/HeartbeatService.cs", "RefreshAsync", Sets.NoText),
        // A relabel's code and the cleared prices' nulls.
        ("BookDB.Logic/Library/LibraryCurrencies.cs", "UpdateAsync", Sets.CatalogueCode),
        ("BookDB.Logic/Lookups/LookupMerges.cs", "MergeCollectionsAsync", Sets.NoText),
        // The default collection's id, in digits.
        ("BookDB.Logic/Lookups/LookupMerges.cs", "MergeCollectionsAsync", Sets.NoText),
        ("BookDB.Logic/Lookups/LookupManagementService.cs", "ReorderCollectionsAsync", Sets.NoText),
        ("BookDB.Logic/Lookups/LookupManagementService.cs", "UpdatePersonBioAsync", Sets.ComposedText),
        ("BookDB.Logic/Lookups/LookupManagementService.cs", "UpdatePersonAsync", Sets.ComposedText),
        ("BookDB.Logic/Lookups/LookupMerges.cs", "MergePublishersAsync", Sets.NoText),
        ("BookDB.Logic/Lookups/LookupMerges.cs", "MergeSeriesAsync", Sets.NoText),
        ("BookDB.Logic/Lookups/LookupMerges.cs", "MergeLocationsAsync", Sets.NoText),
        ("BookDB.Logic/Lookups/LookupMerges.cs", "MergeOwnersAsync", Sets.NoText),
        ("BookDB.Logic/Lookups/LookupMerges.cs", "MergeLanguagesAsync", Sets.NoText),
        ("BookDB.Logic/Lookups/LookupManagementService.cs", "MergePersonsAsync", Sets.NoText),
        // The chapters' contributor rows, repointed like the book's.
        ("BookDB.Logic/Lookups/LookupManagementService.cs", "MergePersonsAsync", Sets.NoText),
        ("BookDB.Logic/Lookups/LookupManagementService.cs", "ApplyPersonNameCleanupAsync", Sets.ComposedText),
        ("BookDB.Logic/Lookups/LookupMerges.cs", "MergeCategoriesAsync", Sets.NoText),
        ("BookDB.Logic/Lookups/LookupMerges.cs", "MergePurchasePlacesAsync", Sets.NoText),
        ("BookDB.Logic/Lookups/LookupManagementService.cs", "RenameNamedEntityAsync", Sets.ComposedText),
    ];

    [GeneratedRegex(@"\.ExecuteUpdate(?:Async)?\(")]
    private static partial Regex ExecuteUpdateCall();

    // A member declaration: an access modifier, then the name before its parameter list. Lambdas and calls
    // inside a method carry no modifier, so the last match before a call names the method it sits in.
    [GeneratedRegex(@"(?:public|private|internal|protected)[^\n;={}]*?\s(\w+)(?:<[^>\n]*>)?\s*\(")]
    private static partial Regex MemberDeclaration();

    [Fact]
    public void EveryExecuteUpdateSite_IsListedWithWhatItSets()
    {
        var sourceRoot = Path.Combine(RepoRoot.Path, "src");
        var found = SourceFiles.Under(sourceRoot, "*.cs")
            .SelectMany(file =>
            {
                var text = File.ReadAllText(file);
                var relative = Path.GetRelativePath(sourceRoot, file).Replace('\\', '/');
                return ExecuteUpdateCall().Matches(text).Select(call =>
                {
                    var method = MemberDeclaration().Matches(text[..call.Index]).LastOrDefault()?.Groups[1].Value
                                 ?? "(outside any method)";
                    return $"{relative} {method}";
                });
            })
            .Order(StringComparer.Ordinal)
            .ToArray();

        var listed = _sites
            .Select(site => $"{site.File} {site.Method}")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(listed.SequenceEqual(found),
            "The ExecuteUpdate sites changed. List each new one in this test with what it sets, and compose any "
            + "string it sets. Found:" + Environment.NewLine + string.Join(Environment.NewLine, found));
    }

    [Fact]
    public void EverySiteThatSetsText_ComposesIt()
    {
        var sourceRoot = Path.Combine(RepoRoot.Path, "src");
        var uncomposed = _sites
            .Where(site => site.Sets == Sets.ComposedText)
            .Where(site =>
            {
                var text = File.ReadAllText(Path.Combine(sourceRoot, site.File));
                var declarations = MemberDeclaration().Matches(text).ToList();
                var index = declarations.FindIndex(d => d.Groups[1].Value == site.Method);
                if (index < 0)
                    return true;
                var end = index + 1 < declarations.Count ? declarations[index + 1].Index : text.Length;
                var body = text[declarations[index].Index..end];
                return !body.Contains("ToComposedForm(", StringComparison.Ordinal)
                       && !body.Contains("ComposedAndTrimmed(", StringComparison.Ordinal)
                       && !body.Contains("ValidateName(", StringComparison.Ordinal);
            })
            .Select(site => $"{site.File} {site.Method}")
            .ToList();

        Assert.True(uncomposed.Count == 0,
            "These sites set text without composing it: " + string.Join(", ", uncomposed));
    }
}
