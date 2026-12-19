using System;
using BookDB.Desktop.Localization;
using BookDB.Logic.Import;

namespace BookDB.Desktop.Import;

/// <summary>
/// Words an <see cref="ImportMessage"/> from the resources: each kind has one typed <see cref="Resources"/>
/// property, so a missing key is a compile error, and <c>ImportMessageTextTests</c> proves every kind is mapped.
/// </summary>
public static class ImportMessageText
{
    public static string Describe(ImportMessage message) => message.Kind switch
    {
        ImportMessageKind.VersionFileMissing       => Resources.Import_Message_VersionFileMissing,
        ImportMessageKind.BadCsvData               => string.Format(Resources.Import_Message_BadCsvData, message.Field, message.Value),
        ImportMessageKind.RowSkipped               => string.Format(Resources.Import_Message_RowSkipped, message.Book, message.Value),
        ImportMessageKind.ImageDataTooShort        => string.Format(Resources.Import_Message_ImageDataTooShort, message.Field, message.Book),
        ImportMessageKind.ImageFormatUnrecognized  => string.Format(Resources.Import_Message_ImageFormatUnrecognized, message.Field, message.Book),
        ImportMessageKind.ImageDataInvalid         => string.Format(Resources.Import_Message_ImageDataInvalid, message.Field, message.Book),
        ImportMessageKind.UnmappedValue            => string.Format(Resources.Import_Message_UnmappedValue, message.Book, message.Field, message.Value),
        ImportMessageKind.UnknownColumn            => string.Format(Resources.Import_Message_UnknownColumn, message.Field),
        ImportMessageKind.UnreadableValue          => string.Format(Resources.Import_Message_UnreadableValue, message.Book, message.Field, message.Value),
        ImportMessageKind.KeyNamesNothing          => string.Format(Resources.Import_Message_KeyNamesNothing, message.Book, message.Field, message.Value),
        ImportMessageKind.BorrowerStatusUnknown    => string.Format(Resources.Import_Message_BorrowerStatusUnknown, message.Book, message.Value),
        ImportMessageKind.LoanBookMissing          => string.Format(Resources.Import_Message_LoanBookMissing, message.Book, message.Value),
        ImportMessageKind.LoanBorrowerMissing      => string.Format(Resources.Import_Message_LoanBorrowerMissing, message.Book, message.Value),
        ImportMessageKind.MoreThanOneCopyOut       => string.Format(Resources.Import_Message_MoreThanOneCopyOut, message.Book),
        ImportMessageKind.VolumesKept              => string.Format(Resources.Import_Message_VolumesKept, message.Book),
        ImportMessageKind.IsbnRepeated             => string.Format(Resources.Import_Message_IsbnRepeated, message.Book, message.Value),
        ImportMessageKind.FiledUnderLibraryName    => string.Format(Resources.Import_Message_FiledUnderLibraryName, message.Value, message.LibraryValue),
        ImportMessageKind.BatchFailed              => string.Format(Resources.Import_Message_BatchFailed, message.Value),
        ImportMessageKind.VolumesAndChaptersFailed => Resources.Import_Message_VolumesAndChaptersFailed,
        ImportMessageKind.BorrowersFailed          => Resources.Import_Message_BorrowersFailed,
        ImportMessageKind.LoansFailed              => Resources.Import_Message_LoansFailed,
        ImportMessageKind.CoverImageFailed         => string.Format(Resources.Import_Message_CoverImageFailed, message.Book),
        ImportMessageKind.ThumbnailImageFailed     => string.Format(Resources.Import_Message_ThumbnailImageFailed, message.Book),
        ImportMessageKind.BookFailed               => string.Format(Resources.Import_Message_BookFailed, message.Book),
        ImportMessageKind.ImportFailed             => Resources.Import_Message_ImportFailed,
        _ => throw new ArgumentOutOfRangeException(nameof(message), message.Kind, "Unmapped ImportMessageKind"),
    };
}
