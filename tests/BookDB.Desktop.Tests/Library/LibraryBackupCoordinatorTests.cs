using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Library;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Startup;
using BookDB.Desktop.Tests.Helpers;
using BookDB.Desktop.Windows;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Models.Configuration;
using BookDB.Models.Interfaces;
using BookDB.Models.Results;
using BookDB.TestSupport;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.Tests.Library;

public sealed class LibraryBackupCoordinatorTests : IDisposable
{
    private readonly string _directory = Path.Combine(TestTemp.Root, $"bookdb_coordinator_{Guid.NewGuid():N}");

    public LibraryBackupCoordinatorTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
    }

    internal static LibraryBackupCoordinator CreateCoordinator(
        IWindowService windowService,
        IFilePickerService filePickerService,
        ISettingsService settingsService,
        IBackupService? backupService = null,
        AppSettings? appSettings = null,
        IApplicationRestartService? restartService = null,
        ICsvArchiveRestoreService? csvRestore = null) =>
        new(windowService,
            filePickerService,
            backupService ?? new TestLookupServiceFactory.NullBackupService(),
            settingsService,
            restartService ?? Substitute.For<IApplicationRestartService>(),
            Substitute.For<IConnectionHealthMonitor>(),
            Substitute.For<IConnectionFailureClassifier>(),
            csvRestore ?? Substitute.For<ICsvArchiveRestoreService>(),
            new InMemoryBootstrapConfigService(),
            appSettings ?? new AppSettings(),
            Substitute.For<IMigrationTargetBuilder>(),
            Substitute.For<ISecretStore>());

    private string MakeZip(string entryName)
    {
        var path = Path.Combine(_directory, $"{Guid.NewGuid():N}.zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        archive.CreateEntry(entryName);
        return path;
    }

    [Fact]
    public async Task Backup_WhenTheFormatDialogIsCancelled_WritesNothingAndKeepsTheFolder()
    {
        var windowService = Substitute.For<IWindowService>();
        windowService.ShowBackupFormatDialogAsync(Arg.Any<bool>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult<(string Format, string Folder)?>(null));
        var settingsService = Substitute.For<ISettingsService>();
        var backupService = Substitute.For<IBackupService>();
        var coordinator = CreateCoordinator(windowService, Substitute.For<IFilePickerService>(), settingsService, backupService);

        await coordinator.BackupAsync();

        Assert.DoesNotContain(backupService.ReceivedCalls(), call => call.GetMethodInfo().Name.StartsWith("Backup", StringComparison.Ordinal));
        Assert.DoesNotContain(settingsService.ReceivedCalls(), call => call.GetMethodInfo().Name == nameof(ISettingsService.SetAsync));
    }

    [Fact]
    public async Task Restore_ArchiveOfUnknownFormat_ReportsItAndAsksNothingMore()
    {
        var windowService = Substitute.For<IWindowService>();
        var filePickerService = Substitute.For<IFilePickerService>();
        filePickerService.PickFileAsync(Arg.Any<string>(), Arg.Any<System.Collections.Generic.IReadOnlyList<string>>()).Returns(MakeZip("random.txt"));
        var coordinator = CreateCoordinator(windowService, filePickerService, Substitute.For<ISettingsService>());

        await coordinator.RestoreAsync();

        await windowService.Received(1).ShowInfoAsync(Resources.Restore_UnknownFormat);
        await windowService.DidNotReceiveWithAnyArgs().ShowConfirmAsync(default!, default!);
    }

    [Theory]
    [InlineData("library.db", true)]
    [InlineData("library.db", false)]
    [InlineData("Books.csv", true)]
    [InlineData("Books.csv", false)]
    public async Task Restore_BeginsOnlyWhenNoOpenWorkIsKept_AndThenRestartsWithNothingWritten(string entryName, bool agreed)
    {
        var windowService = Substitute.For<IWindowService>();
        windowService.ShowConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Avalonia.Controls.Window?>())
            .Returns(Task.FromResult<bool?>(true));
        var filePickerService = Substitute.For<IFilePickerService>();
        filePickerService.PickFileAsync(Arg.Any<string>(), Arg.Any<System.Collections.Generic.IReadOnlyList<string>>()).Returns(MakeZip(entryName));
        filePickerService.PickFolderAsync(Arg.Any<string>()).Returns(_directory);
        var backupService = Substitute.For<IBackupService>();
        var csvRestore = Substitute.For<ICsvArchiveRestoreService>();
        csvRestore.RestoreAsync(default!, default!, ct: TestContext.Current.CancellationToken).ReturnsForAnyArgs(
            new RestoreResult(new MigrationResult(MigrationOutcome.Completed, [], null, null), ArchivedConfig: null));
        var restartService = Substitute.For<IApplicationRestartService>();
        restartService.PrepareLibraryChangeAsync().Returns(agreed);
        var coordinator = CreateCoordinator(
            windowService, filePickerService, Substitute.For<ISettingsService>(), backupService,
            restartService: restartService, csvRestore: csvRestore);

        await coordinator.RestoreAsync();

        var restores = backupService.ReceivedCalls().Concat(csvRestore.ReceivedCalls())
            .Count(call => call.GetMethodInfo().Name == "RestoreAsync");
        Assert.Equal(agreed ? 1 : 0, restores);
        await restartService.Received(agreed ? 1 : 0).RestartAsync(ShutdownLibraryWork.Nothing);
    }

    [Fact]
    public async Task Restore_SqliteArchiveIntoARemoteBackend_IsRefusedBeforeAnythingIsReplaced()
    {
        var windowService = Substitute.For<IWindowService>();
        windowService.ShowConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Avalonia.Controls.Window?>())
            .Returns(Task.FromResult<bool?>(true));
        var filePickerService = Substitute.For<IFilePickerService>();
        filePickerService.PickFileAsync(Arg.Any<string>(), Arg.Any<System.Collections.Generic.IReadOnlyList<string>>()).Returns(MakeZip("library.db"));
        filePickerService.PickFolderAsync(Arg.Any<string>()).Returns(_directory);
        var backupService = Substitute.For<IBackupService>();
        var coordinator = CreateCoordinator(
            windowService, filePickerService, Substitute.For<ISettingsService>(), backupService,
            new AppSettings { Backend = DatabaseBackend.PostgreSql });

        await coordinator.RestoreAsync();

        await windowService.Received(1).ShowInfoAsync(Resources.Restore_SqliteIntoRemote);
        Assert.DoesNotContain(backupService.ReceivedCalls(), call => call.GetMethodInfo().Name == nameof(IBackupService.RestoreAsync));
    }
}
