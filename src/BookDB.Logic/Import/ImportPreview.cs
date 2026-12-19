using System.Collections.Generic;

namespace BookDB.Logic.Import;

/// <summary>
/// Result of the dry-run preview pass (no DB writes). <see cref="MatchedBookCount"/> counts the backup's books that are
/// already in the library and <see cref="MatchedBooks"/> names them; <see cref="Fills"/> is what filling in what is
/// missing would write to them, and <see cref="NewBooks"/> the books the import will add, as
/// <see cref="BorrowerCount"/> and <see cref="LoanCount"/> count the borrowers and loans it will. <see cref="Currencies"/> is
/// each currency symbol the priced books carry, resolved where that needs no answer; the fills take those codes.
/// <see cref="NewBookCurrencies"/> is the same for the new books alone, all that adding only new books writes.
/// </summary>
public record ImportPreview(
    int TotalRecords,
    int RecordsWithIsbn,
    int RecordsWithoutIsbn,
    int RecordsWithCovers,
    int BorrowerCount,
    int LoanCount,
    IReadOnlyList<ImportMessage> Warnings,
    IReadOnlyList<ImportSampleRow> SampleRows,
    int MatchedBookCount = 0,
    IReadOnlyList<ImportFill>? Fills = null,
    IReadOnlyList<ImportBookRow>? NewBooks = null,
    IReadOnlyList<ImportBookRow>? MatchedBooks = null,
    IReadOnlyList<ImportCurrencyRow>? Currencies = null,
    IReadOnlyList<ImportCurrencyRow>? NewBookCurrencies = null);
