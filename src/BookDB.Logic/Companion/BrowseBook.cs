namespace BookDB.Logic.Companion;

public sealed record BrowseBook(int BookId, string Title, string? Authors, string? Isbn, int? Year, bool HasCover);
