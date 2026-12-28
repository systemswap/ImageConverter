using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace ImageConverter.Controls;

/// <summary>
/// The colour swatch of the magic wand: a circle beside the pointer, filled with the one colour a click would compare with –
/// the pixel under the pointer or the mean of the sample square. Thin strokes show their colour that way, which the pixels
/// themselves are too small for.
/// </summary>
public partial class CropView
{
    private const double SwatchRadius = 44;

    /// <summary>Gives the colour a click with the magic wand would compare with; null: no swatch. A new instance asks again.</summary>
    public static readonly StyledProperty<ColourProbe?> WandProbeProperty =
        AvaloniaProperty.Register<CropView, ColourProbe?>(nameof(WandProbe));

    public ColourProbe? WandProbe
    {
        get => GetValue(WandProbeProperty);
        set => SetValue(WandProbeProperty, value);
    }

    private Point? _wandHover;     // image point under the pointer while the magic wand is active
    private Color? _wandColour;    // the colour a click there compares with

    /// <summary>The pointer is over an image point with the magic wand active; null: it is not (any more).</summary>
    private void HoverWand(Point? at)
    {
        if (at is null && _wandHover is null) return;
        _wandHover = at;
        _wandColour = at is { } p ? WandProbe?.At(p.X, p.Y) : null;
        InvalidateVisual();
    }

    private void RenderSwatch(DrawingContext context)
    {
        if (_wandHover is not { } at || _wandColour is not { } colour) return;
        var center = BesidePointer(ToScreenPoint(at), SwatchRadius);
        context.DrawEllipse(new ImmutableSolidColorBrush(colour), QuadShadowPen, center, SwatchRadius, SwatchRadius);
        context.DrawEllipse(null, LoupeRingPen, center, SwatchRadius, SwatchRadius);
    }
}
