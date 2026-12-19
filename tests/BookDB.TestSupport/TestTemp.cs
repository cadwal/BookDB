using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BookDB.TestSupport;
using Xunit;

// Declared here rather than in its own linked file, so no project that uses the temp root can miss the check.
[assembly: AssemblyFixture(typeof(TestTempLeftoverCheck))]

namespace BookDB.TestSupport;

/// <summary>
/// One directory per test run, holding every temporary file the run makes, deleted as a whole when the
/// run ends and swept by a later run if that fails.
/// <para>
/// Tests used to put their databases straight into <see cref="Path.GetTempPath"/> and delete them one by
/// one in <c>Dispose</c>, which leaks on both platforms for opposite reasons. The delete only ever names
/// the database, never SQLite's <c>-wal</c> and <c>-shm</c> beside it — so Linux, where unlink ignores
/// open handles, keeps the pair and drops the database. Windows, where a delete fails while any handle is
/// open and the failure is swallowed, keeps the database instead. By September 2026 that was 29.71 GB
/// across 90,123 files on the Windows machine, oldest six months, and 4.0 GB of a RAM-backed
/// <c>/tmp</c> on Linux — which filled, and took the suite down with it.
/// </para>
/// <para>
/// A run-scoped root fixes both, because nothing has to remember which siblings a file has: deleting the
/// root takes whatever is inside it. The delete is still best-effort — a handle held open at process exit
/// blocks it exactly as it blocked the old one — so the sweep is what makes this self-healing rather than
/// merely tidier. Each run removes the abandoned roots of runs long finished.
/// </para>
/// <para>
/// A linked source file rather than a project, like <c>RepoRoot</c>: it compiles into each test
/// assembly that needs it, adding no assembly for coverage to measure.
/// </para>
/// </summary>
internal static class TestTemp
{
    private const string RootPrefix = "bookdb_run_";

    /// <summary>Written into a root that could not be deleted, naming what was still held.</summary>
    internal const string SurvivorNote = "_undeleted.txt";

    /// <summary>
    /// How long a root must have gone untouched before another run treats it as abandoned. Comfortably
    /// longer than any suite takes, so a run in progress is never swept by one starting beside it.
    /// </summary>
    private static readonly TimeSpan AbandonedAfter = TimeSpan.FromHours(6);

    private static readonly Lazy<string> Created = new(Create);

    /// <summary>
    /// This run's temporary directory. Use it wherever <see cref="Path.GetTempPath"/> would have been:
    /// everything underneath is cleaned up for you, and nothing underneath needs its own delete.
    /// </summary>
    internal static string Root => Created.Value;

    /// <summary>
    /// A unique path inside <see cref="Root"/> that nothing has created yet — the replacement for
    /// <see cref="Path.GetTempFileName"/>. That method is worse than it looks here: it puts the file in the
    /// system temp directory under a <c>tmpXXXX.tmp</c> name no sweep can recognise as ours, and it
    /// <em>creates</em> it, so a caller that only wanted a name to hand to something else leaks an empty
    /// file on every run for as long as the suite exists.
    /// </summary>
    internal static string NewPath(string suffix = ".tmp")
        => Path.Combine(Root, $"{Guid.NewGuid():N}{suffix}");

    /// <summary>
    /// The SQLite files still under <see cref="Root"/>, relative to it; empty when no test has asked for the root.
    /// </summary>
    internal static IReadOnlyList<string> LeftoverDatabaseFiles()
    {
        if (!Created.IsValueCreated || !Directory.Exists(Root))
            return [];

        return Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)
            .Where(IsDatabaseFile)
            .Select(file => Path.GetRelativePath(Root, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    internal static bool IsDatabaseFile(string path)
        => path.EndsWith(".db", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".db-wal", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".db-shm", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".db-journal", StringComparison.OrdinalIgnoreCase);

    private static string Create()
    {
        SweepAbandonedRoots();

        // Process id and a guid: two runs on one machine must not share a root, and a root left by a dead
        // process must not look like one belonging to a live process that happens to reuse its id.
        var root = Path.Combine(
            Path.GetTempPath(), $"{RootPrefix}{Environment.ProcessId}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);

        AppDomain.CurrentDomain.ProcessExit += (_, _) => TryDelete(root);
        return root;
    }

    /// <summary>
    /// Removes roots that no live run can still want. This is the half that heals: a run whose own delete
    /// was blocked by an open handle leaves its root behind, and the next run along takes it.
    /// </summary>
    private static void SweepAbandonedRoots()
    {
        string temp;
        try
        {
            temp = Path.GetTempPath();
        }
        catch (Exception)
        {
            // No temp directory to sweep is not a reason to fail a test run.
            return;
        }

        var cutoff = DateTime.UtcNow - AbandonedAfter;

        string[] roots;
        try
        {
            roots = Directory.GetDirectories(temp, $"{RootPrefix}*");
        }
        catch (Exception)
        {
            return;
        }

        foreach (var root in roots)
        {
            try
            {
                if (Directory.GetLastWriteTimeUtc(root) < cutoff)
                {
                    TryDelete(root);
                }
            }
            catch (Exception)
            {
                // Another run may be deleting the same abandoned root; whoever loses simply moves on.
            }
        }
    }

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex)
        {
            RecordWhatSurvived(directory, ex);
        }
    }

    /// <summary>
    /// Names what the delete could not take, and takes everything it can.
    /// <para>
    /// The failure used to be swallowed in silence, on the reasoning that process exit has nobody left to
    /// tell. That reasoning holds for a message and not for evidence: which file is still open says which
    /// connection never closed, and that was being discarded at the one moment it existed. A run that
    /// leaves roots behind should be able to say why without anybody having to reproduce it.
    /// </para>
    /// <para>
    /// Deleting the files one at a time is the measurement, not tidiness: a recursive delete stops at the
    /// first file it cannot take, so the only way to learn whether one handle is held or fifty is to ask
    /// about each. What remains afterwards is exactly the held set. The note goes <em>inside</em> the
    /// surviving root, which is what makes it free: the root is already staying, and whichever later run
    /// finally sweeps it takes the note along.
    /// </para>
    /// </summary>
    internal static void RecordWhatSurvived(string root, Exception cause)
    {
        try
        {
            if (!Directory.Exists(root))
                return;

            var held = new List<string>();
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file) == SurvivorNote)
                    continue;

                try
                {
                    File.Delete(file);
                }
                catch (Exception ex)
                {
                    held.Add($"{Path.GetRelativePath(root, file)} - {ex.GetType().Name}: {ex.Message}");
                }
            }

            // Nothing refused: a directory handle was in the way, and with the files gone it may lift.
            if (held.Count == 0)
            {
                try
                {
                    Directory.Delete(root, recursive: true);
                    return;
                }
                catch (Exception)
                {
                    // Still held. Fall through and say so.
                }
            }

            var note = new List<string>
            {
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} pid {Environment.ProcessId}",
                $"Directory.Delete failed: {cause.GetType().Name}: {cause.Message}",
                held.Count == 0
                    ? "No file refused deletion - a directory handle blocked it."
                    : $"{held.Count} file(s) still held:",
            };
            note.AddRange(held);
            File.WriteAllLines(Path.Combine(root, SurvivorNote), note);

            // Also say it while the run that caused it is still on screen; the sweep is six hours away.
            Console.Error.WriteLine(
                $"TestTemp: could not delete {root} - {held.Count} file(s) still held. See {SurvivorNote} inside it.");
        }
        catch (Exception)
        {
            // Diagnostics must never be the reason a test run fails.
        }
    }
}

/// <summary>
/// Fails the run when a test leaves a SQLite database behind in <see cref="TestTemp.Root"/>.
/// <para>
/// Deleting the file is not enough: Microsoft.Data.Sqlite pools a disposed connection, and the pool keeps the
/// file open, so on Windows the delete fails, and on Linux the <c>-wal</c> and <c>-shm</c> beside it outlive
/// a delete that named only the database. Either way a file is left, which is what this looks for. Runs left
/// a few hundred such files each until <c>SqliteTestDatabase.Delete</c> cleared the pool first; this keeps it
/// at none. It runs once every test in the assembly has finished and disposed.
/// </para>
/// </summary>
public sealed class TestTempLeftoverCheck : IDisposable
{
    public void Dispose()
    {
        var leftovers = TestTemp.LeftoverDatabaseFiles();
        if (leftovers.Count == 0)
            return;

        var message =
            $"{leftovers.Count} SQLite file(s) were left in {TestTemp.Root} after every test had finished. "
            + "Dispose a test database with SqliteTestDatabase.Delete, which clears the connection pool that "
            + "otherwise keeps it open, and dispose every TestHost:"
            + Environment.NewLine + string.Join(Environment.NewLine, leftovers);

        // The runner reports a cleanup failure by its wrapper type alone, under a "Passed!" summary; the
        // exit code fails the run, and this is where the reason reaches the console.
        Console.Error.WriteLine("TestTemp: " + message);
        throw new InvalidOperationException(message);
    }
}
