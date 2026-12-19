using BookDB.Desktop.Startup;
using BookDB.TestSupport;
using System;
using System.IO;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Xunit;

namespace BookDB.Desktop.Tests.Startup;

/// <summary>
/// Where BookDB keeps its files, when asked to keep them somewhere else. The option exists so a
/// development build cannot open — or migrate — the installed app's library, so the case that matters
/// most is that a value it cannot use stops startup rather than quietly falling back to the default.
/// </summary>
public sealed class DataDirectoryOptionTests
{
    private static Func<string, string?> NoEnvironment => _ => null;

    private static Func<string, string?> Environment(string? value)
        => name => name == DataDirectoryOption.EnvironmentVariable ? value : null;

    [Fact]
    public void NothingAskedForLeavesTheDefaultInPlace()
    {
        Assert.Null(DataDirectoryOption.Resolve([], NoEnvironment));
        Assert.Null(DataDirectoryOption.Resolve(["--relaunch"], NoEnvironment));
    }

    [Theory]
    [InlineData("--data-dir", "C:/bookdb-dev")]
    [InlineData("--DATA-DIR", "C:/bookdb-dev")]
    public void TheArgumentIsTakenAsAnAbsolutePath(string flag, string value)
    {
        var resolved = DataDirectoryOption.Resolve([flag, value], NoEnvironment);

        Assert.Equal(Path.GetFullPath(value), resolved);
    }

    [Fact]
    public void TheArgumentIsAlsoAcceptedJoinedByAnEqualsSign()
    {
        var resolved = DataDirectoryOption.Resolve(["--data-dir=C:/bookdb-dev"], NoEnvironment);

        Assert.Equal(Path.GetFullPath("C:/bookdb-dev"), resolved);
    }

    [Fact]
    public void TheArgumentIsFoundAfterOtherArguments()
    {
        var resolved = DataDirectoryOption.Resolve(["--relaunch", "--data-dir", "C:/bookdb-dev"], NoEnvironment);

        Assert.Equal(Path.GetFullPath("C:/bookdb-dev"), resolved);
    }

    [Fact]
    public void TheEnvironmentVariableIsUsedWhenNoArgumentAsks()
    {
        var resolved = DataDirectoryOption.Resolve([], Environment("C:/bookdb-env"));

        Assert.Equal(Path.GetFullPath("C:/bookdb-env"), resolved);
    }

    [Fact]
    public void TheArgumentWinsOverTheEnvironmentVariable()
    {
        var resolved = DataDirectoryOption.Resolve(["--data-dir", "C:/bookdb-dev"], Environment("C:/bookdb-env"));

        Assert.Equal(Path.GetFullPath("C:/bookdb-dev"), resolved);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankEnvironmentVariableIsNotAnAnswer(string value)
    {
        Assert.Null(DataDirectoryOption.Resolve([], Environment(value)));
    }

    [Fact]
    public void TheArgumentWithNoPathStopsStartupRatherThanUsingTheDefault()
    {
        Assert.Throws<ArgumentException>(() => DataDirectoryOption.Resolve(["--data-dir"], NoEnvironment));
        Assert.Throws<ArgumentException>(() => DataDirectoryOption.Resolve(["--data-dir", "  "], NoEnvironment));
        Assert.Throws<ArgumentException>(() => DataDirectoryOption.Resolve(["--data-dir="], NoEnvironment));
    }

    [Fact]
    public void AMissingDirectoryIsCreated_AndThePrewriteLeavesNothingInIt()
    {
        var directory = Path.Combine(TestTemp.NewPath(""), "nested", "data");

        DataDirectoryOption.EnsureUsable(directory);

        Assert.True(Directory.Exists(directory));
        Assert.Empty(Directory.EnumerateFileSystemEntries(directory));
    }

    [Fact]
    public void APathThatIsAFile_StopsStartup()
    {
        var file = TestTemp.NewPath(".txt");
        File.WriteAllText(file, "x");

        Assert.Throws<ArgumentException>(() => DataDirectoryOption.EnsureUsable(file));
        Assert.Throws<ArgumentException>(() => DataDirectoryOption.EnsureUsable(Path.Combine(file, "beneath")));
    }

    [Fact]
    public void AFolderThisUserMayNotWriteTo_StopsStartup()
    {
        var directory = Directory.CreateDirectory(TestTemp.NewPath("")).FullName;
        using var closed = CloseToWriting(directory);
        Assert.SkipUnless(closed is not null, "This user can write anywhere (root), so no folder can be closed to it.");

        Assert.Throws<ArgumentException>(() => DataDirectoryOption.EnsureUsable(directory));
    }

    /// <summary>
    /// Takes away this user's right to create files in <paramref name="directory"/> until disposed, or returns
    /// null where that cannot hold. Windows needs a deny entry; POSIX needs the write bit off, which root ignores.
    /// </summary>
    private static IDisposable? CloseToWriting(string directory)
    {
        if (OperatingSystem.IsWindows())
            return DenyWriting(directory);
        if (System.Environment.UserName == "root")
            return null;
        return RemoveWriteBits(directory);
    }

    [SupportedOSPlatform("windows")]
    private static IDisposable DenyWriting(string directory)
    {
        var info = new DirectoryInfo(directory);
        var rule = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories | FileSystemRights.WriteData,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Deny);
        var security = info.GetAccessControl();
        security.AddAccessRule(rule);
        info.SetAccessControl(security);
        return new Restores(() =>
        {
            var restored = info.GetAccessControl();
            restored.RemoveAccessRule(rule);
            info.SetAccessControl(restored);
        });
    }

    [UnsupportedOSPlatform("windows")]
    private static IDisposable RemoveWriteBits(string directory)
    {
        var info = new DirectoryInfo(directory);
        var original = info.UnixFileMode;
        info.UnixFileMode = UnixFileMode.UserRead | UnixFileMode.UserExecute;
        return new Restores(() => info.UnixFileMode = original);
    }

    private sealed class Restores(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
