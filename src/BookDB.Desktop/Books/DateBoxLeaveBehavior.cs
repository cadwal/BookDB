using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Xaml.Interactivity;

namespace BookDB.Desktop.Books;

/// <summary>Tells the box's <see cref="DateField"/> when focus leaves it, so an unfinished date is shown as an error.</summary>
public sealed class DateBoxLeaveBehavior : Behavior<TextBox>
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
        if (AssociatedObject?.DataContext is DateField field)
            field.Leave();
    }
}
