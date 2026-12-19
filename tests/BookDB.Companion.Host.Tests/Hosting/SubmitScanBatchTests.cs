using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Contracts;
using BookDB.Logic.Companion;
using Grpc.Core;
using ProtoBuf.Grpc;
using Xunit;

namespace BookDB.Companion.Host.Tests.Hosting;

/// <summary>
/// The upload half of the streaming protocol, over the wire: headers open items, images follow, and an
/// item is stored only once it is complete — so a stream that stops mid-item leaves that item unwritten.
/// </summary>
public sealed class SubmitScanBatchTests
{
    private static ScanUpload Header(string itemId, string isbn, string? batchId = null)
        => new() { ClientItemId = itemId, BatchId = batchId ?? "", Header = new ScanItemHeader { Isbn = isbn } };

    private static ScanUpload Image(string itemId, ScanImageType type, params byte[] jpeg)
        => new() { ClientItemId = itemId, Image = new ScanImage { Type = type, Jpeg = jpeg } };

    private static async IAsyncEnumerable<ScanUpload> Stream(params ScanUpload[] uploads)
    {
        foreach (var upload in uploads)
        {
            yield return upload;
            await Task.Yield();
        }
    }

    private static async Task<IBookScannerService> ConnectedAsync(CompanionHostHarness harness)
    {
        await harness.StartAsync();
        var client = harness.ConnectWith(harness.CreatePayload());
        await client.ClaimDeviceAsync(new ClaimDeviceRequest { DeviceName = "Phone" });
        return client;
    }

    [Fact]
    public async Task EachCompletedItemIsTakenIntoTheLibrary()
    {
        await using var harness = new CompanionHostHarness();
        var client = await ConnectedAsync(harness);

        var result = await client.SubmitScanBatchAsync(Stream(
            Header("a", "9780306406157", "batch-1"),
            Image("a", ScanImageType.FrontCover, 1, 2),
            Header("b", "9789100120115"),
            Image("b", ScanImageType.FrontCover, 3, 4)));

        Assert.Equal("batch-1", result.BatchId);
        Assert.Equal(2, result.AcceptedItems);
        Assert.Equal(2, harness.Intake.Taken.Count);
        Assert.Equal("9780306406157", harness.Intake.Taken[0].Isbn);
        Assert.Equal([1, 2], harness.Intake.Taken[0].Images.Single().Jpeg);
    }

    [Fact]
    public async Task AllOfAnItemsImagesArriveGroupedUnderIt()
    {
        await using var harness = new CompanionHostHarness();
        var client = await ConnectedAsync(harness);

        await client.SubmitScanBatchAsync(Stream(
            Header("a", "9780306406157"),
            Image("a", ScanImageType.FrontCover, 1),
            Image("a", ScanImageType.BackCover, 2),
            Image("a", ScanImageType.Spine, 3)));

        var item = Assert.Single(harness.Intake.Taken);
        Assert.Equal(
            [BookImageType(ScanImageType.FrontCover), BookImageType(ScanImageType.BackCover), BookImageType(ScanImageType.Spine)],
            item.Images.Select(i => i.ImageTypeId));

        static int BookImageType(ScanImageType type) => (int)type;
    }

    [Fact]
    public async Task AnItemMayBeSubmittedFromItsIsbnAlone()
    {
        await using var harness = new CompanionHostHarness();
        var client = await ConnectedAsync(harness);

        var result = await client.SubmitScanBatchAsync(Stream(Header("a", "9780306406157")));

        Assert.Equal(1, result.AcceptedItems);
        Assert.Empty(Assert.Single(harness.Intake.Taken).Images);
    }

    [Fact]
    public async Task TheServerMintsABatchIdWhenThePhoneDidNotNameOne()
    {
        await using var harness = new CompanionHostHarness();
        var client = await ConnectedAsync(harness);

        var result = await client.SubmitScanBatchAsync(Stream(Header("a", "9780306406157")));

        Assert.False(string.IsNullOrEmpty(result.BatchId));
    }

    [Fact]
    public async Task AnEmptyUploadTakesNothingIn()
    {
        await using var harness = new CompanionHostHarness();
        var client = await ConnectedAsync(harness);

        var result = await client.SubmitScanBatchAsync(Stream());

        Assert.Equal(0, result.AcceptedItems);
        Assert.Empty(harness.Intake.Taken);
    }

    [Fact]
    public async Task AnImageBeforeItsHeaderIsRejected()
    {
        await using var harness = new CompanionHostHarness();
        var client = await ConnectedAsync(harness);

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await client.SubmitScanBatchAsync(Stream(Image("a", ScanImageType.FrontCover, 1))));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Empty(harness.Intake.Taken);
    }

    [Fact]
    public async Task AFailedItemDoesNotCountAsAccepted()
    {
        await using var harness = new CompanionHostHarness();
        harness.Intake.Handle = item => new CompanionIntakeResult(
            item.ClientItemId, CompanionIntakeOutcome.Failed, null, null, CompanionIntakeFailure.InvalidIsbn);
        var client = await ConnectedAsync(harness);

        var result = await client.SubmitScanBatchAsync(Stream(Header("a", "not-an-isbn")));

        Assert.Equal(0, result.AcceptedItems);
    }

    [Fact]
    public async Task AnItemIsNotTakenInUntilItsLastImageHasArrived()
    {
        await using var harness = new CompanionHostHarness();
        var client = await ConnectedAsync(harness);

        // The first item must not be finalized until the second item's header proves it is complete.
        await client.SubmitScanBatchAsync(Stream(
            Header("a", "9780306406157"),
            Image("a", ScanImageType.FrontCover, 1),
            Image("a", ScanImageType.BackCover, 2),
            Header("b", "9789100120115")));

        Assert.Equal(2, harness.Intake.Taken.Count);
        Assert.Equal(2, harness.Intake.Taken[0].Images.Count);
    }

    /// <summary>
    /// A phone that sends, goes quiet for longer than the desktop is willing to wait, and only then sends
    /// again. The stream stays open throughout, so nothing about the transport ends the call — which is
    /// what a link that has died with neither end noticing looks like from the desktop. The wait takes no
    /// cancellation token on purpose: the failure being pinned has to come from the desktop, and a test
    /// that can cancel its own stream would pass on its own doing.
    /// </summary>
    private static async IAsyncEnumerable<ScanUpload> StreamAcrossAStall(
        ScanUpload before, TimeSpan stall, ScanUpload after)
    {
        yield return before;
        await Task.Delay(stall);
        yield return after;
    }

    [Fact]
    public async Task AnUploadThatStopsSendingIsFaultedRatherThanWaitedOut()
    {
        await using var harness = new CompanionHostHarness(uploadStallTimeout: TimeSpan.FromSeconds(2));
        var client = await ConnectedAsync(harness);

        // The gap is the whole test: without the host's own bound the late message is simply accepted and
        // the call succeeds, which is what an unbounded read does with a phone that went away for good.
        // What the sender sees of the refusal is not the server's status — the call is already gone by the
        // time it writes again, so it gets IncompleteSendRpcException rather than DeadlineExceeded. The
        // guarantee is that the call fails, as with an oversized frame below.
        await Assert.ThrowsAnyAsync<Exception>(async () =>
            await client.SubmitScanBatchAsync(StreamAcrossAStall(
                Header("a", "9780306406157", "batch-1"),
                TimeSpan.FromSeconds(8),
                Header("b", "9789100120115", "batch-1"))));

        // The header opened an item and nothing completed it, so the rule that a partial item is never
        // stored has to survive a stall as well as a clean disconnect.
        Assert.Empty(harness.Intake.Taken);
    }

    [Fact]
    public async Task AnUploadStillMovingIsNotFaultedByTheStallBound()
    {
        await using var harness = new CompanionHostHarness(uploadStallTimeout: TimeSpan.FromSeconds(2));
        var client = await ConnectedAsync(harness);

        // Each gap is under the bound while the upload as a whole runs well past it: the watchdog is armed
        // per message, so a slow phone that keeps sending must never be mistaken for one that stopped.
        static async IAsyncEnumerable<ScanUpload> Dawdling()
        {
            foreach (var itemId in new[] { "a", "b", "c" })
            {
                await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
                yield return Header(itemId, "9780306406157", "batch-1");
            }
        }

        var result = await client.SubmitScanBatchAsync(Dawdling());

        Assert.Equal(3, result.AcceptedItems);
    }

    [Fact]
    public async Task AnOversizedFrameIsRefusedWithoutTakingTheItemIn()
    {
        // This test is the one that hung the 4.0 cut for nineteen minutes: the frame is refused mid-stream,
        // the flow-control window never reopens, and the writer below parks on it. The client-side bound
        // was already here when a dump caught the process hung anyway — cancelling a call cannot abort a
        // write that is already wedged, so only the host can break it. Hence the short host bound: the
        // deadlock resolves in seconds instead of waiting out the production two minutes.
        await using var harness = new CompanionHostHarness(uploadStallTimeout: TimeSpan.FromSeconds(5));
        var client = await ConnectedAsync(harness);
        byte[] huge = new byte[5 * 1024 * 1024];

        // What the sender sees of the refusal is not guaranteed. It may arrive as a send failure wrapping
        // ResourceExhausted, or the write may never complete at all, which is why the phone bounds its own
        // wait rather than trusting the transport to report it. Guaranteed, and what this pins: the call
        // never succeeds, and the item is never taken in.
        using var bounded = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var call = client.SubmitScanBatchAsync(
            Stream(Header("a", "9780306406157"), Image("a", ScanImageType.FrontCover, huge)),
            new CallContext(new CallOptions(cancellationToken: bounded.Token))).AsTask();

        // The token alone is not a bound. Dumps of runs that hung here show the call still pending minutes
        // after the token fired, with nothing left that could ever complete it, so the await never returned
        // and the harness below was never disposed. A timer-driven wait always returns; a call that never
        // finishes has not succeeded either, which is all this test claims.
        await Assert.ThrowsAnyAsync<Exception>(() => call.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));

        Assert.Empty(harness.Intake.Taken);
    }
}
