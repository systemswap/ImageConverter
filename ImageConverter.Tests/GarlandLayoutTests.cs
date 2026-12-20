using ImageConverter.Core.Imaging;
using ImageConverter.Core.Printing;
using ImageMagick;

namespace ImageConverter.Tests;

/// <summary>Garland print: all images at the same height, in their order, in rows, never rotated, with cutting lines.</summary>
public class GarlandLayoutTests
{
    private const double Eps = 1e-6;
    private static readonly PaperSize A4 = PaperSize.Common[0];

    /// <summary>A4 landscape, margin 8 mm, gap 4 mm: printable 281 × 194 mm.</summary>
    private static LayoutOptions Garland(double height = 60, int rows = 0, bool shrink = true,
        PageOrientation orientation = PageOrientation.Landscape) =>
        new(A4, orientation, 8, 4, AllowRotation: true, PackingMode.Garland, shrink, height, rows);

    /// <summary>Photos 4:3 in whatever print size: the garland scales them to its height anyway.</summary>
    private static List<PrintItem> Photos(int count, double w = 400, double h = 300) =>
        Enumerable.Range(1, count).Select(i => new PrintItem(i, w, h)).ToList();

    [Fact]
    public void SixtyPhotos_ThreeRowsOfThree_InTheirOrder_SameHeight_NeverRotated()
    {
        // 60 mm high → 80 mm wide; a row holds 3 (3 × 80 + 2 × 4 = 248 ≤ 281), a sheet 3 rows ((194 + 4) / 64 = 3.09)
        var r = PrintLayout.Arrange(Photos(60), Garland());

        Assert.Empty(r.NotPlaced);
        Assert.Equal(7, r.Pages.Count);                                   // 9 per sheet, 6 on the last
        Assert.All(r.Pages.Take(6), p => Assert.Equal(9, p.Placements.Count));
        Assert.Equal(6, r.Pages[^1].Placements.Count);
        var all = r.Pages.SelectMany(p => p.Placements).ToList();
        Assert.Equal(Enumerable.Range(1, 60), all.Select(p => p.ItemId));   // order kept: row by row, left to right
        Assert.All(all, p => Assert.False(p.Rotated));
        Assert.All(all, p => Assert.Equal(60, p.Height, 6));
        Assert.All(all, p => Assert.Equal(80, p.Width, 6));

        // Rows centred: block of 3 × 60 + 2 × 4 = 188 in 194 → 3 mm extra at the top; a row of 248 in 281 → 16.5 mm left
        var first = r.Pages[0].Placements;
        Assert.Equal(8 + 3, first[0].Y, 6);
        Assert.Equal(8 + 16.5, first[0].X, 6);
        Assert.Equal(first[0].X + 84, first[1].X, 6);                     // next image after the gap
        Assert.Equal(first[0].Y + 64, first[3].Y, 6);                     // next row after the gap
    }

    [Fact]
    public void CutLines_AboveAndBelowEveryRow_AcrossThePrintableArea()
    {
        var page = PrintLayout.Arrange(Photos(9), Garland()).Pages[0];

        // 3 rows → 4 lines: above the first, between the rows (one for both), below the last; in the middle of the gap
        Assert.NotNull(page.CutLines);
        var lines = page.CutLines!;
        Assert.Equal(4, lines.Count);
        Assert.Equal([11 - 2, 71 + 2, 135 + 2, 199 + 2], lines.Select(l => Math.Round(l.Y, 6)));
        Assert.All(lines, l => Assert.Equal(8, l.X1, 6));
        Assert.All(lines, l => Assert.Equal(297 - 8, l.X2, 6));
    }

    [Fact]
    public void OneRow_SitsInTheMiddleOfTheSheet()
    {
        var r = PrintLayout.Arrange(Photos(5), Garland(rows: 1));

        Assert.Equal(2, r.Pages.Count);                                   // 3 per row, one row per sheet
        Assert.All(r.Pages.SelectMany(p => p.Placements), p => Assert.Equal(8 + (194 - 60) / 2.0, p.Y, 6));
        Assert.Equal(2, r.Pages[0].CutLines!.Count);
    }

    [Fact]
    public void RowGap_SeparatesTheRows_ImageGapStaysWithinTheRow()
    {
        // Row gap 30 mm: two rows of 60 mm need 150 mm, a third would need 240 > 194 → 2 rows per sheet
        var r = PrintLayout.Arrange(Photos(6), Garland() with { GarlandRowGapMm = 30 });

        Assert.Single(r.Pages);
        var p = r.Pages[0].Placements;
        Assert.Equal(8 + (194 - 150) / 2.0, p[0].Y, 6);                  // block centred: 30 mm
        Assert.Equal(p[0].Y + 90, p[3].Y, 6);                             // next row after 60 + 30
        Assert.Equal(p[0].X + 84, p[1].X, 6);                             // within the row still 4 mm
        Assert.Equal([15, 105, 195], r.Pages[0].CutLines!.Select(l => Math.Round(l.Y, 6)));   // middle of the row gap

        // Without a row gap of its own the rows are as far apart as the images
        var same = PrintLayout.Arrange(Photos(6), Garland()).Pages[0].Placements;
        Assert.Equal(same[0].Y + 64, same[3].Y, 6);
    }

    [Fact]
    public void DifferentWidths_StayInOrder_AndWrapWhenTheRowIsFull()
    {
        // 60 mm high: 120, 45, 120, 45 mm wide → 120 + 4 + 45 + 4 + 120 = 293 > 281: the third starts a new row
        var items = new List<PrintItem> { new(1, 200, 100), new(2, 75, 100), new(3, 200, 100), new(4, 75, 100) };
        var p = PrintLayout.Arrange(items, Garland()).Pages[0].Placements;

        Assert.Equal([1, 2, 3, 4], p.Select(x => x.ItemId));
        Assert.Equal(p[0].Y, p[1].Y, 6);
        Assert.True(p[2].Y > p[1].Y + 60);
        Assert.Equal(p[2].Y, p[3].Y, 6);
    }

    [Fact]
    public void TooHigh_WithoutShrink_IsReported_WithShrink_FillsTheHeight()
    {
        Assert.Equal(3, PrintLayout.Arrange(Photos(3), Garland(height: 250, shrink: false)).NotPlaced.Count);

        var r = PrintLayout.Arrange(Photos(3), Garland(height: 250, shrink: true));
        Assert.Empty(r.NotPlaced);
        Assert.All(r.Pages.SelectMany(p => p.Placements), p => Assert.Equal(194, p.Height, 6));
    }

    [Fact]
    public void Panorama_WiderThanTheSheet_IsScaledDown()
    {
        // 60 mm high → 480 mm wide, more than 281: scaled to 281 × 35.125, the row as high as the image, centred on the sheet
        var p = PrintLayout.Arrange([new PrintItem(1, 800, 100)], Garland(rows: 1)).Pages[0].Placements[0];
        Assert.Equal(281, p.Width, 6);
        Assert.Equal(35.125, p.Height, 6);
        Assert.Equal(8 + (194 - 35.125) / 2, p.Y, 6);
        Assert.False(p.Rotated);
    }

    [Fact]
    public void OwnSizes_DifferentHeights_AlignedAtTheTop_RowAsHighAsItsHighestImage()
    {
        // Height 0: each image in its own print size; 100 × 80, 60 × 40, 90 × 70 → one row (100 + 4 + 60 + 4 + 90 = 258)
        var items = new List<PrintItem> { new(1, 100, 80), new(2, 60, 40), new(3, 90, 70), new(4, 120, 100) };
        var page = PrintLayout.Arrange(items, Garland(height: 0)).Pages[0];
        var p = page.Placements;

        Assert.Equal([1, 2, 3, 4], p.Select(x => x.ItemId));
        Assert.Equal([80, 40, 70, 100], p.Select(x => Math.Round(x.Height, 6)));
        Assert.All(p, x => Assert.Equal(1, x.Scale, 6));
        Assert.Equal(p[0].Y, p[1].Y, 6);                                  // top-aligned in the row
        Assert.Equal(p[0].Y, p[2].Y, 6);
        Assert.Equal(p[0].Y + 80 + 4, p[3].Y, 6);                         // next row below the highest image of the first
        // Block 80 + 4 + 100 = 184 in 194, centred; lines above, between and below
        Assert.Equal(8 + 5, p[0].Y, 6);
        Assert.Equal([11, 95, 199], page.CutLines!.Select(l => Math.Round(l.Y, 6)));
    }

    [Fact]
    public void Automatic_TakesTheOrientationWithFewerSheets()
    {
        // Wide photos 3:1: landscape holds 1 per row (180 + 4 + 180 > 281) in 3 rows; portrait 1 per row in 4 rows
        var auto = PrintLayout.Arrange(Photos(12, 300, 100), Garland(orientation: PageOrientation.Auto));
        var portrait = PrintLayout.Arrange(Photos(12, 300, 100), Garland(orientation: PageOrientation.Portrait));
        var landscape = PrintLayout.Arrange(Photos(12, 300, 100), Garland(orientation: PageOrientation.Landscape));
        Assert.Equal(Math.Min(portrait.Pages.Count, landscape.Pages.Count), auto.Pages.Count);
    }

    [Fact]
    public void RenderForPrint_Garland_UsesAtLeast300Dpi()
    {
        // 72 DPI setting, 4000 × 3000 px; printed 80 × 60 mm → 945 × 709 px at 300 DPI, not 227 × 170 at 72
        using var image = new MagickImage(MagickColors.Gray, 4000, 3000);
        var o = new ExportOptions(OutputFormat.Png, 90, false, 4000, 3000, ResampleFilter.Lanczos3, false,
            0, 0, 1, 72, MetadataMode.RemoveAll, ColorMode.ConvertToSrgb, new Adjustments());
        var p = new Placement(1, 0, 0, 80, 60, false, 80 / (4000 / 72.0 * 25.4));

        using var printed = new MagickImage(PrintDocument.RenderForPrint(image, o, p, minDpi: 300));
        Assert.Equal(945u, printed.Width);
        Assert.Equal(709u, printed.Height);
    }
}
