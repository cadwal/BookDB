using System.Collections.Generic;
using System.Linq;
using Android.Content;
using AndroidX.Core.Content;
using BookDB.Mobile.Platform;

namespace BookDB.Mobile.Android;

/// <summary>Offers app-private files to Android's share sheet through the head's <see cref="FileProvider"/>,
/// which grants the chosen app read access to those files alone and for that one share.</summary>
internal sealed class AndroidFileSharer : IFileSharer
{
    /// <summary>Must match the provider's <c>android:authorities</c> in the manifest.</summary>
    internal const string AuthoritySuffix = ".fileprovider";

    private readonly Context _context;

    public AndroidFileSharer(Context context) => _context = context;

    public bool Share(IReadOnlyList<string> paths, string chooserTitle)
    {
        // The log can be deleted between the button's check and the tap; an empty sheet is no share.
        if (paths.Count == 0)
            return false;

        try
        {
            StartChooser(paths, chooserTitle);
            return true;
        }
        catch (Java.Lang.RuntimeException)
        {
            // A path the provider does not expose, or a device with nothing to show the sheet: Android reports
            // both as unchecked exceptions, and the caller tells the user.
            return false;
        }
    }

    private void StartChooser(IReadOnlyList<string> paths, string chooserTitle)
    {
        string authority = _context.PackageName + AuthoritySuffix;
        var uris = paths
            .Select(path => FileProvider.GetUriForFile(_context, authority, new Java.IO.File(path))!)
            .ToList();

        Intent send;
        if (uris.Count == 1)
        {
            send = new Intent(Intent.ActionSend);
            send.PutExtra(Intent.ExtraStream, uris[0]);
        }
        else
        {
            send = new Intent(Intent.ActionSendMultiple);
            send.PutParcelableArrayListExtra(Intent.ExtraStream, [.. uris.Cast<global::Android.OS.IParcelable>()]);
        }

        send.SetType("text/plain");
        send.AddFlags(ActivityFlags.GrantReadUriPermission);

        var chooser = Intent.CreateChooser(send, chooserTitle)!;

        // Started from the application context rather than an activity, so it needs its own task.
        chooser.AddFlags(ActivityFlags.NewTask | ActivityFlags.GrantReadUriPermission);
        _context.StartActivity(chooser);
    }
}
