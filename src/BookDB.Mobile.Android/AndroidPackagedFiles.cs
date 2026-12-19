using System.IO;
using Android.Content;
using BookDB.Mobile.Platform;

namespace BookDB.Mobile.Android;

/// <summary>Reads the files the build adds to the APK's assets.</summary>
internal sealed class AndroidPackagedFiles : IPackagedFiles
{
    private readonly Context _context;

    public AndroidPackagedFiles(Context context) => _context = context;

    public string? ReadText(string name)
    {
        try
        {
            using var stream = _context.Assets!.Open(name);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Java.IO.FileNotFoundException)
        {
            // A package built without the notices target; the page says so rather than failing.
            return null;
        }
    }
}
