using System.Threading.Tasks;
using BookDB.Desktop.Startup;

namespace BookDB.Desktop.Windows;

/// <summary>
/// Drives a forced restart: there is no in-process backend swap, so a changed backend or connection only
/// takes effect in a freshly started process.
/// </summary>
public interface IApplicationRestartService
{
    /// <summary>
    /// Shows a modal restart confirmation with the given message, then asks about open work as a close does;
    /// <c>true</c> when the user accepts and keeps none of it open.
    /// </summary>
    Task<bool> ConfirmRestartAsync(string message);

    /// <summary>
    /// Before a library is moved or replaced, which ends in a restart: asks about open work as a close does, then
    /// stops the batch queue and closes the book windows, so nothing writes to the library meanwhile. False, with
    /// nothing stopped or closed, when the user keeps any of it.
    /// </summary>
    Task<bool> PrepareLibraryChangeAsync();

    /// <summary>Runs the orderly shutdown a close runs, then spawns a fresh instance and shuts this one down.</summary>
    Task RestartAsync(ShutdownLibraryWork libraryWork);

    /// <summary>True from the moment a restart begins: this process is on its way out.</summary>
    bool IsRestarting { get; }
}
