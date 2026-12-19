using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Xaml.Interactivity;

namespace BookDB.Desktop.Books;

/// <summary>Tells the box's <see cref="CurrencyField"/> when focus leaves it, so an incomplete code is shown as an error.</summary>
public sealed class CurrencyBoxLeaveBehavior : Behavior<AutoCompleteBox>
{
    protected override void OnAttached()
    {
        base.OnAttached();
        AssociatedObject?.LostFocus += OnLostFocus;
    }

    protected override void OnDetaching()
    {
        AssociatedObject?.LostFocus -= OnLostFocus;
        base.OnDetaching();
    }

    private void OnLostFocus(object? sender, RoutedEventArgs e)
    {
        // Focus moving between the box's own parts (its text box, its list) has not left it
        if (AssociatedObject is { IsKeyboardFocusWithin: false, DataContext: CurrencyField field })
            field.Leave();
    }
}
