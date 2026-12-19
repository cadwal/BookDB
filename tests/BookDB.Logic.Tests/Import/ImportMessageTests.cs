using System;
using System.Linq;
using BookDB.Logic.Import;
using Xunit;

namespace BookDB.Logic.Tests.Import;

public class ImportMessageTests
{
    // Listed by hand, so a kind added later is placed on purpose: a note shown as an error alarms the user over an
    // import that did what the backup allows, and a failure shown as a note hides one.
    private static readonly ImportMessageKind[] Failures =
    [
        ImportMessageKind.BatchFailed,
        ImportMessageKind.VolumesAndChaptersFailed,
        ImportMessageKind.BorrowersFailed,
        ImportMessageKind.LoansFailed,
        ImportMessageKind.CoverImageFailed,
        ImportMessageKind.ThumbnailImageFailed,
        ImportMessageKind.BookFailed,
        ImportMessageKind.ImportFailed,
    ];

    [Fact]
    public void OnlyAFailureToWrite_IsAFailure()
    {
        var failures = Enum.GetValues<ImportMessageKind>().Where(kind => new ImportMessage(kind).IsFailure);

        Assert.Equal(Failures.Order(), failures.Order());
    }

    [Theory]
    [InlineData(ImportMessageKind.VolumesKept)]
    [InlineData(ImportMessageKind.MoreThanOneCopyOut)]
    [InlineData(ImportMessageKind.IsbnRepeated)]
    [InlineData(ImportMessageKind.LoanBookMissing)]
    [InlineData(ImportMessageKind.LoanBorrowerMissing)]
    public void WhatTheImportReportsAfterWriting_WithoutFailing_IsANote(ImportMessageKind kind) =>
        Assert.False(new ImportMessage(kind).IsFailure);
}
