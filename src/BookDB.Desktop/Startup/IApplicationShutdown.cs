using System.Threading.Tasks;

namespace BookDB.Desktop.Startup;

/// <summary>The orderly shutdown a close and a restart share.</summary>
public interface IApplicationShutdown
{
    /// <summary>
    /// Closes the secondary windows, does the <paramref name="libraryWork"/> (none for a library that was never
    /// opened), and stops the companion listener, the batch queue and the hosted services.
    /// Runs once: a second call returns the first call's task.
    /// </summary>
    Task RunAsync(ShutdownLibraryWork libraryWork);
}
