using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BookDB.Logic.Import;

/// <summary>
/// Abstraction over ImportService for testability.
/// </summary>
public interface IImportService
{
    Task<ImportPreview> PreviewAsync(string path, int collectionId, CancellationToken ct = default);

    Task<ImportResult> ImportAsync(
        string path,
        int collectionId,
        IProgress<ImportProgress>? progress = null,
        IReadOnlyDictionary<string, string>? currencyBySymbol = null,
        CancellationToken cancellationToken = default);
}
