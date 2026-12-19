using BookDB.Desktop.UpdateCheck;
using Xunit;

namespace BookDB.Desktop.Tests.UpdateCheck;

public class WingetVersionParseTests
{
    /// <summary><c>winget show --id cadwal.BookDB --exact --versions</c> as winget 1.29 printed it on
    /// 2026-10-25, newest first.</summary>
    private const string Recorded =
        "Found BookDB [cadwal.BookDB]\r\nVersion\r\n-------\r\n4.0.1\r\n4.0.0\r\n3.1.0\r\n3.0.0\r\n2.3.0\r\n"
        + "2.2.0\r\n2.0.0\r\n1.2.1\r\n1.2.0\r\n1.1.0\r\n1.0.0\r\n";

    [Fact]
    public void TheRecordedOutput_GivesTheNewestVersion()
    {
        Assert.Equal(new UpdateVersion(4, 0, 1), WingetVersionSource.ParseWingetVersion(Recorded));
    }

    [Fact]
    public void TheHighestVersionWins_WhateverTheOrder()
    {
        var output = "Version\n-------\n3.1.0\n4.2.0\n4.0.1\n";
        Assert.Equal(new UpdateVersion(4, 2, 0), WingetVersionSource.ParseWingetVersion(output));
    }

    /// <summary>The header is localized, and a key-value line is no version, whatever its key: a
    /// <c>Minimum OS Version</c> of 10.0 must not read as BookDB 10.</summary>
    [Fact]
    public void ALocalizedHeader_AndAKeyValueLine_AreNotVersions()
    {
        var output = "Trovato BookDB [cadwal.BookDB]\nVersione\n--------\nMinimum OS Version: 10.0.17763.0\n"
            + "Versione: 9.9.9\n4.0.1\n";
        Assert.Equal(new UpdateVersion(4, 0, 1), WingetVersionSource.ParseWingetVersion(output));
    }

    [Fact]
    public void APrereleaseLine_IsSkipped()
    {
        var output = "Version\n-------\n4.1.0-beta\n4.0.1\n";
        Assert.Equal(new UpdateVersion(4, 0, 1), WingetVersionSource.ParseWingetVersion(output));
    }

    [Fact]
    public void ABareNumber_IsNotAVersion()
    {
        Assert.Equal(new UpdateVersion(4, 0, 1), WingetVersionSource.ParseWingetVersion("Version\n-------\n17\n4.0.1\n"));
    }

    /// <summary>winget redraws a progress spinner in place with carriage returns before its output.</summary>
    [Fact]
    public void TheProgressSpinner_IsNotRead()
    {
        var output = "\r   - \r   \\ \r   | \r                                                                     \r" + Recorded;
        Assert.Equal(new UpdateVersion(4, 0, 1), WingetVersionSource.ParseWingetVersion(output));
    }

    [Fact]
    public void ReturnsNull_WhenNoVersionLine()
    {
        Assert.Null(WingetVersionSource.ParseWingetVersion("No package found matching input criteria.\n"));
    }
}
