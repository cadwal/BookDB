using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;

namespace BookDB.Desktop.Import;

/// <summary>
/// Stacks a page's parts in a <see cref="ScrollViewer"/> and gives one of them, a list, the height the others leave of
/// the viewport, but never less than <see cref="MinimumFillHeight"/>: the page scrolls when that does not fit. A grid's
/// star row cannot: in a scroll viewer it is measured without a limit, and the list then realizes every row.
/// </summary>
public sealed class LeftoverHeightPanel : Panel
{
    public static readonly AttachedProperty<bool> FillProperty =
        AvaloniaProperty.RegisterAttached<LeftoverHeightPanel, Control, bool>("Fill");

    public static readonly StyledProperty<double> ViewportHeightProperty =
        AvaloniaProperty.Register<LeftoverHeightPanel, double>(nameof(ViewportHeight));

    public static readonly StyledProperty<double> MinimumFillHeightProperty =
        AvaloniaProperty.Register<LeftoverHeightPanel, double>(nameof(MinimumFillHeight));

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<LeftoverHeightPanel, double>(nameof(Spacing));

    static LeftoverHeightPanel()
    {
        AffectsMeasure<LeftoverHeightPanel>(ViewportHeightProperty, MinimumFillHeightProperty, SpacingProperty);
        AffectsParentMeasure<LeftoverHeightPanel>(FillProperty);
    }

    /// <summary>The scroll viewer's viewport height.</summary>
    public double ViewportHeight
    {
        get => GetValue(ViewportHeightProperty);
        set => SetValue(ViewportHeightProperty, value);
    }

    public double MinimumFillHeight
    {
        get => GetValue(MinimumFillHeightProperty);
        set => SetValue(MinimumFillHeightProperty, value);
    }

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    public static bool GetFill(Control control) => control.GetValue(FillProperty);

    public static void SetFill(Control control, bool value) => control.SetValue(FillProperty, value);

    protected override Size MeasureOverride(Size availableSize)
    {
        var parts = Children.Where(child => child.IsVisible).ToList();
        var height = Math.Max(0, parts.Count - 1) * Spacing;
        foreach (var part in parts.Where(part => !GetFill(part)))
        {
            part.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            height += part.DesiredSize.Height;
        }

        // The panel's own margin is inside the viewport too.
        var leftover = Math.Floor(ViewportHeight - Margin.Top - Margin.Bottom - height);
        foreach (var part in parts.Where(GetFill))
        {
            part.Measure(new Size(availableSize.Width, Math.Max(MinimumFillHeight, leftover)));
            height += part.DesiredSize.Height;
        }

        return new Size(parts.Count == 0 ? 0 : parts.Max(part => part.DesiredSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var top = 0.0;
        foreach (var part in Children.Where(child => child.IsVisible))
        {
            part.Arrange(new Rect(0, top, finalSize.Width, part.DesiredSize.Height));
            top += part.DesiredSize.Height + Spacing;
        }

        return finalSize;
    }
}
