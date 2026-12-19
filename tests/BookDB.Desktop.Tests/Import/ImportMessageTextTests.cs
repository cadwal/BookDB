using System;
using System.Collections.Generic;
using BookDB.Desktop.Import;
using BookDB.Desktop.Localization;
using BookDB.Logic.Import;
using Xunit;

namespace BookDB.Desktop.Tests.Import;

/// <summary>
/// Guards the enum-to-resource contract of the import's messages: every <see cref="ImportMessageKind"/> is worded,
/// and the facts the kind carries (book, field, value, the library's value) reach the words.
/// </summary>
public sealed class ImportMessageTextTests
{
    private const string BookSentinel = "BOOK-SENTINEL";
    private const string FieldSentinel = "FIELD-SENTINEL";
    private const string ValueSentinel = "VALUE-SENTINEL";
    private const string LibraryValueSentinel = "LIBRARY-VALUE-SENTINEL";

    // Which facts each kind shows; a new kind fails until it is listed.
    private static readonly Dictionary<ImportMessageKind, (bool Book, bool Field, bool Value)> Shown = new()
    {
        [ImportMessageKind.VersionFileMissing] = (false, false, false),
        [ImportMessageKind.BadCsvData] = (false, true, true),
        [ImportMessageKind.RowSkipped] = (true, false, true),
        [ImportMessageKind.ImageDataTooShort] = (true, true, false),
        [ImportMessageKind.ImageFormatUnrecognized] = (true, true, false),
        [ImportMessageKind.ImageDataInvalid] = (true, true, false),
        [ImportMessageKind.UnmappedValue] = (true, true, true),
        [ImportMessageKind.UnknownColumn] = (false, true, false),
        [ImportMessageKind.UnreadableValue] = (true, true, true),
        [ImportMessageKind.KeyNamesNothing] = (true, true, true),
        [ImportMessageKind.BorrowerStatusUnknown] = (true, false, true),
        [ImportMessageKind.LoanBookMissing] = (true, false, true),
        [ImportMessageKind.LoanBorrowerMissing] = (true, false, true),
        [ImportMessageKind.MoreThanOneCopyOut] = (true, false, false),
        [ImportMessageKind.VolumesKept] = (true, false, false),
        [ImportMessageKind.IsbnRepeated] = (true, false, true),
        [ImportMessageKind.FiledUnderLibraryName] = (false, false, true),
        [ImportMessageKind.BatchFailed] = (false, false, true),
        [ImportMessageKind.VolumesAndChaptersFailed] = (false, false, false),
        [ImportMessageKind.BorrowersFailed] = (false, false, false),
        [ImportMessageKind.LoansFailed] = (false, false, false),
        [ImportMessageKind.CoverImageFailed] = (true, false, false),
        [ImportMessageKind.ThumbnailImageFailed] = (true, false, false),
        [ImportMessageKind.BookFailed] = (true, false, false),
        [ImportMessageKind.ImportFailed] = (false, false, false),
    };

    // The kinds that also show the library's own value.
    private static readonly HashSet<ImportMessageKind> ShowsLibraryValue = [ImportMessageKind.FiledUnderLibraryName];

    [Fact]
    public void EveryImportMessageKind_IsListedWithTheFactsItShows()
    {
        foreach (var kind in Enum.GetValues<ImportMessageKind>())
            Assert.True(Shown.ContainsKey(kind), $"ImportMessageKind.{kind} is not listed in this test");
    }

    [Fact]
    public void EveryImportMessageKind_IsWordedWithItsFacts()
    {
        foreach (var (kind, shown) in Shown)
        {
            var text = ImportMessageText.Describe(new ImportMessage(kind, BookSentinel, FieldSentinel, ValueSentinel, LibraryValueSentinel));

            Assert.False(string.IsNullOrWhiteSpace(text), $"ImportMessageKind.{kind} has no localized text");
            Assert.Equal(shown.Book, text.Contains(BookSentinel, StringComparison.Ordinal));
            Assert.Equal(shown.Field, text.Contains(FieldSentinel, StringComparison.Ordinal));
            Assert.Equal(shown.Value, text.Contains(ValueSentinel, StringComparison.Ordinal));
            Assert.Equal(ShowsLibraryValue.Contains(kind), text.Contains(LibraryValueSentinel, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void AnUnmappedKind_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ImportMessageText.Describe(new ImportMessage((ImportMessageKind)int.MaxValue)));
    }

    [Fact]
    public void AMessageWithNoFacts_UsesTheResourceAsItStands()
    {
        Assert.Equal(
            Resources.Import_Message_VolumesAndChaptersFailed,
            ImportMessageText.Describe(new ImportMessage(ImportMessageKind.VolumesAndChaptersFailed)));
    }
}
