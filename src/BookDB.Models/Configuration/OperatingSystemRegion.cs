namespace BookDB.Models.Configuration;

/// <summary>
/// The culture the operating system gave the process, read before the desktop switches the process to its UI
/// language. An English UI runs under the neutral <c>en</c>, which names no region, so the user's region (an
/// Australian user's <c>en-AU</c>) is only known from this.
/// </summary>
public sealed record OperatingSystemRegion(string? CultureName);
