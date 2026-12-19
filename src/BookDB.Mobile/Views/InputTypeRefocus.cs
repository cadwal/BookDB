using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Threading;

namespace BookDB.Mobile.Views;

/// <summary>
/// Hands a text box's new keyboard type to the input method when the type changes. An Android keyboard takes
/// the content type once, when input starts on a field, and Avalonia starts it afresh (reading the type, and
/// restarting Android's input) only when the input method's client changes. Moving the focus does not change
/// it: the text box answers the client request for anything inside it, the switch button included, and the
/// root cannot take the focus. Turning the field's input method off and on again does.
/// </summary>
public static class InputTypeRefocus
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("IsEnabled", typeof(InputTypeRefocus));

    static InputTypeRefocus()
    {
        TextInputOptions.ContentTypeProperty.Changed.AddClassHandler<TextBox>(OnContentTypeChanged);
    }

    public static bool GetIsEnabled(TextBox textBox) => textBox.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(TextBox textBox, bool value) => textBox.SetValue(IsEnabledProperty, value);

    private static void OnContentTypeChanged(TextBox textBox, AvaloniaPropertyChangedEventArgs change)
    {
        // The style that sets the first type runs before the page is loaded; focusing then would raise the
        // keyboard on a page the user opened to scan with the camera.
        if (!GetIsEnabled(textBox) || !textBox.IsLoaded)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            // The input method follows the focused element only, and a tap on the switch moved the focus to it.
            if (!textBox.Focus())
                return;

            InputMethod.SetIsInputMethodEnabled(textBox, false);
            textBox.ClearValue(InputMethod.IsInputMethodEnabledProperty);

            if (TopLevel.GetTopLevel(textBox) is { } topLevel)
                App.Platform?.ShowKeyboard(topLevel);
        });
    }
}
