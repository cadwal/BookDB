using System.Collections.Generic;

namespace BookDB.Mobile.Platform;

/// <summary>Hands files from app-private storage to the device's share sheet. The user picks where they go;
/// the app sends nothing anywhere itself.</summary>
public interface IFileSharer
{
    /// <param name="paths">Files under the app's private files directory.</param>
    /// <param name="chooserTitle">The share sheet's heading.</param>
    /// <returns>False when there is nothing to share or the device could not show the share sheet.</returns>
    bool Share(IReadOnlyList<string> paths, string chooserTitle);
}
