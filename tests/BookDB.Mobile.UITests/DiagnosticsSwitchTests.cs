using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using BookDB.Mobile.Diagnostics;
using BookDB.Mobile.Localization;
using BookDB.Mobile.Tests;
using BookDB.Mobile.ViewModels;
using BookDB.Mobile.Views;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Mobile.UITests;

/// <summary>The log's switch, on both pages that have it, when the phone cannot save it: the box the user ticked
/// goes back to unticked, since nothing is being logged, and the page says why.</summary>
public sealed class DiagnosticsSwitchTests : HeadlessTest, IDisposable
{
    private static readonly Size Handset = new(411, 1600);

    private readonly string _appData = Path.Combine(TestTemp.Root, $"bookdb_phone_switch_{Guid.NewGuid():N}");
    private readonly CompanionDiagnostics _diagnostics;

    public DiagnosticsSwitchTests()
    {
        // A folder where the switch's file goes.
        Directory.CreateDirectory(Path.Combine(_appData, "diagnostics.on"));
        _diagnostics = new CompanionDiagnostics(_appData, "test");
    }

    public void Dispose()
    {
        _diagnostics.Dispose();
        Directory.Delete(_appData, recursive: true);
    }

    [Fact]
    public Task OnThePairingPage_ASwitchThatCannotBeSaved_GoesBackAndSaysWhy() => RunUi(() =>
        AssertGoesBack(new PairingView
        {
            DataContext = new PairingViewModel(
                new FakeBarcodeScanner(), new FakePairingCoordinator(), new FakeDeviceSettings(), _diagnostics,
                new FakeNavigator()),
        }));

    [Fact]
    public Task InSettings_ASwitchThatCannotBeSaved_GoesBackAndSaysWhy() => RunUi(() =>
        AssertGoesBack(new SettingsView
        {
            DataContext = new SettingsViewModel(
                new FakeConnectionService(), new FakeIdentityStore(), new FakeNavigator(), _diagnostics,
                new FakeFileSharer(), new FakePackagedFiles()),
        }));

    private static Task AssertGoesBack(Control page)
    {
        var window = Phone.Show(page, Handset);
        var box = window.GetVisualDescendants().OfType<CheckBox>().Single();

        box.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
        Phone.Pump();

        Assert.False(box.IsChecked);
        Assert.Single(window.Showing(Resources.Settings_DiagnosticsNotSaved));
        window.Close();
        return Task.CompletedTask;
    }
}
