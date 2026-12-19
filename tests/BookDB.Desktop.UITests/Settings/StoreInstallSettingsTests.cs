using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Desktop.Companion;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Settings;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.UpdateCheck;
using BookDB.Models.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BookDB.Desktop.UITests.Settings;

/// <summary>
/// What a Store install shows in Settings: no shortcut buttons, since the package makes its own shortcuts,
/// a line saying so, a line that the Store keeps BookDB up to date in place of the update-check switch, and the firewall rule the package declares, whose port the Companion tab will not let the user change.
/// Matched by resource, so the assertions hold in any culture.
/// </summary>
public class StoreInstallSettingsTests : HeadlessTest
{
    private const int GeneralTabIndex = 0;
    private const int ApplicationAccessTabIndex = 6;
    private const int CompanionTabIndex = 7;

    private sealed class FixedChannel(InstallChannel channel) : IInstallChannelProvider
    {
        public InstallChannel Current => channel;
    }

    /// <summary>A Windows machine wherever the test runs, so the shortcut buttons have a reason to show.</summary>
    private sealed class WindowsShortcuts : IShortcutService
    {
        public bool IsWindows => true;
        public bool IsLinux => false;
        public bool IsSupported => true;
        public ShortcutResult CreateStartMenuShortcut() => throw new NotSupportedException();
        public ShortcutResult CreateDesktopShortcut() => throw new NotSupportedException();
        public ShortcutResult CreateApplicationMenuEntry() => throw new NotSupportedException();
        public ShortcutState GetStartMenuShortcutState() => ShortcutState.Missing;
        public ShortcutState GetDesktopShortcutState() => ShortcutState.Missing;
        public ShortcutState GetApplicationMenuEntryState() => ShortcutState.Missing;
    }

    [Fact]
    public Task AStoreInstall_OffersNoShortcutButtons_AndSaysWhy() => RunUi(async () =>
    {
        var window = await ShowSettings(InstallChannel.Store, ApplicationAccessTabIndex);

        Assert.False(ShortcutButton(window, Resources.Settings_AppAccess_StartMenuButton).IsEffectivelyVisible);
        Assert.False(ShortcutButton(window, Resources.Settings_AppAccess_DesktopButton).IsEffectivelyVisible);
        var line = window.Find<TextBlock>("AppAccessStoreInstall");
        Assert.Equal(Resources.Settings_AppAccess_StoreInstall, line.Text);
        Assert.True(line.IsEffectivelyVisible);

        window.Close();
    });

    [Fact]
    public Task AStoreInstall_SaysTheStoreKeepsItUpToDate() => RunUi(async () =>
    {
        var window = await ShowSettings(InstallChannel.Store, GeneralTabIndex);

        var line = window.Find<TextBlock>("GeneralStoreUpdates");
        Assert.Equal(Resources.Settings_General_StoreUpdates, line.Text);
        Assert.True(line.IsEffectivelyVisible);
        Assert.False(window.Find<CheckBox>("GeneralUpdateCheck").IsEffectivelyVisible);

        window.Close();
    });

    [Fact]
    public Task AnUnpackagedInstall_OffersTheButtons_AndNoStoreLines() => RunUi(async () =>
    {
        var window = await ShowSettings(InstallChannel.GitHub, ApplicationAccessTabIndex);

        Assert.True(ShortcutButton(window, Resources.Settings_AppAccess_StartMenuButton).IsEffectivelyVisible);
        Assert.True(ShortcutButton(window, Resources.Settings_AppAccess_DesktopButton).IsEffectivelyVisible);
        Assert.False(window.Find<TextBlock>("AppAccessStoreInstall").IsEffectivelyVisible);

        ((SettingsWindowViewModel)window.DataContext!).SelectedTabIndex = GeneralTabIndex;
        Ui.Pump();
        Assert.False(window.Find<TextBlock>("GeneralStoreUpdates").IsEffectivelyVisible);
        Assert.True(window.Find<CheckBox>("GeneralUpdateCheck").IsEffectivelyVisible);

        window.Close();
    });

    /// <summary>The firewall the tab detects is this machine's, so the Windows wording is checked on Windows.</summary>
    [Fact]
    public Task AStoreInstall_NamesThePackagedFirewallRule() => RunUi(async () =>
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The tab detects the running machine's firewall.");
        var window = await ShowSettings(InstallChannel.Store, CompanionTabIndex);

        var hint = window.Find<SelectableTextBlock>("CompanionFirewallHint");
        Assert.Equal(
            string.Format(Resources.Settings_Companion_FirewallHintStore, CompanionHostManager.PackagedPort),
            hint.Text);
        Assert.True(hint.IsEffectivelyVisible);

        window.Close();
    });

    [Fact]
    public Task AStoreInstall_ShowsThePackagedPortReadOnly() => RunUi(async () =>
    {
        var window = await ShowSettings(InstallChannel.Store, CompanionTabIndex);

        var port = window.Find<NumericUpDown>("CompanionPortField");
        Assert.True(port.IsReadOnly);
        Assert.Equal(CompanionHostManager.PackagedPort, (int?)port.Value);

        window.Close();
    });

    [Fact]
    public Task AnUnpackagedInstall_LeavesThePortEditable() => RunUi(async () =>
    {
        var window = await ShowSettings(InstallChannel.GitHub, CompanionTabIndex);

        Assert.False(window.Find<NumericUpDown>("CompanionPortField").IsReadOnly);

        window.Close();
    });

    private static Button ShortcutButton(Window window, string content) =>
        window.Descendants<Button>().Single(b => Equals(b.Content, content));

    private static async Task<Window> ShowSettings(InstallChannel channel, int tabIndex)
    {
        using var host = TestHost.Create(services =>
        {
            services.AddSingleton<IInstallChannelProvider>(new FixedChannel(channel));
            services.AddSingleton<IShortcutService>(new WindowsShortcuts());
        });
        var vm = host.Resolve<SettingsWindowViewModel>();
        await vm.InitializeAsync();
        var window = new SettingsWindow { DataContext = vm };
        window.Show();
        vm.SelectedTabIndex = tabIndex;
        Ui.Pump();
        return window;
    }
}
