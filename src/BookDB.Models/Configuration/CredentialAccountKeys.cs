namespace BookDB.Models.Configuration;

/// <summary>
/// The engine prefix on a stored server password's account key. Builds before the prefix kept every password
/// under the bare <c>user@host:port/database</c>, so the prefixed key's bare form is where an old password sits.
/// </summary>
public static class CredentialAccountKeys
{
    private const string PostgresPrefix = "postgresql:";
    private const string MySqlPrefix = "mysql:";

    public static string ForPostgres(string address) => PostgresPrefix + address;

    public static string ForMySql(string address) => MySqlPrefix + address;

    /// <summary>
    /// The key an earlier build stored this account's password under, or <c>null</c> when the account
    /// carries no engine prefix and so was never anything else.
    /// </summary>
    public static string? LegacyOf(string account)
    {
        foreach (var prefix in new[] { PostgresPrefix, MySqlPrefix })
        {
            if (account.StartsWith(prefix, System.StringComparison.Ordinal))
                return account[prefix.Length..];
        }
        return null;
    }
}
