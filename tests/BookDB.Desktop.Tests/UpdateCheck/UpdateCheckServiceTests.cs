using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.UpdateCheck;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Desktop.Tests.UpdateCheck;

public class UpdateCheckServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 21, 12, 0, 0, TimeSpan.Zero);

    private static UpdateVersion V(string s) { UpdateVersion.TryParse(s, out var v); return v; }

    private sealed class FakeStore(UpdateCheckState state) : IUpdateCheckStateStore
    {
        public UpdateCheckState State = state;
        public UpdateCheckState Load() => State;
        public void Save(UpdateCheckState s) => State = s;
    }

    private sealed class FakeSource(UpdateVersion? version) : IReleaseVersionSource
    {
        public int Calls;
        public Task<UpdateVersion?> GetLatestStableAsync(CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(version);
        }
    }

    private sealed class FakeChannel(InstallChannel channel) : IInstallChannelProvider
    {
        public InstallChannel Current => channel;
    }

    private static UpdateCheckService Make(
        string current, FakeStore store, FakeSource source,
        InstallChannel channel = InstallChannel.GitHub, DateTimeOffset? now = null,
        Action<InstallChannel>? onSelect = null, bool enabled = true)
        => new(
            V(current), new FakeChannel(channel), () => enabled, store,
            ch => { onSelect?.Invoke(ch); return source; },
            () => now ?? Now,
            NullLogger<UpdateCheckService>.Instance);

    [Fact]
    public async Task WeekNotElapsed_UsesCachedState_WithoutHittingTheNetwork()
    {
        var store = new FakeStore(new UpdateCheckState(Now.AddDays(-1), "3.2.0"));
        var source = new FakeSource(V("9.9.9"));

        var status = await Make("3.1.0", store, source).CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, source.Calls);            // network not touched inside the weekly window
        Assert.True(status.IsUpdateAvailable);
        Assert.Equal(V("3.2.0"), status.Latest);  // from cache, not the source
    }

    [Fact]
    public async Task RunningVersionCaughtUp_HidesImmediately_FromCachedState()
    {
        var store = new FakeStore(new UpdateCheckState(Now.AddDays(-1), "3.1.0"));
        var source = new FakeSource(V("3.1.0"));

        var status = await Make("3.1.0", store, source).CheckAsync(TestContext.Current.CancellationToken);

        Assert.False(status.IsUpdateAvailable); // cleared the moment the running version matches
        Assert.Equal(0, source.Calls);
    }

    [Fact]
    public async Task WeekElapsed_FetchesLatest_AndPersistsIt()
    {
        var store = new FakeStore(new UpdateCheckState(LastCheckUtc: null));
        var source = new FakeSource(V("3.2.0"));

        var status = await Make("3.1.0", store, source).CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, source.Calls);
        Assert.True(status.IsUpdateAvailable);
        Assert.Equal("3.2.0", store.State.LastSeenLatest);
        Assert.Equal(Now, store.State.LastCheckUtc);
    }

    [Fact]
    public async Task WeekElapsed_SourceFails_RecordsAttempt_KeepsPreviousLatest()
    {
        var store = new FakeStore(new UpdateCheckState(Now.AddDays(-8), "3.2.0"));
        var source = new FakeSource(version: null);

        var status = await Make("3.1.0", store, source).CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, source.Calls);
        Assert.True(status.IsUpdateAvailable);              // still known-available from cache
        Assert.Equal("3.2.0", store.State.LastSeenLatest);  // prior latest preserved
        Assert.Equal(Now, store.State.LastCheckUtc);        // attempt recorded → no re-hit next launch
    }

    [Fact]
    public async Task PassesDetectedChannel_ToTheSourceSelector()
    {
        var store = new FakeStore(new UpdateCheckState(LastCheckUtc: null));
        var source = new FakeSource(V("3.2.0"));
        InstallChannel? selected = null;

        await Make("3.1.0", store, source, channel: InstallChannel.Winget, onSelect: c => selected = c).CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal(InstallChannel.Winget, selected);
    }

    /// <summary>
    /// A Store install is updated by the Store: no source is asked, and a newer version an earlier zip run
    /// cached in the shared state file raises no indicator, which would point the user away from the Store.
    /// </summary>
    [Fact]
    public async Task StoreChannel_AsksNoSource_AndIgnoresACachedNewerVersion()
    {
        var cached = new UpdateCheckState(Now.AddDays(-30), "9.9.9");
        var store = new FakeStore(cached);
        var source = new FakeSource(V("9.9.9"));
        var selected = false;

        var status = await Make("4.2.0", store, source, InstallChannel.Store, onSelect: _ => selected = true)
            .CheckAsync(TestContext.Current.CancellationToken);

        Assert.False(selected);
        Assert.Equal(0, source.Calls);
        Assert.False(status.IsUpdateAvailable);
        Assert.Null(status.Latest);
        Assert.Equal(InstallChannel.Store, status.Channel);
        Assert.Same(cached, store.State);
    }

    /// <summary>Turned off, the check asks no source even when a week has passed, and a newer version an
    /// earlier check cached raises no indicator.</summary>
    [Fact]
    public async Task TurnedOff_AsksNoSource_AndIgnoresACachedNewerVersion()
    {
        var cached = new UpdateCheckState(Now.AddDays(-30), "9.9.9");
        var store = new FakeStore(cached);
        var source = new FakeSource(V("9.9.9"));
        var selected = false;

        var status = await Make("4.2.0", store, source, onSelect: _ => selected = true, enabled: false)
            .CheckAsync(TestContext.Current.CancellationToken);

        Assert.False(selected);
        Assert.Equal(0, source.Calls);
        Assert.False(status.IsUpdateAvailable);
        Assert.Null(status.Latest);
        Assert.Same(cached, store.State);
    }
}
