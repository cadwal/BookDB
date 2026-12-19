using System.Net.Http;
using System.Reflection;

namespace BookDB.MetadataSources.Sources;

/// <summary>The User-Agent every outgoing lookup carries: the product, the version running, and where
/// to reach it. Open Library asks for an identifying agent; the home address is the contact, so no
/// email address is sent.</summary>
public static class BookDbUserAgent
{
    public const string HomeAddress = "https://github.com/cadwal/BookDB";

    public static string Value { get; } = $"BookDB/{RunningVersion()} (+{HomeAddress})";

    public static void ApplyTo(HttpClient client) =>
        client.DefaultRequestHeaders.UserAgent.ParseAdd(Value);

    // The informational version carries "+<commit>" build metadata, which is not a legal product version token.
    private static string RunningVersion() =>
        typeof(BookDbUserAgent).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+')[0]
        ?? "unknown";
}
