using System.Threading;
using System.Threading.Tasks;

namespace BookDB.Logic.Books;

/// <summary>The library's default currency: what a new price is in, and what Readerware's symbol most likely meant.</summary>
public interface IDefaultCurrencyService
{
    /// <summary>
    /// The library's default as an ISO 4217 code: the one set, else the operating system region's, else null when
    /// neither is a code the catalogue holds.
    /// </summary>
    Task<string?> GetAsync(CancellationToken ct = default);

    /// <summary>The code set for the library, or null while none is and <see cref="GetAsync"/> answers with the region's.</summary>
    Task<string?> GetStoredAsync(CancellationToken ct = default);

    /// <summary>Sets the library's default. A code the catalogue does not hold is refused.</summary>
    Task SetAsync(string code, CancellationToken ct = default);
}
