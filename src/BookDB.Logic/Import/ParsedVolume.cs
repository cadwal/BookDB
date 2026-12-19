namespace BookDB.Logic.Import;

/// <summary>
/// A parsed volume from READERWARE_VOLUMES. <see cref="Title"/> is the title as written, or null when empty; text of
/// spaces is kept, since it counts as real.
/// </summary>
public record ParsedVolume(int VolumeRowKey, int BookRowKey, int VolumeNumber, string? Title = null)
{
    /// <summary>A volume is real if it has a title or a real chapter; Readerware's default one has neither.</summary>
    public bool IsReal(bool hasRealChapter) => Title is not null || hasRealChapter;
}
