namespace BookDB.Logic.Import;

/// <summary>A single row shown in the dry-run preview sample table.</summary>
public record ImportSampleRow(
    int RowNumber,
    string Title,
    string? Isbn,
    string? AuthorDisplay,
    string? PublisherName,
    bool HasCover,
    string? DuplicateNote);
