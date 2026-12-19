using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Logic.Books;
using BookDB.Logic.Lookups;
using BookDB.Models.Configuration;
using Xunit;

namespace BookDB.Logic.Tests.Books;

public sealed class DefaultCurrencyServiceTests
{
    private readonly DictionarySettings _settings = new();

    [Fact]
    public async Task Unset_IsTheOperatingSystemRegionsCurrency()
    {
        var sut = new DefaultCurrencyService(_settings, new OperatingSystemRegion("en-AU"));

        Assert.Equal("AUD", await sut.GetAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Unset_WithARegionlessCulture_IsNothing()
    {
        var sut = new DefaultCurrencyService(_settings, new OperatingSystemRegion("en"));

        Assert.Null(await sut.GetAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Set_IsWhatWasSet_WhateverTheRegion()
    {
        var ct = TestContext.Current.CancellationToken;
        var sut = new DefaultCurrencyService(_settings, new OperatingSystemRegion("en-AU"));

        await sut.SetAsync("SEK", ct);

        Assert.Equal("SEK", _settings.Values[DefaultCurrencyService.SettingKey]);
        Assert.Equal("SEK", await sut.GetAsync(ct));
        Assert.Equal("SEK", await new DefaultCurrencyService(_settings, new OperatingSystemRegion("en-US")).GetAsync(ct));
    }

    [Fact]
    public async Task AStoredValueThatIsNotACode_IsReadAsUnset()
    {
        _settings.Values[DefaultCurrencyService.SettingKey] = "kr";
        var sut = new DefaultCurrencyService(_settings, new OperatingSystemRegion("sv-SE"));

        Assert.Equal("SEK", await sut.GetAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("sek")]
    [InlineData("$")]
    [InlineData("XYZ")]
    public async Task SettingSomethingNotACode_IsRefused_AndStoresNothing(string text)
    {
        var sut = new DefaultCurrencyService(_settings, new OperatingSystemRegion(null));

        await Assert.ThrowsAsync<ArgumentException>(() => sut.SetAsync(text, TestContext.Current.CancellationToken));
        Assert.Empty(_settings.Values);
    }

    private sealed class DictionarySettings : ISettingsService
    {
        public Dictionary<string, string?> Values { get; } = [];

        public Task<string?> GetAsync(string key, CancellationToken ct = default)
            => Task.FromResult(Values.GetValueOrDefault(key));

        public Task SetAsync(string key, string? value, CancellationToken ct = default)
        {
            Values[key] = value;
            return Task.CompletedTask;
        }
    }
}
