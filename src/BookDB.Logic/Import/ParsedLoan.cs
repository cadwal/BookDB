using System;

namespace BookDB.Logic.Import;

/// <summary>A parsed loan from LOANS file.</summary>
public record ParsedLoan(int RowKey, int BookRowKey, int BorrowerRowKey,
    DateTime? LoanedDate, DateTime? DueDate, DateTime? ReturnedDate, string? LoanExternalId);
