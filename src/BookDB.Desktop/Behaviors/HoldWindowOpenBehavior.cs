using Avalonia;
using Avalonia.Controls;
using Avalonia.Xaml.Interactivity;

namespace BookDB.Desktop.Behaviors;

/// <summary>
/// While <see cref="IsHeld"/>, refuses the user's own ways to close the window (the title bar's X, Alt+F4) without a
/// question. A close from code goes through, so an app that shuts down or restarts is not stopped by it.
/// </summary>
public class HoldWindowOpenBehavior : Behavior<Window>
{
    public static readonly StyledProperty<bool> IsHeldProperty =
        AvaloniaProperty.Register<HoldWindowOpenBehavior, bool>(nameof(IsHeld));

    public bool IsHeld
    {
        get => GetValue(IsHeldProperty);
        set => SetValue(IsHeldProperty, value);
    }

    protected override void OnAttached()
    {
        base.OnAttached();
        if (AssociatedObject is not null)
            AssociatedObject.Closing += OnClosing;
    }

    protected override void OnDetaching()
    {
        if (AssociatedObject is not null)
            AssociatedObject.Closing -= OnClosing;
        base.OnDetaching();
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (IsHeld && !e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing)
            e.Cancel = true;
    }
}
