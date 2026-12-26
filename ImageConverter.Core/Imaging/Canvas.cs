using System.Globalization;
using ImageMagick;

namespace ImageConverter.Core.Imaging;

/// <summary>Where the image sits on a canvas of another size.</summary>
public enum CanvasAnchor
{
    TopLeft, Top, TopRight,
    Left, Center, Right,
    BottomLeft, Bottom, BottomRight,
}

/// <summary>Colour of the canvas where the image does not cover it.</summary>
/// <param name="R">Red, 0–255.</param>
/// <param name="G">Green, 0–255.</param>
/// <param name="B">Blue, 0–255.</param>
/// <param name="A">Opacity, 0 (transparent) – 255.</param>
public readonly record struct CanvasFill(byte R, byte G, byte B, byte A = 255)
{
    /// <summary>Transparent; formats without transparency get white (see <see cref="ImageExporter.Encode"/>).</summary>
    public static CanvasFill Transparent => new(255, 255, 255, 0);

    /// <summary>White, the default.</summary>
    public static CanvasFill White => new(255, 255, 255);

    /// <summary>Whether the canvas is see-through.</summary>
    public bool IsTransparent => A == 0;

    /// <summary>"transparent" or "#RRGGBB", as stored in settings and project files.</summary>
    public override string ToString() => IsTransparent ? "transparent" : $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>Reads "transparent" or a colour "#RRGGBB" (also without "#").</summary>
    /// <param name="text">The text.</param>
    /// <param name="fill">The colour if the text is valid.</param>
    /// <returns><see langword="false"/> for anything else.</returns>
    public static bool TryParse(string? text, out CanvasFill fill)
    {
        fill = White;
        var t = text?.Trim() ?? "";
        if (t.Equals("transparent", StringComparison.OrdinalIgnoreCase))
        {
            fill = Transparent;
            return true;
        }
        if (t.StartsWith('#')) t = t[1..];
        if (t.Length != 6 || !int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)) return false;
        fill = new CanvasFill((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }
}

/// <summary>
/// The canvas as entered: its size (fixed or from an aspect ratio), the anchor and a shift. All values in output pixels,
/// that is after "Size".
/// </summary>
/// <param name="Ratio">Width ÷ height of the canvas; the smallest canvas of this ratio that holds the image. 0 = the fixed
/// <paramref name="Width"/> × <paramref name="Height"/>.</param>
/// <param name="Width">Canvas width for a fixed size.</param>
/// <param name="Height">Canvas height for a fixed size.</param>
/// <param name="Anchor">Where the image sits before the shift.</param>
/// <param name="OffsetX">Shift to the right (negative: to the left).</param>
/// <param name="OffsetY">Shift downwards (negative: upwards).</param>
/// <param name="Fill">Colour of the free area.</param>
public sealed record CanvasSettings(double Ratio, int Width, int Height, CanvasAnchor Anchor, int OffsetX, int OffsetY, CanvasFill Fill)
{
    /// <summary>Canvas size for an image of <paramref name="imageWidth"/> × <paramref name="imageHeight"/> output pixels.</summary>
    public (int Width, int Height) SizeFor(int imageWidth, int imageHeight) =>
        Ratio > 0 ? Canvas.SmallestWithRatio(imageWidth, imageHeight, Ratio) : (Math.Max(1, Width), Math.Max(1, Height));

    /// <summary>The canvas around an image of this size, in units of the image (see <see cref="CanvasPlacement"/>).</summary>
    /// <param name="imageWidth">Output width of the image.</param>
    /// <param name="imageHeight">Output height of the image.</param>
    /// <returns>The placement; for a canvas equal to the image without shift as well, so that the caller need not compare.</returns>
    public CanvasPlacement PlaceFor(int imageWidth, int imageHeight)
    {
        imageWidth = Math.Max(1, imageWidth);
        imageHeight = Math.Max(1, imageHeight);
        var (w, h) = SizeFor(imageWidth, imageHeight);
        var (x, y) = Canvas.ImagePosition(w, h, imageWidth, imageHeight, Anchor);
        x += OffsetX;
        y += OffsetY;
        return new CanvasPlacement(-x / (double)imageWidth, -y / (double)imageHeight,
            w / (double)imageWidth, h / (double)imageHeight, Fill);
    }
}

/// <summary>
/// The canvas around the output image in units of the image: the image covers (0, 0) – (1, 1), the canvas starts at
/// (<paramref name="X"/>, <paramref name="Y"/>) and is <paramref name="Width"/> × <paramref name="Height"/> image sizes
/// large.
/// </summary>
/// <remarks>
/// Kept in units of the image rather than in pixels, so that the size estimate (computed on a smaller sample) and the
/// print (other pixels per millimetre) get the same picture at their own size. For the export size itself the pixels
/// come out exactly as entered.
/// </remarks>
/// <param name="X">Left edge of the canvas; negative when the canvas reaches beyond the image on the left.</param>
/// <param name="Y">Top edge of the canvas; negative when the canvas reaches above the image.</param>
/// <param name="Width">Canvas width in image widths.</param>
/// <param name="Height">Canvas height in image heights.</param>
/// <param name="Fill">Colour of the free area.</param>
public sealed record CanvasPlacement(double X, double Y, double Width, double Height, CanvasFill Fill)
{
    /// <summary>Canvas size and the image's top left corner on it, in pixels, for an image of this size.</summary>
    public (int Width, int Height, int ImageX, int ImageY) PixelsFor(int imageWidth, int imageHeight) =>
        (Math.Max(1, (int)Math.Round(Width * imageWidth)), Math.Max(1, (int)Math.Round(Height * imageHeight)),
         (int)Math.Round(-X * imageWidth), (int)Math.Round(-Y * imageHeight));

    /// <summary>Whether the canvas is exactly the image: nothing to do.</summary>
    public bool IsIdentity => Math.Abs(X) < 1e-9 && Math.Abs(Y) < 1e-9 && Math.Abs(Width - 1) < 1e-9 && Math.Abs(Height - 1) < 1e-9;
}

/// <summary>Puts an image on a canvas of another size: larger with a coloured or transparent border, or smaller (cropped).</summary>
public static class Canvas
{
    /// <summary>
    /// The smallest canvas with the aspect ratio <paramref name="ratio"/> that holds the image: one side stays, the other
    /// grows.
    /// </summary>
    /// <param name="imageWidth">Image width.</param>
    /// <param name="imageHeight">Image height.</param>
    /// <param name="ratio">Width ÷ height of the canvas.</param>
    /// <returns>The canvas size, never smaller than the image.</returns>
    public static (int Width, int Height) SmallestWithRatio(int imageWidth, int imageHeight, double ratio)
    {
        imageWidth = Math.Max(1, imageWidth);
        imageHeight = Math.Max(1, imageHeight);
        if (!(ratio > 0) || !double.IsFinite(ratio)) return (imageWidth, imageHeight);
        // wider than the ratio: the width stays and the height grows, otherwise the other way round
        return imageWidth / (double)imageHeight >= ratio
            ? (imageWidth, Math.Max(imageHeight, (int)Math.Round(imageWidth / ratio)))
            : (Math.Max(imageWidth, (int)Math.Round(imageHeight * ratio)), imageHeight);
    }

    /// <summary>Top left corner of the image on the canvas for an anchor, before any shift.</summary>
    /// <param name="canvasWidth">Canvas width.</param>
    /// <param name="canvasHeight">Canvas height.</param>
    /// <param name="imageWidth">Image width.</param>
    /// <param name="imageHeight">Image height.</param>
    /// <param name="anchor">Where the image sits.</param>
    /// <returns>Position in pixels; negative when the image is larger than the canvas. Centred positions round down.</returns>
    public static (int X, int Y) ImagePosition(int canvasWidth, int canvasHeight, int imageWidth, int imageHeight, CanvasAnchor anchor)
    {
        var column = (int)anchor % 3;
        var row = (int)anchor / 3;
        static int Along(int part, int free) => part switch
        {
            0 => 0,
            1 => (int)Math.Floor(free / 2.0),
            _ => free,
        };
        return (Along(column, canvasWidth - imageWidth), Along(row, canvasHeight - imageHeight));
    }

    /// <summary>
    /// Puts the image on its canvas, in place: the free area gets the fill colour, parts outside the canvas are cut off.
    /// Bit depth, colour profile, metadata and resolution stay.
    /// </summary>
    /// <param name="image">The finished output image; it is changed.</param>
    /// <param name="c">The canvas.</param>
    /// <remarks>
    /// The image is copied onto the canvas, not blended: its own transparency (a rounded corner, a removed background) stays
    /// transparent and only the new area is filled.
    /// </remarks>
    public static void Apply(MagickImage image, CanvasPlacement c)
    {
        if (c.IsIdentity) return;
        lock (image)
        {
            var (w, h, x, y) = c.PixelsFor((int)image.Width, (int)image.Height);
            if (w == image.Width && h == image.Height && x == 0 && y == 0) return;
            var f = c.Fill;
            if (f.A < 255 && !image.HasAlpha) image.Alpha(AlphaOption.Opaque);
            image.BackgroundColor = new MagickColor((ushort)(f.R * 257), (ushort)(f.G * 257), (ushort)(f.B * 257), (ushort)(f.A * 257));
            var compose = image.Compose;
            image.Compose = CompositeOperator.Copy;
            try
            {
                image.Extent(new MagickGeometry(-x, -y, (uint)w, (uint)h));
            }
            finally
            {
                image.Compose = compose;
            }
            image.ResetPage();
        }
    }

    /// <summary>
    /// The canvas for a small BGRA picture (thumbnails of the print preview): the same placement as
    /// <see cref="Apply"/>, with the fill colour premultiplied as the display expects it.
    /// </summary>
    /// <param name="bgra">Pixels, 4 bytes each, premultiplied alpha.</param>
    /// <param name="width">Width of the picture.</param>
    /// <param name="height">Height of the picture.</param>
    /// <param name="c">The canvas.</param>
    /// <returns>The new pixels and their size.</returns>
    public static (byte[] Bgra, int Width, int Height) ApplyBgra(byte[] bgra, int width, int height, CanvasPlacement c)
    {
        var (w, h, x, y) = c.PixelsFor(width, height);
        var result = new byte[w * h * 4];
        var f = c.Fill;
        byte Pre(byte v) => (byte)((v * f.A + 127) / 255);
        var (b, g, r, a) = (Pre(f.B), Pre(f.G), Pre(f.R), f.A);
        for (var i = 0; i < result.Length; i += 4)
        {
            result[i] = b;
            result[i + 1] = g;
            result[i + 2] = r;
            result[i + 3] = a;
        }
        var x0 = Math.Max(0, x);
        var x1 = Math.Min(w, x + width);
        if (x1 <= x0) return (result, w, h);
        for (var row = Math.Max(0, y); row < Math.Min(h, y + height); row++)
            Array.Copy(bgra, ((row - y) * width + (x0 - x)) * 4, result, (row * w + x0) * 4, (x1 - x0) * 4);
        return (result, w, h);
    }
}
