using System.Collections.Generic;

namespace BookDB.Logic.Companion;

public sealed record BrowsePage(IReadOnlyList<BrowseBook> Books, int TotalCount);
