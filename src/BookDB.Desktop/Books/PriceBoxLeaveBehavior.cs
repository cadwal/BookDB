using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Xaml.Interactivity;

namespace BookDB.Desktop.Books;

/// <summary>Re-shows the editor's prices when focus leaves a price box, so a typed <c>12,5</c> reads <c>12,50</c>.</summary>
public sealed class PriceBoxLeaveBehavior : Behavior<TextBox>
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
        if (AssociatedObject?.DataContext is BookEditViewModelBase editor)
            editor.ReshowPrices();
    }
}
