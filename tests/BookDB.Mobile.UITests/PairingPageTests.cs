using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using BookDB.Contracts;
using BookDB.Mobile.Localization;
using BookDB.Mobile.Tests;
using BookDB.Mobile.ViewModels;
using BookDB.Mobile.Views;
using Xunit;

namespace BookDB.Mobile.UITests;

/// <summary>
/// After the pairing code is scanned, the next thing to do is name the device. On a phone the answer sat below the
/// disabled Pair button with nothing focused, and was read as nothing having happened: the answer now comes above
/// the name field, and the field takes the focus and asks for the keyboard, which Android does not raise for focus
/// given in code.
/// </summary>
public class PairingPageTests : HeadlessTest
{
    private static readonly Size Handset = new(411, 916);

    private static string ValidCode() => new PairingPayload
    {
        Endpoint = "192.168.1.20:7443",
        ServerThumbprints = ["6E:34:0B:9C:FF:B3:7A:98"],
        ClientPfxBase64 = "MIIDdTCCAl2gAwIBAgIJAKm",
        IssuedAtUtc = DateTimeOffset.UtcNow,
    }.ToQrString();

    [Fact]
    public Task AGoodScan_PutsTheAnswerAboveTheNameField_FocusesTheField_AndAsksForTheKeyboard() => RunUi(async () =>
    {
        using var platform = new KeyboardRecordingPlatform();
        var vm = new PairingViewModel(
            new FakeBarcodeScanner { Next = ValidCode() },
            new FakePairingCoordinator(),
            new FakeDeviceSettings(),
            TestDiagnostics.Off(),
            new FakeNavigator());
        var window = Phone.Show(new PairingView { DataContext = vm }, Handset);
        var nameField = window.GetVisualDescendants().OfType<TextBox>().Single();

        // Opening the page raises no keyboard: the user came to scan with the camera.
        Assert.NotSame(nameField, window.FocusManager?.GetFocusedElement());

        await vm.ScanCommand.ExecuteAsync(null);
        Phone.Pump();

        var answer = window.Showing(Resources.Pairing_Scanned).Single();
        var answerBottom = answer.TranslatePoint(default, window)!.Value.Y + answer.Bounds.Height;
        Assert.True(answerBottom <= nameField.TranslatePoint(default, window)!.Value.Y,
            "the answer to the scan is not above the name field");
        Assert.Same(nameField, window.FocusManager?.GetFocusedElement());
        Assert.Equal(1, platform.KeyboardRequests);

        window.Close();
    });

    [Fact]
    public Task AnUnreadableCode_LeavesTheFocusWhereItWas() => RunUi(async () =>
    {
        using var platform = new KeyboardRecordingPlatform();
        var vm = new PairingViewModel(
            new FakeBarcodeScanner { Next = "not a pairing code" },
            new FakePairingCoordinator(),
            new FakeDeviceSettings(),
            TestDiagnostics.Off(),
            new FakeNavigator());
        var window = Phone.Show(new PairingView { DataContext = vm }, Handset);
        var nameField = window.GetVisualDescendants().OfType<TextBox>().Single();

        await vm.ScanCommand.ExecuteAsync(null);
        Phone.Pump();

        Assert.Single(window.Showing(Resources.Pairing_Result_InvalidCode));
        Assert.NotSame(nameField, window.FocusManager?.GetFocusedElement());
        Assert.Equal(0, platform.KeyboardRequests);

        window.Close();
    });
}
