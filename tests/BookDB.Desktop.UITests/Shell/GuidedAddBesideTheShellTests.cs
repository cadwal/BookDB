using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.Shell;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using BookDB.Logic.Cataloguing;
using BookDB.MetadataSources.Services;
using BookDB.Models.Entities;
using BookDB.Models.Metadata;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Shell;

/// <summary>
/// The guided add uses the queue the phone's books go through, with the main window listening. Its dialog tells the
/// outcome and runs the review itself, so the main window raises no notice and starts no second review for it.
/// </summary>
public class GuidedAddBesideTheShellTests : HeadlessTest
{
    private const string Isbn = "9780451526538";

    private sealed class FakeLookupService(params BookMetadata[] results) : IMetadataLookupService
    {
        /// <summary>Set to hold the lookup until the test lets it go.</summary>
        public Task Held { get; init; } = Task.CompletedTask;

        public async Task<MetadataLookupResult> FetchAllSourcesAsync(string isbn, CancellationToken ct = default)
        {
            await Held.WaitAsync(ct);
            return new MetadataLookupResult(results, SourcesQueried: 1, SourcesFailed: 0);
        }
    }

    private static readonly BookMetadata Found =
        new(Title: "1984", Subtitle: null, Authors: ["George Orwell"], Publisher: null, PubDate: null, Language: null,
            Isbn: Isbn, Pages: null, Description: null, CoverImageUrl: null, Series: null, SeriesNumber: null,
            SourceName: "GoogleBooks");

    private sealed record Scene(TestHost Host, MainWindow Main, AddBookIdentifyViewModel GuidedAdd, Task RunEnded, object Listener)
    {
        public MainWindowViewModel Shell => (MainWindowViewModel)Main.DataContext!;

        public void Close()
        {
            Host.Resolve<IWindowService>().CloseAllSecondaryWindows();
            Main.Close();
        }
    }

    private static TestHost NewHost(FakeLookupService lookup, IBatchReviewRunner? runner = null) => TestHost.Create(services =>
    {
        services.AddSingleton<IMessenger>(new WeakReferenceMessenger());
        services.AddSingleton<IMetadataLookupService>(lookup);
        if (runner is not null) services.AddSingleton(runner);
    });

    private static async Task<Scene> ArrangeAsync(TestHost host)
    {
        var main = host.Resolve<MainWindow>();
        await ((MainWindowViewModel)main.DataContext!).InitializeAsync();
        main.Show();
        Ui.Pump();

        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // The messenger holds its recipients weakly, so the scene keeps this one.
        var listener = new object();
        host.Resolve<IMessenger>().Register<object, BatchQueueProgressMessage>(listener, (_, message) =>
        {
            if (!message.IsRunning) ended.TrySetResult();
        });

        var guidedAdd = host.Resolve<AddBookIdentifyViewModel>();
        guidedAdd.Initialize(null);
        guidedAdd.CloseDialog = _ => { };
        guidedAdd.IsbnText = Isbn;
        return new Scene(host, main, guidedAdd, ended.Task, listener);
    }

    [Fact]
    public async Task ALookupThatFindsNothing_RaisesNoNoticeOfThePhonesBooks()
    {
        await RunUi(async () =>
        {
            using var host = NewHost(new FakeLookupService());
            var scene = await ArrangeAsync(host);

            await scene.GuidedAdd.LookUpCommand.ExecuteAsync(null);
            await scene.RunEnded.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Ui.Pump();

            Assert.True(scene.GuidedAdd.HasFailure);
            Assert.False(scene.Shell.ShowNotIdentifiedNotice);

            scene.Close();
        });
    }

    [Fact]
    public async Task ABookFound_IsReviewedOnce_AlsoWithAnotherBookWaiting()
    {
        await RunUi(async () =>
        {
            var ct = TestContext.Current.CancellationToken;
            var reviewing = new TaskCompletionSource<BatchReviewOutcome>();
            var runner = Substitute.For<IBatchReviewRunner>();
            runner.ReviewItemAsync(Arg.Any<BatchQueueItem>(), Arg.Any<int?>()).Returns(reviewing.Task);
            using var host = NewHost(new FakeLookupService(Found), runner);
            var scene = await ArrangeAsync(host);

            var guidedAdd = scene.GuidedAdd.LookUpCommand.ExecuteAsync(null);
            await scene.RunEnded.WaitAsync(TimeSpan.FromSeconds(10), ct);
            await Ui.PumpUntil(() => runner.ReceivedCalls().Any(), ct);
            Ui.Pump();

            Assert.Single(runner.ReceivedCalls());

            // A book from the phone asks for its review while the guided add's is still open.
            var queue = host.Resolve<BatchQueueService>();
            var phones = await queue.EnqueueAsync("9780441013593", bookId: null, ct: ct);
            await queue.UpdateStatusAsync(phones.BatchQueueItemId, BatchStatus.PendingReview,
                JsonSerializer.Serialize(new BatchReviewPayload([Found], null)), ct: ct);
            host.Resolve<IMessenger>().Send(
                new BatchQueueProgressMessage { Current = 1, Total = 1, IsRunning = false, ToReviewCount = 1 });
            await Ui.PumpUntil(() => runner.ReceivedCalls().Count() >= 2, ct);
            reviewing.SetResult(BatchReviewOutcome.Skipped);
            await guidedAdd;
            Ui.Pump();

            Assert.Equal(
                new[] { Isbn, phones.Isbn },
                runner.ReceivedCalls().Select(call => ((BatchQueueItem)call.GetArguments()[0]!).Isbn));

            scene.Close();
        });
    }

    [Fact]
    public async Task ALookupTheUserLeft_IsReportedAsAnUnwatchedOne()
    {
        await RunUi(async () =>
        {
            var ct = TestContext.Current.CancellationToken;
            var release = new TaskCompletionSource();
            using var host = NewHost(new FakeLookupService { Held = release.Task });
            var scene = await ArrangeAsync(host);

            var leaving = Substitute.For<IWindowService>();
            leaving.ShowConfirmAsync(default!, default!).ReturnsForAnyArgs(true);
            var guidedAdd = new AddBookIdentifyViewModel(
                host.Resolve<BatchQueueService>(), host.Resolve<IBatchQueueProcessor>(), host.Resolve<IBookMetadataService>(),
                leaving, host.Resolve<IBatchReviewRunner>(), host.Resolve<IMessenger>()) { IsbnText = Isbn };
            var lookup = guidedAdd.LookUpCommand.ExecuteAsync(null);
            await Ui.PumpUntil(() => guidedAdd.IsRunning, ct);
            Assert.True(await guidedAdd.ConfirmCloseAsync());
            await lookup;

            release.SetResult();
            await scene.RunEnded.WaitAsync(TimeSpan.FromSeconds(10), ct);
            Ui.Pump();

            Assert.True(scene.Shell.ShowNotIdentifiedNotice);

            scene.Close();
        });
    }
}
