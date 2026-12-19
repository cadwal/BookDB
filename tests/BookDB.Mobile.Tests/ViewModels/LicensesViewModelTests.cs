using System.Linq;
using BookDB.Mobile.Platform;
using BookDB.Mobile.ViewModels;
using Xunit;

namespace BookDB.Mobile.Tests.ViewModels;

public class LicensesViewModelTests
{
    private static readonly string HeadingRule = new('=', 100);

    [Fact]
    public void TheLicenceComesFirst_ThenTheNotices_EachPackageAHeading()
    {
        var files = new FakePackagedFiles();
        files.Files[IPackagedFiles.License] = "MIT License\n\nCopyright (c) BookDB";
        files.Files[IPackagedFiles.ThirdPartyNotices] =
            "BookDB third-party notices\n\n"
            + HeadingRule + "\nAvalonia 12.1.1\nLicence: MIT\n\n--- LICENSE.md ---\n\nThe MIT License";

        var page = new LicensesViewModel(files);

        Assert.False(page.IsMissing);
        Assert.Equal(
            [
                new NoticeParagraph("MIT License", false),
                new NoticeParagraph("Copyright (c) BookDB", false),
                new NoticeParagraph("BookDB third-party notices", false),
                new NoticeParagraph("Avalonia 12.1.1\nLicence: MIT", true),
                new NoticeParagraph("--- LICENSE.md ---", false),
                new NoticeParagraph("The MIT License", false),
            ],
            page.Paragraphs);
    }

    [Fact]
    public void WindowsLineEndingsAreRead_AndARuleStandingAloneIsDropped()
    {
        var files = new FakePackagedFiles();
        files.Files[IPackagedFiles.License] = "One\r\nline two";
        files.Files[IPackagedFiles.ThirdPartyNotices] =
            $"\r\n\r\n{HeadingRule}\r\n\r\n{HeadingRule}\r\nLicence texts\r\n{HeadingRule}\r\n";

        var page = new LicensesViewModel(files);

        Assert.Equal(
            [new NoticeParagraph("One line two", false), new NoticeParagraph("Licence texts", true)],
            page.Paragraphs);
    }

    [Fact]
    public void HardWrappedLines_JoinIntoOneParagraph()
    {
        var page = Notices("      \"License\" shall mean the terms and conditions for use,\n"
            + "      reproduction, and distribution as defined by Sections 1\n"
            + "      through 9 of this document.");

        Assert.Equal(
            ["\"License\" shall mean the terms and conditions for use, reproduction, and distribution as defined by Sections 1 through 9 of this document."],
            page);
    }

    [Fact]
    public void ABlankLine_StartsAParagraph()
    {
        Assert.Equal(["First one", "second one"], Notices("First\none\n\nsecond\none"));
    }

    [Fact]
    public void ALineIndentedDeeper_StartsAParagraph()
    {
        Assert.Equal(["Copied from:", "https://example.org/a/very/long/path"], Notices("Copied from:\n    https://example.org/a/very/long/path"));
    }

    [Fact]
    public void ListMarkers_EachStartAParagraph_AndAHangingIndentJoinsItsItem()
    {
        var page = Notices("Conditions:\n"
            + "(a) You must give any other recipients of the Work a\n"
            + "    copy of this License; and\n"
            + "- a bullet\n"
            + "2. a number\n"
            + "# A heading");

        Assert.Equal(
            ["Conditions:", "(a) You must give any other recipients of the Work a copy of this License; and", "- a bullet", "2. a number", "# A heading"],
            page);
    }

    [Fact]
    public void ARule_SeparatesParagraphs_AndIsNotShown()
    {
        Assert.Equal(["License notice for zlib", "Copied from its source."], Notices("License notice for zlib\n-----------------------\nCopied from its\nsource."));
    }

    [Fact]
    public void EachCopyrightLine_StandsAlone_ButALowerCaseOneContinues()
    {
        var page = Notices("Copyright (c) 2010 Google, Inc.\n"
            + "Copyright © 2012 Mozilla Foundation\n"
            + "(c) 2014 Someone\n\n"
            + "Redistributions must retain the above\n"
            + "copyright notice.");

        Assert.Equal(
            ["Copyright (c) 2010 Google, Inc.", "Copyright © 2012 Mozilla Foundation", "(c) 2014 Someone", "Redistributions must retain the above copyright notice."],
            page);
    }

    [Fact]
    public void APackagesOwnRuleOfEquals_IsNotAHeading()
    {
        var page = new LicensesViewModel(new FakePackagedFiles
        {
            Files = { [IPackagedFiles.License] = "MIT", [IPackagedFiles.ThirdPartyNotices] = "=========================================\nEND OF zlib NOTICES" },
        });

        Assert.Equal([new NoticeParagraph("MIT", false), new NoticeParagraph("END OF zlib NOTICES", false)], page.Paragraphs);
    }

    [Fact]
    public void AMissingFile_IsSaid_AndTheOtherIsStillShown()
    {
        var files = new FakePackagedFiles();
        files.Files.Remove(IPackagedFiles.ThirdPartyNotices);
        files.Files[IPackagedFiles.License] = "MIT License";

        var page = new LicensesViewModel(files);

        Assert.True(page.IsMissing);
        Assert.Equal([new NoticeParagraph("MIT License", false)], page.Paragraphs);
    }

    /// <summary>The notices' paragraphs, read after an empty licence.</summary>
    private static string[] Notices(string notices)
    {
        var files = new FakePackagedFiles();
        files.Files[IPackagedFiles.License] = string.Empty;
        files.Files[IPackagedFiles.ThirdPartyNotices] = notices;

        var page = new LicensesViewModel(files);

        Assert.All(page.Paragraphs, paragraph => Assert.False(paragraph.IsHeading));
        return page.Paragraphs.Select(paragraph => paragraph.Text).ToArray();
    }
}
