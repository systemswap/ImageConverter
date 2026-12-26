using ImageConverter.Core.Imaging;
using ImageMagick;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace ImageConverter.Core.Printing;

/// <summary>
/// Turns the page layout into a print: print sizes from the settings, images prepared for printing, and the PDF.
/// </summary>
/// <remarks>
/// The PDF serves both for "Save as PDF" and, on Linux, as the print job for CUPS.
/// </remarks>
public static class PrintDocument
{
    private const double MmPerInch = 25.4;

    /// <summary>Computes the print size of an image: pixel dimensions ÷ DPI, exactly what the "Size" group shows.</summary>
    /// <param name="id">Identifier of the image in the layout.</param>
    /// <param name="o">Export settings of the image (pixel size and DPI; a DPI below 1 counts as 1).</param>
    /// <returns>The item with width and height in millimetres.</returns>
    public static PrintItem ToItem(int id, ExportOptions o)
    {
        var (w, h) = o.FinalSize;   // with a canvas, the canvas is printed
        return new(id, w / (double)Math.Max(1, o.Dpi) * MmPerInch, h / (double)Math.Max(1, o.Dpi) * MmPerInch);
    }

    /// <summary>Print resolution offered as the default: the limit of the eye at normal viewing distance.</summary>
    public const int DefaultDpi = 300;

    /// <summary>
    /// Renders the image for one placement with the same chain as the export (denoising, Tools, sharpening, grain), always
    /// in sRGB and without metadata, at <paramref name="dpi"/> for the printed size of the placement, and rotated as
    /// required.
    /// </summary>
    /// <remarks>
    /// The pixels are computed in one step from the image itself, never from the export size: an image whose print size
    /// is scaled down to the page keeps the print resolution (a photo stating 72 DPI would otherwise be printed with 72
    /// pixels per inch although it has pixels for far more, see the error memory, "Druck: verkleinerte Bilder mit 72 ppi").
    /// The filter follows the direction (<see cref="PrintFilter"/>), not the method chosen for the export.
    /// </remarks>
    /// <param name="source">Source image (geometry and frame applied); it is not modified.</param>
    /// <param name="o">Export settings of the image; size, filter and DPI are replaced for the print.</param>
    /// <param name="p">Placement on the page; its printed size in millimetres determines the pixels.</param>
    /// <param name="grayscale">Black and white: converts the image itself to greyscale, which also works when a
    /// printer driver ignores the "monochrome" option, and in the PDF.</param>
    /// <param name="dpi">Print resolution in pixels per inch.</param>
    /// <returns>JPEG (quality 95, without chroma subsampling), or PNG if the image has transparency; 8 bits per channel.</returns>
    /// <summary>Pixels of the image for a placement at <paramref name="dpi"/>, before the rotation onto the page.</summary>
    /// <param name="p">Placement on the page (millimetres).</param>
    /// <param name="dpi">Print resolution in pixels per inch.</param>
    /// <returns>Width and height in pixels, at least 1 each.</returns>
    public static (int Width, int Height) PixelSize(Placement p, int dpi)
    {
        dpi = Math.Max(1, dpi);
        var (wMm, hMm) = p.Rotated ? (p.Height, p.Width) : (p.Width, p.Height);
        return (Math.Max(1, (int)Math.Round(wMm / MmPerInch * dpi)), Math.Max(1, (int)Math.Round(hMm / MmPerInch * dpi)));
    }

    public static byte[] RenderForPrint(MagickImage source, ExportOptions o, Placement p, bool grayscale = false, int dpi = DefaultDpi)
    {
        dpi = Math.Max(1, dpi);
        var (w, h) = PixelSize(p, dpi);
        // With a canvas the placement is the canvas; the image itself is the part of it the canvas gives
        if (o.Canvas is { } canvas)
            (w, h) = (Math.Max(1, (int)Math.Round(w / canvas.Width)), Math.Max(1, (int)Math.Round(h / canvas.Height)));
        uint sw, sh;
        lock (source) (sw, sh) = (source.Width, source.Height);
        // Sharpening radius and grain are set for the export size; scaled with the image they look the same on paper
        var factor = w / (double)Math.Max(1, o.Width);
        var options = o with
        {
            Width = w,
            Height = h,
            Dpi = dpi,
            Filter = PrintFilter(sw, sh, w, h),
            SharpenSigma = o.SharpenSigma * factor,
            GrainScale = o.GrainScale * factor,
            Upscaled = null,   // no AI upscaler for the print: it would take far too long
            Color = ColorMode.ConvertToSrgb,
            Metadata = MetadataMode.RemoveAll,
        };

        using var img = ImageExporter.Render(source, options);
        if (p.Rotated)
        {
            img.Rotate(90);
            img.ResetPage();
        }

        // Brightness as perceived by the eye (ITU-R BT.709 luminance), not the plain average.
        if (grayscale)
            img.Grayscale(PixelIntensityMethod.Rec709Luminance);

        // PDFsharp reads only common variants: 8 bits per channel, colour (no greyscale or palette).
        // With Q16, ImageMagick would otherwise write for example a 16-bit PNG, and PDFsharp fails with
        // "Unsupported image format".
        img.Depth = 8;
        if (img.HasAlpha)
        {
            img.ColorType = ColorType.TrueColorAlpha;
            img.Format = MagickFormat.Png32;
        }
        else
        {
            img.ColorType = ColorType.TrueColor;
            img.Format = MagickFormat.Jpeg;
            img.Quality = 95;
            img.Settings.SetDefine(MagickFormat.Jpeg, "sampling-factor", "4:4:4");   // full colour resolution
        }

        return img.ToByteArray();
    }

    /// <summary>
    /// Filter for the print: Lanczos3 when reducing (keeps fine detail sharp), Mitchell when enlarging (B = C = 1/3, the
    /// balance between blur, ringing and jaggies found best in D. P. Mitchell, A. N. Netravali, "Reconstruction Filters in
    /// Computer Graphics", SIGGRAPH 1988; Lanczos would add bright halos at edges).
    /// </summary>
    /// <param name="sourceWidth">Width of the source in pixels.</param>
    /// <param name="sourceHeight">Height of the source in pixels.</param>
    /// <param name="width">Width to print in pixels.</param>
    /// <param name="height">Height to print in pixels.</param>
    /// <returns>Mitchell if the print has more pixels than the source, otherwise Lanczos3.</returns>
    public static ResampleFilter PrintFilter(uint sourceWidth, uint sourceHeight, int width, int height) =>
        (long)width * height > (long)sourceWidth * sourceHeight ? ResampleFilter.Mitchell : ResampleFilter.Lanczos3;

    /// <summary>
    /// Writes the page layout as a PDF.
    /// </summary>
    /// <param name="layout">Pages with placements in millimetres.</param>
    /// <param name="imageFor">Returns the encoded image of a placement (see <see cref="RenderForPrint"/>).</param>
    /// <param name="output">Target stream; it stays open.</param>
    /// <param name="cutMarks">Whether to draw cut marks at the image corners.</param>
    /// <param name="gapMm">Gap between the images in millimetres; determines the length of the cut marks.</param>
    /// <param name="title">Document title in the PDF metadata.</param>
    public static void WritePdf(LayoutResult layout, Func<Placement, byte[]> imageFor, Stream output,
        bool cutMarks, double gapMm, string title = "ImageConverter")
    {
        using var doc = new PdfDocument();
        doc.Info.Title = title;
        doc.Info.Creator = "ImageConverter";

        foreach (var page in layout.Pages)
        {
            var pdfPage = doc.AddPage();
            pdfPage.Width = XUnit.FromMillimeter(page.WidthMm);
            pdfPage.Height = XUnit.FromMillimeter(page.HeightMm);

            using var gfx = XGraphics.FromPdfPage(pdfPage);
            foreach (var p in page.Placements)
            {
                using var ms = new MemoryStream(imageFor(p));
                using var image = XImage.FromStream(ms);
                gfx.DrawImage(image, Pt(p.X), Pt(p.Y), Pt(p.Width), Pt(p.Height));
            }

            if (cutMarks && page.CutLines is { } lines)
                DrawCutLines(gfx, lines);
            else if (cutMarks)
                foreach (var p in page.Placements)
                    DrawCutMarks(gfx, p, gapMm);
        }

        doc.Save(output, closeStream: false);
    }

    private static double Pt(double mm) => XUnit.FromMillimeter(mm).Point;

    /// <summary>Width of the garland cutting lines in millimetres: as thin as a printer draws reliably.</summary>
    internal const double CutLineWidthMm = 0.1;

    /// <summary>Grey of the garland cutting lines (0–255): visible for the cutter, barely noticeable at the edge of a strip.</summary>
    internal const byte CutLineGrey = 185;

    /// <summary>Garland: very thin light grey lines across the printable area, on both sides of every row (column).</summary>
    private static void DrawCutLines(XGraphics gfx, IReadOnlyList<CutLine> lines)
    {
        var pen = new XPen(XColor.FromArgb(255, CutLineGrey, CutLineGrey, CutLineGrey), Pt(CutLineWidthMm));
        foreach (var l in lines)
            gfx.DrawLine(pen, Pt(l.X1), Pt(l.Y1), Pt(l.X2), Pt(l.Y2));
    }

    /// <summary>
    /// Draws fine corner marks outside the image, in the gap between the images. They show where to cut without
    /// reaching into the image. If the gap is too small, there is no room for them and no marks are drawn.
    /// </summary>
    private static void DrawCutMarks(XGraphics gfx, Placement p, double gapMm)
    {
        const double offset = 0.6;                      // space between image and mark (mm)
        var length = Math.Min(4.0, gapMm / 2 - offset); // never reaches the neighbouring image
        if (length < 0.8) return;

        var pen = new XPen(XColor.FromArgb(255, 90, 90, 90), Pt(0.12));
        double l = p.X, t = p.Y, r = p.X + p.Width, b = p.Y + p.Height;

        foreach (var (x, y, dx, dy) in new[] { (l, t, -1, -1), (r, t, 1, -1), (l, b, -1, 1), (r, b, 1, 1) })
        {
            // horizontal mark extending the edge, likewise a vertical one
            gfx.DrawLine(pen, Pt(x + dx * offset), Pt(y), Pt(x + dx * (offset + length)), Pt(y));
            gfx.DrawLine(pen, Pt(x), Pt(y + dy * offset), Pt(x), Pt(y + dy * (offset + length)));
        }
    }
}
