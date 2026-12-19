using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace BookDB.Mobile.Views;

/// <summary>
/// Moves the focus to a control when a view-model condition turns true, so the field the user has to fill next
/// is the one the keyboard types into, and asks the head to raise the keyboard for it. Only the change to true
/// moves it: a condition that is already true when the page loads would raise the keyboard on a page the user
/// opened for something else.
/// </summary>
public static class FocusWhen
{
    public static readonly AttachedProperty<bool> IsTrueProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("IsTrue", typeof(FocusWhen));

    static FocusWhen()
    {
        IsTrueProperty.Changed.AddClassHandler<Control>(OnIsTrueChanged);
    }

    public static bool GetIsTrue(Control element) => element.GetValue(IsTrueProperty);

    public static void SetIsTrue(Control element, bool value) => element.SetValue(IsTrueProperty, value);

    private static void OnIsTrueChanged(Control element, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.NewValue is not true || !element.IsLoaded)
            return;

        // Posted: the change arrives while the binding updates, before the page has laid out what the same
        // change shows, and a control focused then may not be the one in view.
        Dispatcher.UIThread.Post(() =>
        {
            if (element.Focus() && TopLevel.GetTopLevel(element) is { } topLevel)
                App.Platform?.ShowKeyboard(topLevel);
        });
    }
}
