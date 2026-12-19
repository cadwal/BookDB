using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using BookDB.Logic.Cataloguing;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Cataloguing;

/// <summary>
/// The batch-queue window's view model driven through a whole run, over the real queue in a real database: the
/// processor that would do the lookups is a fake, so the run's progress arrives as the processor's own messages
/// and its outcome is written to the queue as the processor would write it.
/// </summary>
public class BatchQueueFlowTests : HeadlessTest
{
    private const string FirstIsbn = "9780441013593";
    private const string SecondIsbn = "9780451526538";
    private const string ThirdIsbn = "9780547928227";

    private readonly IBatchQueueProcessor _processor = Substitute.For<IBatchQueueProcessor>();
    private readonly IWindowService _windows = Substitute.For<IWindowService>();

    private TestHost CreateHost() => TestHost.Create(s =>
    {
        s.AddSingleton(_processor);
        s.AddSingleton(_windows);
        // Its own messenger: progress messages from another test on the same dispatcher must not reach this run.
        s.AddSingleton<IMessenger>(new WeakReferenceMessenger());
    });

    [Fact]
    public async Task ARunFromStartToClose_DrivesTheProcessorAndShowsWhatBecameOfEachItem()
    {
        await RunUi(async () =>
        {
            using var host = CreateHost();
            var queue = host.Resolve<BatchQueueService>();
            var viewModel = host.Resolve<BatchQueueWindowViewModel>();
            var closed = false;
            viewModel.CloseWindow = () => closed = true;

            await viewModel.StartBatchAsync([FirstIsbn, SecondIsbn, ThirdIsbn]);

            await _processor.Received(1).EnqueueAsync(
                Arg.Is<IReadOnlyList<BatchQueueItem>>(items => items.Count == 3), Arg.Any<bool>());
            Assert.True(viewModel.IsRunning);
            Assert.False(viewModel.IsIdle);
            Assert.True(viewModel.PauseCommand.CanExecute(null));
            Assert.False(viewModel.ResumeCommand.CanExecute(null));

            await viewModel.PauseCommand.ExecuteAsync(null);
            await _processor.Received(1).PauseAsync();
            Assert.False(viewModel.PauseCommand.CanExecute(null));
            Assert.True(viewModel.ResumeCommand.CanExecute(null));

            viewModel.ResumeCommand.Execute(null);
            _processor.Received(1).Resume();
            Assert.True(viewModel.PauseCommand.CanExecute(null));

            host.Resolve<IMessenger>().Send(new BatchQueueProgressMessage
            {
                Current = 1,
                Total = 3,
                CurrentIsbn = SecondIsbn,
                IsRunning = true,
                StatusCode = BatchProgressStatus.QueryingSources,
            });
            Ui.Pump();

            Assert.Equal(100.0 / 3, viewModel.ProgressPercent, 3);
            Assert.Equal(string.Format(Localization.Resources.BatchQueue_ProgressCounts, 1, 3), viewModel.ProgressText);
            Assert.Equal(BatchQueueWindowViewModel.DescribeStatus(BatchProgressStatus.QueryingSources, SecondIsbn, 0),
                viewModel.StatusText);

            // What the processor wrote before the user cancelled: one saved, one failed, one never reached.
            var items = await queue.GetItemsByStatusAsync(BatchStatus.Pending);
            var first = items.Single(i => i.Isbn == FirstIsbn);
            var second = items.Single(i => i.Isbn == SecondIsbn);
            await queue.UpdateStatusAsync(first.BatchQueueItemId, BatchStatus.Done, null);
            await queue.UpdateStatusAsync(second.BatchQueueItemId, BatchStatus.Failed, null,
                nameof(BatchFailureReason.NetworkError));

            Assert.True(viewModel.ShouldGuardClose);
            await viewModel.CancelCommand.ExecuteAsync(null);

            await _processor.Received(1).CancelBatchAsync();
            Assert.False(viewModel.IsRunning);
            Assert.True(viewModel.IsComplete);
            Assert.Equal(string.Empty, viewModel.StatusText);
            Assert.Equal(1, viewModel.SavedCount);
            Assert.Equal(1, viewModel.NotFoundCount);
            var reason = Assert.Single(viewModel.FailureReasons);
            Assert.Equal(new FailureReasonCount(Localization.Resources.BatchQueue_Failure_NetworkError, 1), reason);

            Assert.False(viewModel.ShouldGuardClose);
            Assert.True(await viewModel.ConfirmCloseAsync());

            await viewModel.CloseCommand.ExecuteAsync(null);

            Assert.True(closed);
            Assert.Empty(await queue.GetItemsByStatusAsync(BatchStatus.Done));
            Assert.Empty(await queue.GetItemsByStatusAsync(BatchStatus.Failed));
            Assert.Single(await queue.GetItemsByStatusAsync(BatchStatus.Pending));
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClosingWhileARunIsGoing_AsksFirstAndPausesTheRunOnlyWhenTheUserAgrees(bool userAgrees)
    {
        await RunUi(async () =>
        {
            using var host = CreateHost();
            _windows.ShowBatchShutdownWarningAsync().Returns(Task.FromResult<bool?>(userAgrees));
            var viewModel = host.Resolve<BatchQueueWindowViewModel>();

            await viewModel.StartBatchAsync([FirstIsbn]);

            Assert.Equal(userAgrees, await viewModel.ConfirmCloseAsync());

            await _windows.Received(1).ShowBatchShutdownWarningAsync();
            if (userAgrees) await _processor.Received(1).PauseAsync();
            else await _processor.DidNotReceive().PauseAsync();
        });
    }

    [Fact]
    public async Task AddingToARunningBatch_KeepsItsProgress_AndAskingForBooksJustCataloguedShowsTheSummaryOnlyWhenIdle()
    {
        await RunUi(async () =>
        {
            using var host = CreateHost();
            var viewModel = host.Resolve<BatchQueueWindowViewModel>();

            await viewModel.StartBatchAsync([FirstIsbn]);
            host.Resolve<IMessenger>().Send(new BatchQueueProgressMessage { Current = 1, Total = 2, IsRunning = true });
            Ui.Pump();

            // An append onto the live run leaves the counts for the progress messages to carry.
            await viewModel.StartBatchAsync([SecondIsbn]);
            Assert.Equal(1, viewModel.ProcessedCount);
            Assert.Equal(2, viewModel.TotalCount);

            // Both just catalogued, so asking for them again enqueues nothing, and a running batch must not read as
            // complete because of it.
            var queue = host.Resolve<BatchQueueService>();
            foreach (var item in await queue.GetItemsByStatusAsync(BatchStatus.Pending))
                await queue.UpdateStatusAsync(item.BatchQueueItemId, BatchStatus.Done, null);

            await viewModel.StartBatchAsync([FirstIsbn, SecondIsbn]);
            Assert.True(viewModel.IsRunning);
            Assert.False(viewModel.IsComplete);
            await _processor.Received(2).EnqueueAsync(
                Arg.Any<IReadOnlyList<BatchQueueItem>>(), Arg.Any<bool>());

            // The run ends; the same duplicate request now shows the stored summary.
            host.Resolve<IMessenger>().Send(new BatchQueueProgressMessage { Current = 2, Total = 2, IsRunning = false });
            Ui.Pump();
            viewModel.ResetStats();
            Assert.True(viewModel.IsIdle);

            await viewModel.StartBatchAsync([FirstIsbn]);
            Assert.True(viewModel.IsComplete);
            Assert.False(viewModel.IsRunning);
            Assert.Equal(2, viewModel.SavedCount);
        });
    }

    [Fact]
    public async Task RecataloguingABookWithoutAnIsbn_QueuesTheGivenIsbnAgainstThatBook()
    {
        await RunUi(async () =>
        {
            using var host = CreateHost();
            var viewModel = host.Resolve<BatchQueueWindowViewModel>();
            var bookId = (await SeedData.AddBookAsync(host, "No ISBN on record")).BookId;

            await viewModel.StartRecatalogAsync(bookId, FirstIsbn);

            await _processor.Received(1).EnqueueAsync(
                Arg.Is<IReadOnlyList<BatchQueueItem>>(items =>
                    items.Count == 1 && items[0].BookId == bookId && items[0].Isbn == FirstIsbn),
                Arg.Any<bool>());
            Assert.True(viewModel.IsRunning);
        });
    }
}
