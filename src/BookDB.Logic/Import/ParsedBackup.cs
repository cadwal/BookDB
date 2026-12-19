using System;
using System.Collections.Generic;

namespace BookDB.Logic.Import;

/// <summary>The fully parsed backup: all books plus raw image data keyed by book RowKey.</summary>
public class ParsedBackup
{
    public IReadOnlyList<ParsedBook> Books { get; set; } = Array.Empty<ParsedBook>();
    /// <summary>Map from book RowKey to list of (ImageIndex, Data) tuples for all FULL_IMAGES entries.
    /// Decoded bytes, not hex — a hex string holds the same image at 4x the size, and a full
    /// catalog's covers must fit here simultaneously.</summary>
    public Dictionary<int, List<(int ImageIndex, byte[] Data)>> FullImagesByRowKey { get; set; } = [];
    /// <summary>Map from book RowKey to list of (ImageIndex, Data) tuples for all THUMB_IMAGES entries.</summary>
    public Dictionary<int, List<(int ImageIndex, byte[] Data)>> ThumbImagesByRowKey { get; set; } = [];
    public IReadOnlyList<ParsedVolume> Volumes { get; set; } = Array.Empty<ParsedVolume>();
    public IReadOnlyList<ParsedChapter> Chapters { get; set; } = Array.Empty<ParsedChapter>();
    public IReadOnlyList<ParsedBorrower> Borrowers { get; set; } = Array.Empty<ParsedBorrower>();
    public IReadOnlyList<ParsedLoan> Loans { get; set; } = Array.Empty<ParsedLoan>();
    public IReadOnlyList<ImportMessage> Warnings { get; set; } = Array.Empty<ImportMessage>();
}
