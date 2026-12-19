using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using BookDB.Data.DbContexts;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Library;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Messages;
using BookDB.Desktop.UITests.Harness;
using BookDB.Logic.Library;
using BookDB.Models.Configuration;
using BookDB.Models.Entities;
using BookDB.Models.Interfaces;
using BookDB.Models.Progress;
using BookDB.Models.Results;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Library;

/// <summary>
/// Maintenance dialog journey: the window opens with its five tabs, and the Move
/// section's validation gates hold through the real controls — Check needs host and username, Move additionally
/// needs a checked target and a typed password, and a target that already holds data demands the explicit
/// replace acknowledgement. The move runs here only over a scripted migration, for the order of its log (its
/// mechanics are covered by the Logic and container-gated round-trip tests). The integrity tab is driven over a scripted engine: what each outcome of a
/// check or a repair writes to the log, and that both actions are held while one runs and released after it.
/// *Normalize text* runs once over the real library, and over a scripted engine for its merges and failures.
/// </summary>
public class MaintenanceFlowTests : HeadlessTest
{
    [Fact]
    public async Task OpeningMaintenance_RealizesEveryTab_AndOffersOnlyNonSourceTargets()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (vm, window) = Open(host);

            var tabs = window.Find<TabControl>();
            Assert.Equal(5, tabs.ItemCount); // integrity, currencies, move library, devices, diagnostics
            _ = window.ButtonFor(vm.RunCheckCommand);          // integrity actions are wired
            _ = window.ButtonFor(vm.OptimizeAndRepairCommand);
            _ = window.ButtonFor(vm.NormalizeTextCommand);

            tabs.SelectedIndex = 2;
            Ui.Pump();
            var move = window.Find<MoveLibraryView>();

            // SQLite is the fixed source, so it is not offered as a target; PostgreSQL is the default target.
            var radios = move.Descendants<RadioButton>(); // SQLite, PostgreSQL, MySQL — in tree order
            Assert.False(radios[0].IsVisible);
            Assert.True(radios[1].IsVisible);
            Assert.True(radios[1].IsChecked);
            Assert.True(radios[2].IsVisible);
            window.Close();
            await Task.CompletedTask;
        });
    }

    [Fact]
    public async Task MoveIsGated_OnHostUsernameCheck_AndATypedPassword()
    {
        var prober = Substitute.For<IPostgresConnectionProber>();
        prober.ProbeAsync(Arg.Any<PostgresOptions>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(ConnectionProbeResult.Succeeded("16.2", 0)); // reachable and empty

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(prober));
            var (vm, window) = Open(host);
            var move = SelectMoveTab(window);
            var mv = vm.MoveLibrary;

            var boxes = move.Descendants<TextBox>(); // Host, Port, Database, Username, Password, progress log — in tree order
            var checkButton = move.ButtonFor(mv.CheckTargetCommand);
            var moveButton = move.ButtonFor(mv.MoveCommand);

            Assert.False(checkButton.IsEffectivelyEnabled); // no host yet
            window.TypeInto(boxes[0], "db.test.local");
            Assert.False(checkButton.IsEffectivelyEnabled); // still no username
            window.TypeInto(boxes[3], "bookuser");
            Assert.True(checkButton.IsEffectivelyEnabled);
            Assert.False(moveButton.IsEffectivelyEnabled); // target not checked yet

            await ((IAsyncRelayCommand)checkButton.Command!).ExecuteAsync(null);
            Ui.Pump();
            Assert.True(mv.TargetIsEmpty);
            Assert.Contains(move.Descendants<TextBlock>(), // the ready-to-receive note tells the user the check passed
                t => t.IsVisible && t.Text == Resources.MoveLibrary_Target_Empty);
            Assert.False(moveButton.IsEffectivelyEnabled); // password still missing

            // Unlike the Settings tab, a stored password is deliberately not reused: the move target is a new
            // connection whose credential the user must supply explicitly.
            host.Resolve<ISecretStore>().Set(
                new PostgresOptions { Host = "db.test.local", Username = "bookuser" }.AccountKey, "stored");
            Assert.False(mv.MoveCommand.CanExecute(null));

            var passwordBox = boxes.Single(b => b.PasswordChar == '•');
            window.TypeInto(passwordBox, "typed-secret");
            Assert.True(moveButton.IsEffectivelyEnabled);
            window.Close();
        });
    }

    [Fact]
    public async Task TargetWithExistingData_RequiresTheReplaceAcknowledgement()
    {
        var prober = Substitute.For<IPostgresConnectionProber>();
        prober.ProbeAsync(Arg.Any<PostgresOptions>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(ConnectionProbeResult.Succeeded("16.2", 42)); // reachable, already holds a library

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(prober));
            var (vm, window) = Open(host);
            var move = SelectMoveTab(window);
            var mv = vm.MoveLibrary;

            EnterPostgresTarget(window, move);
            var moveButton = move.ButtonFor(mv.MoveCommand);
            await ((IAsyncRelayCommand)move.ButtonFor(mv.CheckTargetCommand).Command!).ExecuteAsync(null);
            Ui.Pump();

            Assert.True(mv.TargetHasData);
            // The replace warning carries the actual record count, so the user knows what is at stake.
            Assert.Contains(move.Descendants<TextBlock>(),
                t => t.IsVisible && t.Text == mv.TargetHasDataWarning && t.Text.Contains("42"));
            var acknowledge = move.Descendants<CheckBox>()[0]; // acknowledge-replace, then switch-active — in tree order
            Assert.True(acknowledge.IsVisible);
            Assert.False(moveButton.IsEffectivelyEnabled); // data would be replaced — needs the acknowledgement

            acknowledge.IsChecked = true;
            Ui.Pump();
            Assert.True(moveButton.IsEffectivelyEnabled);

            acknowledge.IsChecked = false;
            Ui.Pump();
            Assert.False(moveButton.IsEffectivelyEnabled);
            window.Close();
        });
    }

    [Fact]
    public async Task SwitchingTargetBackend_ResetsTheCheck_AndSwapsTheDefaultPort()
    {
        var prober = Substitute.For<IPostgresConnectionProber>();
        prober.ProbeAsync(Arg.Any<PostgresOptions>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(ConnectionProbeResult.Succeeded("16.2", 0));

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(prober));
            var (vm, window) = Open(host);
            var move = SelectMoveTab(window);
            var mv = vm.MoveLibrary;

            EnterPostgresTarget(window, move);
            await ((IAsyncRelayCommand)move.ButtonFor(mv.CheckTargetCommand).Command!).ExecuteAsync(null);
            Ui.Pump();
            Assert.True(mv.MoveCommand.CanExecute(null));

            move.Descendants<RadioButton>()[2].IsChecked = true; // MySQL
            Ui.Pump();

            var boxes = move.Descendants<TextBox>();
            Assert.Equal("3306", boxes[1].Text); // untouched default port follows the engine
            Assert.False(mv.TargetChecked); // the content check must be redone against the new engine
            Assert.False(move.ButtonFor(mv.MoveCommand).IsEffectivelyEnabled);
            window.Close();
        });
    }

    [Fact]
    public async Task OptimizeAndRepair_HoldsBothActionsWhileItRuns_AndLogsEachStepTheBackupAndWhatItOptimized()
    {
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        var finish = new TaskCompletionSource<MaintenanceRepairResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        maintenance.OptimizeAndRepairAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>(), Arg.Any<IProgress<string>?>())
            .Returns(call =>
            {
                call.ArgAt<IProgress<MaintenanceStep>?>(1)!.Report(MaintenanceStep.SafetyBackup);
                call.ArgAt<IProgress<string>?>(2)!.Report("safety-backup.db");
                call.ArgAt<IProgress<MaintenanceStep>?>(1)!.Report(MaintenanceStep.Vacuum);
                return finish.Task;
            });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var (vm, window) = Open(host);
            var repairButton = window.ButtonFor(vm.OptimizeAndRepairCommand);
            var checkButton = window.ButtonFor(vm.RunCheckCommand);

            var running = ((IAsyncRelayCommand)repairButton.Command!).ExecuteAsync(null);
            // The steps are reported before the result, so they are in the log before it completes.
            await Ui.PumpUntil(() => vm.LogText.Contains(MaintenanceText.Describe(MaintenanceStep.Vacuum)),
                TestContext.Current.CancellationToken);
            Assert.False(repairButton.IsEffectivelyEnabled);
            Assert.False(checkButton.IsEffectivelyEnabled);

            finish.SetResult(new MaintenanceRepairResult(true, "safety-backup.db", 2048, 1024, null)
            {
                TablesOptimized = ["Book", "Person"],
            });
            await running;

            Assert.Equal(
            [
                MaintenanceText.Describe(MaintenanceStep.SafetyBackup),
                string.Format(Resources.Maintenance_SafetyBackupSaved, "safety-backup.db"),
                MaintenanceText.Describe(MaintenanceStep.Vacuum),
                Resources.Maintenance_RepairDone,
                string.Format(Resources.Maintenance_TablesOptimized, 2),
                "  Book, Person",
            ], LogLines(vm));
            Assert.True(repairButton.IsEffectivelyEnabled);
            Assert.True(checkButton.IsEffectivelyEnabled);
            window.Close();
        });
    }

    [Fact]
    public async Task ARepairThatFails_SaysSoWithTheEnginesReason()
    {
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.OptimizeAndRepairAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>(), Arg.Any<IProgress<string>?>())
            .Returns(new MaintenanceRepairResult(false, null, 0, 0, "disk I/O error"));

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var (vm, window) = Open(host);

            await vm.OptimizeAndRepairCommand.ExecuteAsync(null);
            Ui.Pump();

            Assert.Equal([Resources.Maintenance_RepairFailed, "  disk I/O error"], LogLines(vm));
            window.Close();
        });
    }

    [Fact]
    public async Task ARepairCutOffAtATable_SaysItWasInterruptedThere_AndNamesTheTablesNotReached()
    {
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.OptimizeAndRepairAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>(), Arg.Any<IProgress<string>?>())
            .Returns(new MaintenanceRepairResult(false, null, 0, 0, null)
            {
                Interruption = new MaintenanceInterruption("Book", ["Loan", "Series"]),
            });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var (vm, window) = Open(host);

            await vm.OptimizeAndRepairCommand.ExecuteAsync(null);
            Ui.Pump();

            Assert.Equal(
                [
                    Resources.Maintenance_RepairInterrupted,
                    "  " + string.Format(Resources.Maintenance_RepairStoppedAtTable, "Book"),
                    "  " + string.Format(Resources.Maintenance_TablesNotReached, "Loan, Series"),
                ],
                LogLines(vm));
            window.Close();
        });
    }

    [Fact]
    public async Task ARepairCutOffAfterAnEarlierTableFailed_ShowsThatTablesErrorToo()
    {
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.OptimizeAndRepairAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>(), Arg.Any<IProgress<string>?>())
            .Returns(new MaintenanceRepairResult(false, null, 0, 0, "BatchQueue: damaged")
            {
                Interruption = new MaintenanceInterruption("Book", []),
            });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var (vm, window) = Open(host);

            await vm.OptimizeAndRepairCommand.ExecuteAsync(null);
            Ui.Pump();

            Assert.Equal(
                [
                    Resources.Maintenance_RepairInterrupted,
                    "  BatchQueue: damaged",
                    "  " + string.Format(Resources.Maintenance_RepairStoppedAtTable, "Book"),
                ],
                LogLines(vm));
            window.Close();
        });
    }

    [Fact]
    public async Task ACheckCutOffAtTheLastTable_SaysItWasInterruptedThere_AndListsNoTableNotReached()
    {
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.CheckIntegrityAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>())
            .Returns(new MaintenanceCheckResult(MaintenanceCheckStatus.Interrupted, ["Loan: OK"], [])
            {
                TablesChecked = ["Loan"],
                Interruption = new MaintenanceInterruption("Book", []),
            });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var (vm, window) = Open(host);

            await vm.RunCheckCommand.ExecuteAsync(null);
            Ui.Pump();

            Assert.Equal(
                [
                    Resources.Maintenance_Status_Interrupted,
                    string.Format(Resources.Maintenance_TablesChecked, 1),
                    "  Loan",
                    "  " + string.Format(Resources.Maintenance_CheckStoppedAtTable, "Book"),
                ],
                LogLines(vm));
            window.Close();
        });
    }

    [Theory]
    [InlineData(MaintenanceCheckStatus.IntegrityFailed)]
    [InlineData(MaintenanceCheckStatus.ForeignKeyViolations)]
    public async Task ACheckThatFindsDamage_ListsWhatItFound(MaintenanceCheckStatus status)
    {
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.CheckIntegrityAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>())
            .Returns(new MaintenanceCheckResult(status, ["page 4 is never used"], ["Book row 7: Publisher 3 missing"])
            {
                TablesChecked = ["Book"],
            });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var (vm, window) = Open(host);

            await vm.RunCheckCommand.ExecuteAsync(null);
            Ui.Pump();

            string[] found = status == MaintenanceCheckStatus.IntegrityFailed
                ? ["  • page 4 is never used", Resources.Maintenance_AdviseRestore]
                : ["  • Book row 7: Publisher 3 missing"];
            Assert.Equal(
                [MaintenanceText.Describe(status), string.Format(Resources.Maintenance_TablesChecked, 1), "  Book", .. found],
                LogLines(vm));
            window.Close();
        });
    }

    [Fact]
    public async Task AnEngineThatThrows_LeavesBothActionsUsableAndReportsTheFailure()
    {
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.CheckIntegrityAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>())
            .Returns<MaintenanceCheckResult>(_ => throw new InvalidOperationException("database is locked"));
        maintenance.OptimizeAndRepairAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>(), Arg.Any<IProgress<string>?>())
            .Returns<MaintenanceRepairResult>(_ => throw new InvalidOperationException("database is locked"));

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var (vm, window) = Open(host);

            await vm.RunCheckCommand.ExecuteAsync(null);
            await vm.OptimizeAndRepairCommand.ExecuteAsync(null);
            Ui.Pump();

            Assert.Equal([Resources.Maintenance_CheckFailed, Resources.Maintenance_RepairFailed], LogLines(vm));
            Assert.True(vm.RunCheckCommand.CanExecute(null));
            Assert.True(vm.OptimizeAndRepairCommand.CanExecute(null));
            window.Close();
        });
    }

    [Fact]
    public async Task NormalizeText_OverTheRealLibrary_ComposesATitle_LogsItByColumn_AndReloadsTheLists()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var messenger = new WeakReferenceMessenger();
        var listReloads = 0;
        var lookupReloads = 0;
        messenger.Register<BookSavedMessage>(this, (_, message) => listReloads += message.Value == 0 ? 1 : 0);
        messenger.Register<LookupsChangedMessage>(this, (_, _) => lookupReloads++);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton<IMessenger>(messenger));
            int bookId;
            var factory = host.Resolve<IDbContextFactory<BookDbContext>>();
            await using (var db = await factory.CreateDbContextAsync(cancellationToken))
            {
                var book = new Book { Title = "placeholder" };
                db.Books.Add(book);
                await db.SaveChangesAsync(cancellationToken);
                bookId = book.BookId;
                await db.Books.Where(b => b.BookId == bookId)
                    .ExecuteUpdateAsync(u => u.SetProperty(b => b.Title, "Fra\u030An"), cancellationToken);
            }
            var (vm, window) = Open(host);

            await ((IAsyncRelayCommand)window.ButtonFor(vm.NormalizeTextCommand).Command!).ExecuteAsync(null);
            Ui.Pump();

            var lines = LogLines(vm);
            Assert.Equal(MaintenanceText.Describe(MaintenanceStep.SafetyBackup), lines[0]);
            Assert.StartsWith(string.Format(Resources.Maintenance_SafetyBackupSaved, string.Empty), lines[1]);
            Assert.Equal(
            [
                MaintenanceText.Describe(MaintenanceStep.NormalizingText),
                Resources.Maintenance_NormalizeDone,
                Resources.Maintenance_NormalizedRows,
                "  Book.Title: 1",
            ], lines[2..]);
            await using (var db = await factory.CreateDbContextAsync(cancellationToken))
                Assert.Equal("Fr\u00E5n", (await db.Books.SingleAsync(b => b.BookId == bookId, cancellationToken)).Title);
            Assert.Equal((1, 1), (listReloads, lookupReloads));

            // A second run finds nothing left to do, and leaves the lists alone.
            vm.LogText = string.Empty;
            await vm.NormalizeTextCommand.ExecuteAsync(null);
            Ui.Pump();
            Assert.Equal(Resources.Maintenance_NormalizeNothing, LogLines(vm)[^1]);
            Assert.Equal((1, 1), (listReloads, lookupReloads));
            window.Close();
        });
    }

    // The four tests below script a service that reports its steps and returns at once, with the UI thread held while
    // it runs, so a step's line and the result's are queued back to back; nothing gives the step a head start.
    [Fact]
    public async Task ACheckThatReportsItsStepsAndReturnsAtOnce_LogsTheStepsBeforeItsResult()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var held = new HeldServiceCall();
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.CheckIntegrityAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>())
            .Returns(call =>
            {
                var progress = call.ArgAt<IProgress<MaintenanceStep>?>(1)!;
                progress.Report(MaintenanceStep.CheckingIntegrity);
                progress.Report(MaintenanceStep.CheckingForeignKeys);
                held.Returning();
                return new MaintenanceCheckResult(MaintenanceCheckStatus.Ok, [], []);
            });

        await RunUi(async () =>
        {
            // The order rests on the UI thread's context: the result's continuation and the reports share its queue.
            Assert.IsType<AvaloniaSynchronizationContext>(SynchronizationContext.Current);
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var (vm, window) = Open(host);

            await held.RunAsync(() => vm.RunCheckCommand.ExecuteAsync(null), cancellationToken);
            Ui.Pump();

            Assert.Equal(
            [
                MaintenanceText.Describe(MaintenanceStep.CheckingIntegrity),
                MaintenanceText.Describe(MaintenanceStep.CheckingForeignKeys),
                MaintenanceText.Describe(MaintenanceCheckStatus.Ok),
            ], LogLines(vm));
            window.Close();
        });
    }

    [Fact]
    public async Task ARepairThatReportsItsStepsAndReturnsAtOnce_LogsTheStepsAndTheBackupBeforeItsResult()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var held = new HeldServiceCall();
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.OptimizeAndRepairAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>(), Arg.Any<IProgress<string>?>())
            .Returns(call =>
            {
                var progress = call.ArgAt<IProgress<MaintenanceStep>?>(1)!;
                progress.Report(MaintenanceStep.SafetyBackup);
                call.ArgAt<IProgress<string>?>(2)!.Report("safety-backup.db");
                progress.Report(MaintenanceStep.Vacuum);
                held.Returning();
                return new MaintenanceRepairResult(true, "safety-backup.db", 2048, 1024, null);
            });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var (vm, window) = Open(host);

            await held.RunAsync(() => vm.OptimizeAndRepairCommand.ExecuteAsync(null), cancellationToken);
            Ui.Pump();

            Assert.Equal(
            [
                MaintenanceText.Describe(MaintenanceStep.SafetyBackup),
                string.Format(Resources.Maintenance_SafetyBackupSaved, "safety-backup.db"),
                MaintenanceText.Describe(MaintenanceStep.Vacuum),
                Resources.Maintenance_RepairDone,
            ], LogLines(vm));
            window.Close();
        });
    }

    [Fact]
    public async Task ATextPassThatReportsItsStepsAndReturnsAtOnce_LogsTheStepsAndTheBackupBeforeItsResult()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var held = new HeldServiceCall();
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.NormalizeTextAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>(), Arg.Any<IProgress<string>?>())
            .Returns(call =>
            {
                var progress = call.ArgAt<IProgress<MaintenanceStep>?>(1)!;
                progress.Report(MaintenanceStep.SafetyBackup);
                call.ArgAt<IProgress<string>?>(2)!.Report("safety-backup.db");
                progress.Report(MaintenanceStep.NormalizingText);
                held.Returning();
                return new TextNormalizationResult(true, "safety-backup.db", null);
            });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var (vm, window) = Open(host);

            await held.RunAsync(() => vm.NormalizeTextCommand.ExecuteAsync(null), cancellationToken);
            Ui.Pump();

            Assert.Equal(
            [
                MaintenanceText.Describe(MaintenanceStep.SafetyBackup),
                string.Format(Resources.Maintenance_SafetyBackupSaved, "safety-backup.db"),
                MaintenanceText.Describe(MaintenanceStep.NormalizingText),
                Resources.Maintenance_NormalizeNothing,
            ], LogLines(vm));
            window.Close();
        });
    }

    [Fact]
    public async Task AMoveThatReportsItsPhasesAndReturnsAtOnce_LogsTheLastPhaseBeforeMoveComplete()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var held = new HeldServiceCall();
        var prober = Substitute.For<IPostgresConnectionProber>();
        prober.ProbeAsync(Arg.Any<PostgresOptions>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(ConnectionProbeResult.Succeeded("16.2", 0));
        var picker = Substitute.For<IFilePickerService>();
        picker.PickFolderAsync(Arg.Any<string>()).Returns("backups");
        var backup = Substitute.For<IBackupService>();
        backup.BackupCsvArchiveAsync(Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<string?>(),
                Arg.Any<IProgress<ProgressUpdate<BackupProgressStep>>?>(), Arg.Any<bool>())
            .Returns("safety.zip");
        var target = Substitute.For<IMigrationTarget>();
        target.Factory.Returns(Substitute.For<IDbContextFactory<BookDbContext>>());
        target.Resync.Returns(Substitute.For<IIdentitySequenceResync>());
        var targetBuilder = Substitute.For<IMigrationTargetBuilder>();
        targetBuilder.BuildAsync(Arg.Any<DatabaseBackend>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(target);
        var migration = Substitute.For<ILibraryMigrationService>();
        migration.MigrateAsync(Arg.Any<IDbContextFactory<BookDbContext>>(), Arg.Any<IDbContextFactory<BookDbContext>>(),
                Arg.Any<IIdentitySequenceResync>(), Arg.Any<IProgress<MigrationProgress>?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var progress = call.ArgAt<IProgress<MigrationProgress>?>(3)!;
                progress.Report(new MigrationProgress(MigrationPhase.Finalizing, null, 0, 0));
                progress.Report(new MigrationProgress(MigrationPhase.Verifying, null, 0, 0));
                held.Returning();
                return new MigrationResult(MigrationOutcome.Completed, [new MigrationTableResult(MigrationTable.Book, 1, 1)], null, null);
            });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s =>
            {
                s.AddSingleton(prober);
                s.AddSingleton(picker);
                s.AddSingleton(backup);
                s.AddSingleton(targetBuilder);
                s.AddSingleton(migration);
            });
            var move = host.Resolve<MoveLibraryViewModel>();
            move.Host = "db.test.local";
            move.Username = "bookuser";
            move.Password = "typed-secret";
            move.SwitchActiveWhenDone = false;
            await move.CheckTargetCommand.ExecuteAsync(null);

            await held.RunAsync(() => move.MoveCommand.ExecuteAsync(null), cancellationToken);
            Ui.Pump();

            Assert.Equal(
            [
                string.Format(CultureInfo.CurrentCulture, Resources.MoveLibrary_SafetyBackupSaved, "safety.zip"),
                MigrationText.Describe(MigrationPhase.Finalizing),
                MigrationText.Describe(MigrationPhase.Verifying),
                Resources.MoveLibrary_Complete,
            ], move.LogText.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        });
    }

    [Fact]
    public async Task NormalizeText_NamesWhatItMerged_AndWhatItLeftAsItWas()
    {
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.NormalizeTextAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>(), Arg.Any<IProgress<string>?>())
            .Returns(new TextNormalizationResult(true, "safety-backup.db", null)
            {
                Columns = [new NormalizedColumn("Book", "Title", 3), new NormalizedColumn("Person", "DisplayName", 1)],
                Merged = [new NormalizationCollision("Publisher", "Fr\u00E5n Bok")],
                LeftAsIs = [new NormalizationCollision("Format", "Kart\u00E5ng")],
            });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var (vm, window) = Open(host);

            await vm.NormalizeTextCommand.ExecuteAsync(null);
            Ui.Pump();

            Assert.Equal(
            [
                Resources.Maintenance_NormalizeDone,
                Resources.Maintenance_NormalizedRows,
                "  Book.Title: 3",
                "  Person.DisplayName: 1",
                "  • " + string.Format(Resources.Maintenance_NormalizeMerged, "Publisher", "Fr\u00E5n Bok"),
                "  • " + string.Format(Resources.Maintenance_NormalizeLeftAsIs, "Format", "Kart\u00E5ng"),
            ], LogLines(vm));
            Assert.True(vm.NormalizeTextCommand.CanExecute(null));
            window.Close();
        });
    }

    [Fact]
    public async Task ATextPassThatMergesACollection_RefreshesTheCollectionSelector()
    {
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.NormalizeTextAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>(), Arg.Any<IProgress<string>?>())
            .Returns(new TextNormalizationResult(true, "safety-backup.db", null)
            {
                Merged = [new NormalizationCollision("Collection", "Sk\u00E5p")],
            });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var refreshes = 0;
            host.Resolve<IMessenger>().Register<CollectionsChangedMessage>(this, (_, _) => refreshes++);
            var (vm, window) = Open(host);

            await vm.NormalizeTextCommand.ExecuteAsync(null);
            Ui.Pump();

            Assert.Equal(1, refreshes);
            window.Close();
        });
    }

    [Fact]
    public async Task ATextPassThatFails_SaysNothingChanged_WithTheReason()
    {
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.NormalizeTextAsync(Arg.Any<CancellationToken>(), Arg.Any<IProgress<MaintenanceStep>?>(), Arg.Any<IProgress<string>?>())
            .Returns(new TextNormalizationResult(false, "safety-backup.db", "UNIQUE constraint failed: Book.Isbn"));

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var (vm, window) = Open(host);

            await vm.NormalizeTextCommand.ExecuteAsync(null);
            Ui.Pump();

            Assert.Equal([Resources.Maintenance_NormalizeFailed, "  UNIQUE constraint failed: Book.Isbn"], LogLines(vm));
            Assert.True(vm.RunCheckCommand.CanExecute(null));
            window.Close();
        });
    }

    private static string[] LogLines(MaintenanceViewModel vm) =>
        vm.LogText.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    private static (MaintenanceViewModel Vm, MaintenanceDialog Window) Open(TestHost host)
    {
        var vm = host.Resolve<MaintenanceViewModel>();
        var window = new MaintenanceDialog { DataContext = vm };
        window.Show();
        Ui.Pump();
        return (vm, window);
    }

    private static MoveLibraryView SelectMoveTab(MaintenanceDialog window)
    {
        window.Find<TabControl>().SelectedIndex = 2;
        Ui.Pump();
        return window.Find<MoveLibraryView>();
    }

    /// <summary>Types a complete PostgreSQL target (host, username, password) into the real boxes.</summary>
    private static void EnterPostgresTarget(MaintenanceDialog window, MoveLibraryView move)
    {
        var boxes = move.Descendants<TextBox>(); // Host, Port, Database, Username, Password, progress log — in tree order
        window.TypeInto(boxes[0], "db.test.local");
        window.TypeInto(boxes[3], "bookuser");
        window.TypeInto(boxes.Single(b => b.PasswordChar == '•'), "typed-secret");
    }
}
