namespace BookDB.Logic.Import;

/// <summary>
/// A parsed borrower from the BORROWER file. <c>StatusId</c> is BookDB's: 0 active, 1 inactive.
/// </summary>
public record ParsedBorrower(int RowKey, string? FirstName, string? LastName,
    string? BorrowerExternalId, string? Organization, string? Address1, string? Address2,
    string? City, string? State, string? PostalCode,
    string? Phone1, string? Phone2, string? Email, string? Fax, int StatusId);
