namespace BookDB.Models.Results;

/// <summary>
/// One currency value the library's prices carry, as stored, and how many books carry it in any of their three
/// price currencies. <paramref name="IsCode"/> is false for a value that is not an ISO 4217 code, such as a symbol
/// an older import wrote.
/// </summary>
public sealed record LibraryCurrency(string Value, int BookCount, bool IsCode);

/// <summary>
/// Result of a maintenance change to the library's prices: relabelling one currency as another, or clearing the zero
/// prices. <paramref name="Books"/> is how many books changed.
/// </summary>
public sealed record PriceChangeResult(bool Success, string? SafetyBackupPath, string? ErrorMessage, int Books = 0);
