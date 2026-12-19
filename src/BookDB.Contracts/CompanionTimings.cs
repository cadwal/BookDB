using System;

namespace BookDB.Contracts;

/// <summary>
/// The timings both ends of the companion link must agree on. The phone's deadline is derived from the desktop's
/// lookup budget, never set on its own: below the budget, a lookup that ran its full time could not reach the phone.
/// </summary>
public static class CompanionTimings
{
    /// <summary>
    /// How long the desktop lets the metadata sources answer a scanned ISBN the library does not have. The
    /// phone is holding a camera open meanwhile, so a slow source is dropped rather than waited out.
    /// </summary>
    public static readonly TimeSpan PreviewLookupBudget = TimeSpan.FromSeconds(6);

    /// <summary>
    /// What the phone adds to the budget for the round trip over Wi-Fi and the library check before the lookup.
    /// Judged, not measured: a slow-source lookup timed on a real phone over home Wi-Fi would settle it.
    /// </summary>
    public static readonly TimeSpan TransportAllowance = TimeSpan.FromSeconds(4);

    /// <summary>The phone's deadline on a preview call, and the longest the scan wizard waits for its answer.</summary>
    public static TimeSpan PreviewDeadline => PreviewLookupBudget + TransportAllowance;
}
