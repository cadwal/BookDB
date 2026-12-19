using System;
using System.IO;
using System.Runtime.Versioning;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Logic.Tests;

/// <summary>
/// A run that cannot delete its temp root has to be able to say why. The root surviving is expected and
/// handled — the sweep takes it later — but until now the reason went unrecorded, so a leftover directory
/// could not tell anyone whether one handle was held or fifty, or whose. These cover the two outcomes:
/// nothing held, so the root goes; something held, so the root stays and names it.
/// </summary>
public class TestTempSurvivorNoteTests
{
    [Fact]
    public void ARootWithNothingHeldIsDeletedAndLeavesNoNote()
    {
        var root = NewRoot();
        File.WriteAllText(Path.Combine(root, "library.db"), "x");
        Directory.CreateDirectory(Path.Combine(root, "covers"));
        File.WriteAllText(Path.Combine(root, "covers", "front.jpg"), "x");

        TestTemp.RecordWhatSurvived(root, new IOException("the recursive delete failed"));

        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public void ARootWithAHeldFileStaysAndNamesTheFileThatHeldIt()
    {
        var root = NewRoot();
        var heldDirectory = Directory.CreateDirectory(Path.Combine(root, "held"));
        var stubborn = Path.Combine(heldDirectory.FullName, "library.db");
        File.WriteAllText(stubborn, "x");
        var freeToGo = Path.Combine(root, "front.jpg");
        File.WriteAllText(freeToGo, "x");

        var hold = HoldAgainstDeletion(stubborn);
        try
        {
            Assert.SkipUnless(hold is not null, "This platform would not refuse the delete, so there is nothing to report on.");

            TestTemp.RecordWhatSurvived(root, new IOException("the recursive delete failed"));

            var note = Path.Combine(root, TestTemp.SurvivorNote);
            Assert.True(File.Exists(note), $"expected a note at {note}");
            var written = File.ReadAllText(note);

            Assert.Contains("library.db", written, StringComparison.Ordinal);
            Assert.Contains("the recursive delete failed", written, StringComparison.Ordinal);

            // What could go, went: the note is the held set, not an inventory of the whole root.
            Assert.False(File.Exists(freeToGo));
            Assert.DoesNotContain("front.jpg", written, StringComparison.Ordinal);
        }
        finally
        {
            // The held root is this test's fixture, not a leak: released, it goes, or the run's leftover
            // check would report it.
            hold?.Dispose();
            Directory.Delete(root, recursive: true);
        }
    }

    private static string NewRoot()
    {
        var root = Path.Combine(TestTemp.Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    /// <summary>
    /// Makes one file refuse deletion, or returns null if this platform will not. The mechanism differs
    /// because the platforms differ, and that difference is the whole reason the class under test exists:
    /// Windows will not unlink a file while an exclusive handle is open, while POSIX ignores handles
    /// entirely and refuses only when the containing directory cannot be written. Only the nested
    /// directory is closed off, so the root itself stays writable and the note can still be put there.
    /// </summary>
    private static IDisposable? HoldAgainstDeletion(string file)
        => OperatingSystem.IsWindows()
            ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None)
            : CloseOffContainingDirectory(file);

    [UnsupportedOSPlatform("windows")]
    private static IDisposable CloseOffContainingDirectory(string file)
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(file)!);
        var original = directory.UnixFileMode;
        directory.UnixFileMode = UnixFileMode.UserRead | UnixFileMode.UserExecute;
        return new Restores(() => directory.UnixFileMode = original);
    }

    private sealed class Restores(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
