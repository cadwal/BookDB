using System.Threading;
using System.Threading.Tasks;

namespace BookDB.Logic.Lookups;

public interface ISettingsService
{
    Task<string?> GetAsync(string key, CancellationToken ct = default);
    Task SetAsync(string key, string? value, CancellationToken ct = default);
}
