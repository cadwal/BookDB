using System.Collections.Generic;

namespace BookDB.Logic.Companion;

/// <summary>
/// One scanned book as it arrived: an ISBN and the photos that belong with it. Photos are optional — a
/// book can be staged from its ISBN alone.
/// </summary>
public sealed record CompanionScanItem(string ClientItemId, string Isbn, IReadOnlyList<CompanionScanImage> Images);
