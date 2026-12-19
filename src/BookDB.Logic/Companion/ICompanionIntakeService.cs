using System.Threading;
using System.Threading.Tasks;

namespace BookDB.Logic.Companion;

public interface ICompanionIntakeService
{
    /// <summary>
    /// Takes in one complete scanned item. Called only once every one of the item's photos has arrived, so
    /// an interrupted upload leaves nothing behind.
    /// </summary>
    Task<CompanionIntakeResult> IntakeAsync(CompanionScanItem item, CancellationToken ct = default);
}
