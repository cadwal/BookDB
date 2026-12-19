using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Settings;
using BookDB.Desktop.Tests.Helpers;
using BookDB.Logic.Books;
using BookDB.Logic.Lookups;
using BookDB.Models.Configuration;
using Xunit;

namespace BookDB.Desktop.Tests.Settings;

public sealed class SettingsGeneralDefaultCurrencyTests
{
    private readonly RecordingSettings _settings = new();

    private SettingsGeneralTabViewModel CreateTab(TestLookupServiceFactory factory, string? region)
        => new(_settings, factory.LookupService, new InMemoryBootstrapConfigService(),
            new DefaultCurrencyService(_settings, new OperatingSystemRegion(region)));

    [Fact]
    public async Task Unset_SuggestsTheRegionsCurrencyInAnEmptyBox_AndSavingWithoutAChangeLeavesItUnset()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestLookupServiceFactory();
        var tab = CreateTab(factory, "en-AU");

        await tab.LoadAsync(ct);
        await tab.SaveAsync(ct);

        Assert.Null(tab.DefaultCurrency.Code);
        Assert.Equal("AUD", tab.DefaultCurrency.Suggestion);
        Assert.Equal("AUD", tab.DefaultCurrency.Options[0].Code);
        Assert.DoesNotContain(DefaultCurrencyService.SettingKey, _settings.Values.Keys);
    }

    [Fact]
    public async Task TheRegionsOwnCurrency_Chosen_IsSavedToTheLibrary()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestLookupServiceFactory();
        var tab = CreateTab(factory, "en-AU");
        await tab.LoadAsync(ct);

        tab.DefaultCurrency.Text = "AUD";
        Assert.True(tab.ValidateForSave());
        await tab.SaveAsync(ct);

        Assert.Equal("AUD", _settings.Values[DefaultCurrencyService.SettingKey]);
    }

    [Fact]
    public async Task AStoredCurrency_IsShown_WithNoSuggestion()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestLookupServiceFactory();
        _settings.Values[DefaultCurrencyService.SettingKey] = "SEK";
        var tab = CreateTab(factory, "en-AU");

        await tab.LoadAsync(ct);

        Assert.Equal("SEK", tab.DefaultCurrency.Code);
        Assert.Null(tab.DefaultCurrency.Suggestion);
    }

    [Fact]
    public async Task AChosenCurrency_IsSavedToTheLibrary()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestLookupServiceFactory();
        var tab = CreateTab(factory, "en-AU");
        await tab.LoadAsync(ct);

        tab.DefaultCurrency.Text = "sek";
        Assert.True(tab.ValidateForSave());
        await tab.SaveAsync(ct);

        Assert.Equal("SEK", _settings.Values[DefaultCurrencyService.SettingKey]);
    }

    [Fact]
    public async Task ACodeNotInTheCatalogue_IsRefused_AndNotSaved()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestLookupServiceFactory();
        var tab = CreateTab(factory, "en-AU");
        await tab.LoadAsync(ct);

        tab.DefaultCurrency.Text = "XYZ";
        Assert.False(tab.ValidateForSave());
        await tab.SaveAsync(ct);

        Assert.True(tab.DefaultCurrency.HasErrors);
        Assert.DoesNotContain(DefaultCurrencyService.SettingKey, _settings.Values.Keys);
    }

    [Fact]
    public async Task NoRegion_ShowsNoCurrency()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestLookupServiceFactory();
        var tab = CreateTab(factory, null);

        await tab.LoadAsync(ct);
        await tab.SaveAsync(ct);

        Assert.Null(tab.DefaultCurrency.Code);
        Assert.DoesNotContain(DefaultCurrencyService.SettingKey, _settings.Values.Keys);
    }

    private sealed class RecordingSettings : ISettingsService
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
