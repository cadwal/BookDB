namespace BookDB.Mobile.Platform;

/// <summary>Text files the build puts into the app's package: the licence and the third-party notices, which
/// the phone shows from Settings.</summary>
public interface IPackagedFiles
{
    public const string License = "LICENSE";

    public const string ThirdPartyNotices = "THIRD-PARTY-NOTICES.txt";

    /// <summary>The file's text, or null when the package carries no file of that name.</summary>
    string? ReadText(string name);
}
