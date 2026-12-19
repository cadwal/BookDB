using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using BookDB.Mobile.Localization;
using BookDB.Mobile.Tests;
using BookDB.Mobile.ViewModels;
using BookDB.Mobile.Views;
using Xunit;

namespace BookDB.Mobile.UITests;

/// <summary>
/// The ISBN field's keyboard: digits when the page opens, letters one tap away for an ISBN-10 that ends in X,
/// and the field focused again after the switch so the keyboard can come back in its new type. The keyboard
/// itself is Android's and is not here; what is here is what the field tells it: Avalonia hands Android a new
/// keyboard type only when the field's input method is started afresh, which the switch does by turning it off
/// and on.
/// </summary>
public class IsbnFieldKeyboardTests : HeadlessTest
{
    private static IsbnScanViewModel Page() => new(
        new FakeBarcodeScanner(), ScreenRegistry.Connected(), new FakeStagingStore(), new FakeDeviceSettings(), (_, _) => { });

    [Fact]
    public Task TheFieldOpensOnDigits_WithoutTakingTheFocus() => RunUi(() =>
    {
        using var platform = new KeyboardRecordingPlatform();
        var window = Phone.Show(new IsbnScanView { DataContext = Page() });
        var field = window.Find<TextBox>("ManualIsbnBox");

        Assert.Equal(TextInputContentType.Digits, TextInputOptions.GetContentType(field));
        Assert.Equal(Resources.Scan_KeyboardLetters, window.Find<Button>("KeyboardToggle").Content);
        Assert.False(field.IsFocused);
        Assert.Equal(0, platform.KeyboardRequests);

        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheButtonSwitchesToLettersAndBack_AndHandsTheFocusBackToTheField() => RunUi(() =>
    {
        var window = Phone.Show(new IsbnScanView { DataContext = Page() });
        var field = window.Find<TextBox>("ManualIsbnBox");
        var toggle = window.Find<Button>("KeyboardToggle");

        toggle.Command!.Execute(null);
        Phone.Pump();

        Assert.Equal(TextInputContentType.Normal, TextInputOptions.GetContentType(field));
        Assert.Equal(Resources.Scan_KeyboardDigits, toggle.Content);
        Assert.True(field.IsFocused);

        toggle.Command!.Execute(null);
        Phone.Pump();

        Assert.Equal(TextInputContentType.Digits, TextInputOptions.GetContentType(field));
        Assert.Equal(Resources.Scan_KeyboardLetters, toggle.Content);

        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheSwitch_StartsTheFieldsInputMethodAfresh_AndAsksForTheKeyboard() => RunUi(() =>
    {
        using var platform = new KeyboardRecordingPlatform();
        var window = Phone.Show(new IsbnScanView { DataContext = Page() });
        var field = window.Find<TextBox>("ManualIsbnBox");
        var toggle = window.Find<Button>("KeyboardToggle");
        var inputMethodStates = new List<bool>();
        field.PropertyChanged += (_, change) =>
        {
            if (change.Property == InputMethod.IsInputMethodEnabledProperty)
                inputMethodStates.Add((bool)change.NewValue!);
        };

        // The user is typing in the field, then taps the switch, which takes the focus as a tap does.
        field.Focus();
        Phone.Pump();
        TapSwitch(toggle);

        Assert.Equal(TextInputContentType.Normal, TextInputOptions.GetContentType(field));
        Assert.True(field.IsFocused);
        Assert.Equal([false, true], inputMethodStates);
        Assert.Equal(1, platform.KeyboardRequests);

        TapSwitch(toggle);

        Assert.Equal(TextInputContentType.Digits, TextInputOptions.GetContentType(field));
        Assert.True(field.IsFocused);
        Assert.Equal([false, true, false, true], inputMethodStates);
        Assert.True(InputMethod.GetIsInputMethodEnabled(field));
        Assert.Equal(2, platform.KeyboardRequests);

        window.Close();
        return Task.CompletedTask;
    });

    private static void TapSwitch(Button toggle)
    {
        toggle.Focus();
        toggle.Command!.Execute(null);
        Phone.Pump();
    }
}
