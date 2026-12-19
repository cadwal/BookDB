using System.Collections.Generic;

namespace BookDB.Logic.Import;

/// <summary>
/// Final result after a completed or cancelled import. A borrower or loan counted as already present was in the
/// library before the import and was not added again. <see cref="Fills"/> is what was filled in the books already in
/// the library. <see cref="Messages"/> holds the failures and the notes; <see cref="ImportMessage.IsFailure"/> tells them
/// apart.
/// </summary>
public record ImportResult(
    int Imported,
    int Updated,
    int Skipped,
    int FlaggedNoIsbn,
    bool WasCancelled,
    IReadOnlyList<ImportMessage> Messages,
    int BorrowersAdded = 0,
    int BorrowersAlreadyPresent = 0,
    int LoansAdded = 0,
    int LoansAlreadyPresent = 0,
    IReadOnlyList<ImportFill>? Fills = null);
