using System;
using System.IO;

namespace BookDB.Data;

/// <summary>
/// Writes a file under a temporary name beside its own and renames it once it is whole, so a write that fails, or
/// that the process does not outlive, leaves nothing that looks finished. A file already there is replaced.
/// </summary>
public static class WholeFile
{
    public static void Write(string path, Action<string> writeTo)
    {
        var partialPath = path + ".partial";
        File.Delete(partialPath);
        try
        {
            writeTo(partialPath);
            File.Move(partialPath, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(partialPath); }
            catch (Exception) { /* the write's own failure is the one to report */ }
            throw;
        }
    }
}
