using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Models.Results;

namespace BookDB.Logic.Library;

/// <summary>
/// Read-only integrity checks and safe optimize/repair for the active library. Repair never attempts risky
/// in-place surgery on a corrupt file — it runs only safe operations after taking a safety backup; genuine
/// corruption is reported so the user can restore from a backup instead. The engine-specific work is performed
/// by an <see cref="BookDB.Data.Interfaces.IMaintenanceProvider"/>; the safety backup stays here.
/// </summary>
public interface IDatabaseMaintenanceService
{
    /// <summary>Runs the engine's read-only integrity and foreign-key checks.</summary>
    Task<MaintenanceCheckResult> CheckIntegrityAsync(
        CancellationToken ct = default, IProgress<MaintenanceStep>? progress = null);

    /// <summary>
    /// Takes a safety backup, then runs the engine's safe optimize/repair pass. <paramref name="safetyBackupReport"/>
    /// receives the backup's location the moment it is written, so the UI can show it in step order rather than
    /// only at the end from the result.
    /// </summary>
    Task<MaintenanceRepairResult> OptimizeAndRepairAsync(
        CancellationToken ct = default, IProgress<MaintenanceStep>? progress = null,
        IProgress<string>? safetyBackupReport = null);

    /// <summary>
    /// Takes a safety backup, then rewrites every stored string that is not in composed form (NFC), in one
    /// transaction. A failure after the backup returns an unsuccessful result with the library unchanged.
    /// </summary>
    Task<TextNormalizationResult> NormalizeTextAsync(
        CancellationToken cancellationToken = default, IProgress<MaintenanceStep>? progress = null,
        IProgress<string>? safetyBackupReport = null);

    /// <summary>Every currency value a book's purchase, list or sale price carries, an amount entered or not, with how many books carry it.</summary>
    Task<IReadOnlyList<LibraryCurrency>> GetCurrenciesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a safety backup, then writes <paramref name="to"/>, an ISO 4217 code, wherever a price's currency is
    /// <paramref name="from"/>, in one transaction. Amounts are not converted.
    /// </summary>
    Task<PriceChangeResult> RelabelCurrencyAsync(
        string from, string to, CancellationToken cancellationToken = default,
        IProgress<string>? safetyBackupReport = null);

    /// <summary>
    /// How many books have a zero purchase or list price, item value, Amazon price or sales rank, or a zero sale price
    /// without a sale date.
    /// </summary>
    Task<int> CountZeroPricesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a safety backup, then empties each zero <see cref="CountZeroPricesAsync"/> counts, a price with its
    /// currency, in one transaction.
    /// </summary>
    Task<PriceChangeResult> ClearZeroPricesAsync(
        CancellationToken cancellationToken = default, IProgress<string>? safetyBackupReport = null);
}
