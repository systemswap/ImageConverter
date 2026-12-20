using ImageConverter.Core.Printing;

namespace ImageConverter.Tests;

/// <summary>
/// Garland print: images in their order, in rows or columns, never rotated, with cutting lines; sized by the size limits
/// (only a height: all the same height, only a width: all the same width, both: whichever is reached first) or each in
/// its own size.
/// </summary>
public class GarlandLayoutTests
{
    private const double Eps = 1e-6;
    private static readonly PaperSize A4 = PaperSize.Common[0];

    /// <summary>A4 landscape, margin 8 mm, gap 4 mm: printable 281 × 194 mm.</summary>
    /// <remarks>Without arguments all images 60 mm high (only a height limit).</remarks>
    private static LayoutOptions Garland(double? height = 60, int rows = 0, bool shrink = true,
        PageOrientation orientation = PageOrientation.Landscape, bool vertical = false, double? width = null) =>
        new(A4, orientation, 8, 4, AllowRotation: true, PackingMode.Garland, shrink, width, height, rows,
            GarlandVertical: vertical);

    /// <summary>Horizontal lines: their distance from the top edge.</summary>
    private static IEnumerable<double> Ys(LayoutPage page) => page.CutLines!.Select(l => Math.Round(l.Y1, 6));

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
        Assert.Equal([11 - 2, 71 + 2, 135 + 2, 199 + 2], Ys(page));
        Assert.All(lines, l => Assert.Equal(l.Y1, l.Y2, 6));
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
        Assert.Equal([15, 105, 195], Ys(r.Pages[0]));   // middle of the row gap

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
    public void OwnSizes_DifferentHeights_CentredInTheRow_OrAtTheTop_RowAsHighAsItsHighestImage()
    {
        // Each image in its own print size; 100 × 80, 60 × 40, 90 × 70 → one row (100 + 4 + 60 + 4 + 90 = 258)
        var items = new List<PrintItem> { new(1, 100, 80), new(2, 60, 40), new(3, 90, 70), new(4, 120, 100) };
        var centred = PrintLayout.Arrange(items, Garland(height: null)).Pages[0].Placements;
        Assert.Equal(centred[0].Y + 20, centred[1].Y, 6);                 // on the centre line of the row (80 high)
        Assert.Equal(centred[0].Y + 5, centred[2].Y, 6);

        var page = PrintLayout.Arrange(items, Garland(height: null) with { CenterVertically = false }).Pages[0];
        var p = page.Placements;

        Assert.Equal([1, 2, 3, 4], p.Select(x => x.ItemId));
        Assert.Equal([80, 40, 70, 100], p.Select(x => Math.Round(x.Height, 6)));
        Assert.All(p, x => Assert.Equal(1, x.Scale, 6));
        Assert.Equal(p[0].Y, p[1].Y, 6);                                  // top-aligned in the row
        Assert.Equal(p[0].Y, p[2].Y, 6);
        Assert.Equal(p[0].Y + 80 + 4, p[3].Y, 6);                         // next row below the highest image of the first
        // Block 80 + 4 + 100 = 184 in 194, centred; lines above, between and below
        Assert.Equal(8 + 5, p[0].Y, 6);
        Assert.Equal([11, 95, 199], Ys(page));
    }

    [Fact]
    public void SameWidth_HeightsFollowTheAspectRatio_AlignedAtTheTop()
    {
        // 80 mm wide: 4:3 → 60 high, 3:4 → 106.67 high, 2:1 → 40 high; a row holds 3 (3 × 80 + 2 × 4 = 248 ≤ 281)
        var items = new List<PrintItem> { new(1, 400, 300), new(2, 300, 400), new(3, 200, 100), new(4, 400, 300) };
        var p = PrintLayout.Arrange(items, Garland(width: 80, height: null) with { CenterVertically = false }).Pages[0].Placements;

        Assert.Equal([1, 2, 3, 4], p.Select(x => x.ItemId));
        Assert.All(p, x => Assert.Equal(80, x.Width, 6));
        Assert.Equal([60, 106.666667, 40, 60], p.Select(x => Math.Round(x.Height, 6)));
        Assert.Equal(p[0].Y, p[1].Y, 6);                                  // top-aligned
        Assert.Equal(p[0].Y, p[2].Y, 6);
        Assert.Equal(p[0].Y + 400 / 3.0 * 0.8 + 4, p[3].Y, 6);            // next row below the highest image
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithinBox_WhicheverLimitIsReachedFirst_Decides(bool vertical)
    {
        // At most 75 × 100 mm: 4:3 is limited by the width (75 × 56.25), 3:4 by both (75 × 100), 1:2 by the height
        // (50 × 100), 2:1 by the width (75 × 37.5); the same sizes in rows and in columns
        var items = new List<PrintItem> { new(1, 400, 300), new(2, 300, 400), new(3, 100, 200), new(4, 200, 100) };
        var p = PrintLayout.Arrange(items, Garland(width: 75, height: 100, vertical: vertical,
            orientation: vertical ? PageOrientation.Portrait : PageOrientation.Landscape)).Pages[0].Placements;

        Assert.Equal([1, 2, 3, 4], p.Select(x => x.ItemId));
        Assert.Equal([(75, 56.25), (75, 100), (50, 100), (75, 37.5)],
            p.Select(x => (Math.Round(x.Width, 6), Math.Round(x.Height, 6))));
        if (vertical)
        {
            // Column 194 × 281: 56.25 + 4 + 100 + 4 + 100 = 264.25, the fourth goes into the next column (75 wide + 4),
            // the narrower image in the middle of the column, the shorter column in the middle of the higher one
            Assert.Equal(p[0].X + 12.5, p[2].X, 6);
            Assert.Equal(p[0].Y + 60.25, p[1].Y, 6);
            Assert.Equal((p[0].X + 79, 8 + (281 - 37.5) / 2), (Math.Round(p[3].X, 6), Math.Round(p[3].Y, 6)));
        }
        else
        {
            // Row 281 wide: 75 + 4 + 75 + 4 + 50 = 208, the fourth (+ 4 + 75) no longer fits; the row is 100 high, the
            // images on its centre line; the shorter row in the middle of the wider one
            Assert.Equal(p[1].Y + 50, p[0].Y + 56.25 / 2, 6);
            Assert.Equal(p[1].Y, p[2].Y, 6);
            Assert.Equal(p[0].X + 79, p[1].X, 6);
            Assert.Equal((8 + (281 - 75) / 2.0, p[1].Y + 104), (Math.Round(p[3].X, 6), Math.Round(p[3].Y, 6)));
        }
    }

    [Fact]
    public void WithinBox_WithoutValidSize_PlacesNothing() =>
        Assert.Equal(2, PrintLayout.Arrange(Photos(2), Garland(width: 0, height: 100)).NotPlaced.Count);

    [Fact]
    public void Columns_TopToBottom_ThenLeftToRight_WithVerticalCutLines()
    {
        // Portrait A4 (printable 194 × 281), columns of photos 80 mm wide (same width) → 60 mm high: 4 per column
        // (4 × 60 + 3 × 4 = 252 ≤ 281), 2 columns per sheet (80 + 4 + 80 = 164 ≤ 194)
        var r = PrintLayout.Arrange(Photos(10), Garland(width: 80, height: null, vertical: true,
            orientation: PageOrientation.Portrait));

        Assert.Equal(2, r.Pages.Count);
        var p = r.Pages[0].Placements;
        Assert.Equal(8, p.Count);
        Assert.Equal(Enumerable.Range(1, 8), p.Select(x => x.ItemId));
        Assert.All(p, x => Assert.False(x.Rotated));
        Assert.All(p, x => Assert.Equal((80, 60), (Math.Round(x.Width, 6), Math.Round(x.Height, 6))));
        Assert.Equal(p[0].X, p[3].X, 6);                                  // first column: images 1–4 one below the other
        Assert.Equal(p[0].Y + 64, p[1].Y, 6);
        Assert.Equal(p[0].X + 84, p[4].X, 6);                             // second column to the right
        Assert.Equal(p[0].Y, p[4].Y, 6);
        // Centred: columns 164 in 194 → 15 mm extra on the left; column 252 in 281 → 14.5 mm extra at the top
        Assert.Equal(8 + 15, p[0].X, 6);
        Assert.Equal(8 + 14.5, p[0].Y, 6);

        // Vertical lines left and right of every column, across the printable height, in the middle of the gap
        var lines = r.Pages[0].CutLines!;
        Assert.Equal([21, 105, 189], lines.Select(l => Math.Round(l.X1, 6)));
        Assert.All(lines, l => Assert.Equal(l.X1, l.X2, 6));
        Assert.All(lines, l => Assert.Equal((8, 297 - 8), (Math.Round(l.Y1, 6), Math.Round(l.Y2, 6))));
    }

    [Fact]
    public void Columns_SameHeight_OwnColumnWidth_AlignedAtTheLeft()
    {
        // 50 mm high in columns: 4:3 → 66.67 wide, 2:1 → 100 wide; a column is as wide as its widest image
        var items = new List<PrintItem> { new(1, 400, 300), new(2, 200, 100), new(3, 400, 300), new(4, 400, 300), new(5, 400, 300) };
        var p = PrintLayout.Arrange(items, Garland(height: 50, vertical: true,
            orientation: PageOrientation.Landscape, rows: 2) with { CenterHorizontally = false }).Pages[0].Placements;

        Assert.All(p, x => Assert.Equal(50, x.Height, 6));
        Assert.Equal(p[0].X, p[1].X, 6);                                  // left-aligned in the column
        Assert.Equal(p[0].X + 100 + 4, p[3].X, 6);                        // 194 high: 3 per column (3 × 50 + 2 × 4), next column after the widest
    }

    [Fact]
    public void Rows_CentredRelativeToEachOther_OrAlignedAtTheLeft_BlockStaysCentred()
    {
        // 5 photos 80 × 60 in rows of 3: rows 248 and 164 wide, the block 248 × 124 in the middle of 281 × 194
        var centred = PrintLayout.Arrange(Photos(5), Garland()).Pages[0].Placements;
        Assert.Equal((8 + (281 - 248) / 2.0, 8 + (194 - 124) / 2.0), (centred[0].X, centred[0].Y));
        Assert.Equal(centred[0].X + (248 - 164) / 2.0, centred[3].X, 6);   // second row in the middle of the first

        var left = PrintLayout.Arrange(Photos(5), Garland() with { CenterHorizontally = false }).Pages[0].Placements;
        Assert.Equal(centred[0].X, left[0].X, 6);                         // the block does not move
        Assert.Equal(left[0].X, left[3].X, 6);                            // the rows start one below the other
    }

    [Fact]
    public void Columns_CentringFollowsTheDirection()
    {
        // 50 mm high in columns on landscape A4 (194 high: 3 per column): 4:3 → 66.67 wide, 2:1 → 100 wide.
        // Column 1: images 1–3 (100 wide, 158 high), column 2: image 4 (50 high)
        var items = new List<PrintItem> { new(1, 400, 300), new(2, 200, 100), new(3, 400, 300), new(4, 400, 300) };
        var o = Garland(height: 50, vertical: true, orientation: PageOrientation.Landscape);

        var both = PrintLayout.Arrange(items, o).Pages[0].Placements;
        Assert.Equal(both[1].X + (100 - 200 / 3.0) / 2, both[0].X, 6);    // "horizontally": the narrower image in the middle of the column
        Assert.Equal(both[0].Y + (158 - 50) / 2.0, both[3].Y, 6);         // "vertically": the short column in the middle of the high one

        var none = PrintLayout.Arrange(items, o with { CenterHorizontally = false, CenterVertically = false }).Pages[0].Placements;
        Assert.Equal(none[1].X, none[0].X, 6);                            // aligned at the left of the column
        Assert.Equal(none[0].Y, none[3].Y, 6);                            // columns aligned at the top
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
}
