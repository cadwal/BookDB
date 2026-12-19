namespace BookDB.Contracts;

/// <summary>Sizes both ends of the companion link must agree on.</summary>
public static class CompanionLimits
{
    /// <summary>
    /// Largest single message the desktop accepts. A photo downscaled to the desktop's capture settings is a
    /// few hundred kilobytes, so this leaves an order of magnitude of headroom and still bounds what one
    /// message can cost the desktop. The phone keeps every frame under it.
    /// </summary>
    public const int MaxMessageBytes = 4 * 1024 * 1024;
}
