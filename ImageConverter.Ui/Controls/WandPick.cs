using System;
using Avalonia.Media;

namespace ImageConverter.Controls;

/// <summary>A magic-wand click in the preview.</summary>
/// <param name="X">Position in the displayed image (image pixels, <see cref="CropView.DocumentSize"/>).</param>
/// <param name="Y">Position in the displayed image.</param>
/// <param name="Add">Shift was held: add to the selection.</param>
/// <param name="Subtract">Alt was held: take away from the selection.</param>
public readonly record struct WandPick(double X, double Y, bool Add, bool Subtract);

/// <summary>Tells the preview which colour the magic wand would compare with at a position (<see cref="CropView.WandProbe"/>).</summary>
/// <param name="at">Colour at a position of the displayed image (image pixels, <see cref="CropView.DocumentSize"/>); null when
/// there is none or it is not known yet.</param>
/// <remarks>A class of its own, compared by reference: a new instance makes the preview ask again.</remarks>
public sealed class ColourProbe(Func<double, double, Color?> at)
{
    /// <summary>The colour at a position of the displayed image; null when there is none or it is not known yet.</summary>
    public Color? At(double x, double y) => at(x, y);
}
