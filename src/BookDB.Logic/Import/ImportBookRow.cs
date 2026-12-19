namespace BookDB.Logic.Import;

/// <summary>A backup book as the import wizard lists it: one the import will add, or one already in the library.</summary>
public record ImportBookRow(string Title, string? Isbn, string? AuthorDisplay);
