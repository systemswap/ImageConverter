namespace ImageConverter.Controls;

/// <summary>A magic-wand click in the preview.</summary>
/// <param name="X">Position in the displayed image (image pixels, <see cref="CropView.DocumentSize"/>).</param>
/// <param name="Y">Position in the displayed image.</param>
/// <param name="Add">Shift was held: add to the selection.</param>
/// <param name="Subtract">Alt was held: take away from the selection.</param>
public readonly record struct WandPick(double X, double Y, bool Add, bool Subtract);
