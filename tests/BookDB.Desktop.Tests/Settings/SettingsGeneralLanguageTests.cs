using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Desktop.Settings;
using BookDB.Desktop.Tests.Helpers;
using BookDB.Logic.Books;
using BookDB.Models.Configuration;
using Xunit;

namespace BookDB.Desktop.Tests.Settings;

public sealed class SettingsGeneralLanguageTests
{
    [Fact]
    public async Task LoadAsync_PopulatesAvailableLanguages_WithEnglishAlwaysFirst()
    {
        var settingsService = new TestLookupServiceFactory.NullSettingsService();
        var bootstrapConfig = new InMemoryBootstrapConfigService();
        using var factory = new TestLookupServiceFactory();
        var vm = new SettingsGeneralTabViewModel(settingsService, factory.LookupService, bootstrapConfig, new DefaultCurrencyService(settingsService, new OperatingSystemRegion(null)));

        await vm.LoadAsync(TestContext.Current.CancellationToken);

        Assert.NotEmpty(vm.AvailableLanguages);
        Assert.Contains(vm.AvailableLanguages, l => l.CultureName == "en");
        Assert.Equal("en", vm.AvailableLanguages[0].CultureName);
    }

    /// <summary>A first start takes the system's language without storing it. Were English selected here, saving any
    /// other setting would store it, and the next start would be in English.</summary>
    [Theory]
    [InlineData("sv", "sv")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("en", "en")]
    [InlineData("ja", "en")]
    public async Task WithNoStoredLanguage_TheRunningLanguageIsSelected_AndSavingKeepsIt(string running, string expected)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(running);
            var settingsService = new TestLookupServiceFactory.NullSettingsService();
            var bootstrapConfig = new InMemoryBootstrapConfigService();   // Language null by default
            using var factory = new TestLookupServiceFactory();
            var vm = new SettingsGeneralTabViewModel(settingsService, factory.LookupService, bootstrapConfig, new DefaultCurrencyService(settingsService, new OperatingSystemRegion(null)));

            await vm.LoadAsync(TestContext.Current.CancellationToken);

            Assert.Equal(expected, vm.SelectedLanguage?.CultureName);
            Assert.False(vm.LanguageChanged);

            await vm.SaveAsync(TestContext.Current.CancellationToken);

            Assert.Equal(expected, bootstrapConfig.Config.Language);
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Fact]
    public async Task LanguageChanged_FalseAfterLoad_TrueAfterSwitching()
    {
        var settingsService = new TestLookupServiceFactory.NullSettingsService();
        var bootstrapConfig = new InMemoryBootstrapConfigService();
        using var factory = new TestLookupServiceFactory();
        var vm = new SettingsGeneralTabViewModel(settingsService, factory.LookupService, bootstrapConfig, new DefaultCurrencyService(settingsService, new OperatingSystemRegion(null)));
        await vm.LoadAsync(TestContext.Current.CancellationToken);

        Assert.False(vm.LanguageChanged);

        vm.SelectedLanguage = new LanguageOption("de", "Deutsch");

        Assert.True(vm.LanguageChanged);
    }

    [Fact]
    public async Task SaveAsync_PersistsSelectedLanguageToConfig()
    {
        var settingsService = new TestLookupServiceFactory.NullSettingsService();
        var bootstrapConfig = new InMemoryBootstrapConfigService();
        using var factory = new TestLookupServiceFactory();
        var vm = new SettingsGeneralTabViewModel(settingsService, factory.LookupService, bootstrapConfig, new DefaultCurrencyService(settingsService, new OperatingSystemRegion(null)));

        await vm.LoadAsync(TestContext.Current.CancellationToken);
        vm.SelectedLanguage = vm.AvailableLanguages.First(l => l.CultureName == "en");
        await vm.SaveAsync(TestContext.Current.CancellationToken);

        Assert.Equal("en", bootstrapConfig.Config.Language);
    }
}
