using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Logic.Lookups;
using BookDB.Models.Configuration;

namespace BookDB.Logic.Books;

/// <summary>
/// Kept in the library's settings table, so the library carries it to another machine; until it is set, the
/// operating system's region stands in.
/// </summary>
public sealed class DefaultCurrencyService(ISettingsService settingsService, OperatingSystemRegion region)
    : IDefaultCurrencyService
{
    public const string SettingKey = "Library.DefaultCurrency";

    public async Task<string?> GetAsync(CancellationToken ct = default)
        => await GetStoredAsync(ct) ?? CurrencyCatalogue.CodeForCulture(region.CultureName);

    public async Task<string?> GetStoredAsync(CancellationToken ct = default)
    {
        var stored = await settingsService.GetAsync(SettingKey, ct);
        return CurrencyCatalogue.IsCode(stored) ? stored : null;
    }

    public Task SetAsync(string code, CancellationToken ct = default)
    {
        if (!CurrencyCatalogue.IsCode(code))
            throw new ArgumentException($"'{code}' is not an ISO 4217 code the catalogue holds.", nameof(code));
        return settingsService.SetAsync(SettingKey, code, ct);
    }
}
