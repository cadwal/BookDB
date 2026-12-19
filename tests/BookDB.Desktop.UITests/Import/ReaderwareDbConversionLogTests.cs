using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Import;
using BookDB.Desktop.UITests.Harness;
using BookDB.Logic.Import;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Import;

/// <summary>
/// The Readerware database conversion's log: every line the tool reports is in it by the time the dialog says the
/// conversion is complete.
/// </summary>
public class ReaderwareDbConversionLogTests : HeadlessTest
{
    [Fact]
    public async Task AConversionThatReportsAndReturnsAtOnce_HasItsLinesLoggedWhenItSaysComplete()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var held = new HeldServiceCall();
        var exportService = Substitute.For<IReaderwareDbExportService>();
        // Reports and returns at once, with the UI thread held, so the lines and the result are queued back to back.
        exportService.ExportAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IProgress<string>?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var log = call.ArgAt<IProgress<string>?>(3)!;
                log.Report("Exporting READERWARE");
                log.Report("Exported 1 table");
                held.Returning();
                return new ReaderwareExportResult
                {
                    Failure = ReaderwareExportFailure.None,
                    OutputDirectory = "C:/fake/out",
                    ExportedTables = ["READERWARE"],
                };
            });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(exportService));
            var vm = host.Resolve<ReaderwareDbImportViewModel>();
            await vm.InitializeAsync(cancellationToken);
            vm.DatabasePath = "C:/fake/rw4";
            string? logWhenComplete = null;
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ReaderwareDbImportViewModel.IsComplete) && vm.IsComplete)
                    logWhenComplete = vm.LogText;
            };

            await held.RunAsync(() => vm.ConvertCommand.ExecuteAsync(null), cancellationToken);
            Ui.Pump();

            Assert.NotNull(logWhenComplete);
            Assert.Equal(
                ["Exporting READERWARE", "Exported 1 table"],
                logWhenComplete.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        });
    }
}
