using ImageConverter.Core.Ai;
using ImageConverter.Core.Ai.Upscale;
using ImageConverter.Core.Imaging;
using ImageMagick;

namespace ImageConverter.Tests;

/// <summary>Tests the magic wand: tolerance, contiguous or whole image, sample square, combining clicks, removal without a model.</summary>
public class MagicWandTests
{
    private const int W = 60, H = 40;

    /// <summary>
    /// Light grey background (0.8) with two separate red squares (10…19 and 40…49 across, 10…29 down) and a slightly darker
    /// grey stripe (0.72) at the bottom (rows 34…39), connected to the background.
    /// </summary>
    private static float[] Scene()
    {
        var rgb = new float[W * H * 3];
        for (var y = 0; y < H; y++)
        for (var x = 0; x < W; x++)
        {
            var i = (y * W + x) * 3;
            var red = y is >= 10 and < 30 && (x is >= 10 and < 20 || x is >= 40 and < 50);
            var stripe = y >= 34;
            (rgb[i], rgb[i + 1], rgb[i + 2]) = red ? (0.9f, 0.1f, 0.1f) : stripe ? (0.72f, 0.72f, 0.72f) : (0.8f, 0.8f, 0.8f);
        }
        return rgb;
    }

    private static readonly WandImage Image = new(Scene(), W, H);

    private static (int, int) Same(double x, double y) => ((int)x, (int)y);

    private static int Count(float[] selection) => selection.Count(v => v >= 0.5f);

    [Fact]
    public void Threshold_IsQuadratic_FromNothingToEverything()
    {
        Assert.Equal(0f, MagicWand.Threshold(0));
        Assert.Equal(0.09f, MagicWand.Threshold(30), 4);
        Assert.Equal(1f, MagicWand.Threshold(100));
        Assert.Equal(1f, MagicWand.Threshold(250));     // clamped
        Assert.Equal(0f, MagicWand.Threshold(double.NaN));
    }

    [Fact]
    public void Contiguous_SelectsOnlyTheClickedSquare_WholeImageBoth()
    {
        var one = MagicWand.Area(Image, 12, 12, 20, contiguous: true, sample: 1, smooth: false);
        Assert.Equal(200, Count(one));
        Assert.Equal(1f, one[12 * W + 15]);
        Assert.Equal(0f, one[12 * W + 45]);

        var both = MagicWand.Area(Image, 12, 12, 20, contiguous: false, sample: 1, smooth: false);
        Assert.Equal(400, Count(both));
        Assert.Equal(1f, both[12 * W + 45]);
    }

    [Fact]
    public void Tolerance_DecidesWhetherTheDarkerStripeBelongs()
    {
        // grey 0.8 against 0.72: Oklab distance 0.064 (tolerance 26 accepts 0.0676, 25 only 0.0625)
        var strict = MagicWand.Area(Image, 2, 2, 25, contiguous: true, sample: 1, smooth: false);
        var loose = MagicWand.Area(Image, 2, 2, 26, contiguous: true, sample: 1, smooth: false);
        Assert.Equal(W * 34 - 400, Count(strict));
        Assert.Equal(W * H - 400, Count(loose));
        Assert.Equal(1f, MagicWand.Area(Image, 2, 2, 0, contiguous: true, sample: 1, smooth: false)[3 * W + 3]);   // exactly the same colour
    }

    [Fact]
    public void Sample_AveragesTheSquare_AroundTheClick()
    {
        // At the edge of the stripe a 5 × 5 square is mixed (2 rows 0.8, 3 rows 0.72): its mean lies between both greys
        // (0.038 and 0.026 away), so a tolerance that takes only the stripe from a single pixel (0.064 away from the
        // background) takes both
        var single = MagicWand.Area(Image, 2, 34, 22, contiguous: true, sample: 1, smooth: false);
        var mean = MagicWand.Area(Image, 2, 34, 22, contiguous: true, sample: 5, smooth: false);
        Assert.Equal(W * 6, Count(single));
        Assert.Equal(W * H - 400, Count(mean));
    }

    [Fact]
    public void ClickOutside_SelectsNothing_TheClickedPixelAlways()
    {
        Assert.Equal(0, Count(MagicWand.Area(Image, -1, 5, 100, true, 1, false)));
        Assert.Equal(0, Count(MagicWand.Area(Image, W, 5, 100, true, 1, false)));
        // a 5 × 5 square at the corner of a red square averages red and grey; the clicked pixel still counts
        var corner = MagicWand.Area(Image, 10, 10, 0, contiguous: true, sample: 5, smooth: false);
        Assert.Equal(1f, corner[10 * W + 10]);
    }

    [Fact]
    public void Steps_AddSubtractInvertAndNew_Combine()
    {
        WandStep Click(WandOp op, int x, int y, bool contiguous = true) => new(op, x, y, 20, contiguous, 1);

        var add = MagicWand.Select(Image, [Click(WandOp.New, 12, 12), Click(WandOp.Add, 42, 12)], Same, false);
        Assert.Equal(400, Count(add));
        var subtract = MagicWand.Select(Image, [Click(WandOp.New, 12, 12, contiguous: false), Click(WandOp.Subtract, 42, 12)], Same, false);
        Assert.Equal(200, Count(subtract));
        Assert.Equal(1f, subtract[12 * W + 12]);
        var inverted = MagicWand.Select(Image, [Click(WandOp.New, 12, 12), WandStep.Inverted], Same, false);
        Assert.Equal(W * H - 200, Count(inverted));
        var fresh = MagicWand.Select(Image, [Click(WandOp.New, 12, 12), Click(WandOp.New, 2, 2)], Same, false);
        Assert.Equal(0f, fresh[12 * W + 12]);
        // starting with "add" or "invert": from nothing selected
        Assert.Equal(W * H, Count(MagicWand.Select(Image, [WandStep.Inverted], Same, false)));
        Assert.Equal(200, Count(MagicWand.Select(Image, [Click(WandOp.Add, 42, 12)], Same, false)));
    }

    [Fact]
    public void Smooth_SoftensOnlyTheEdge()
    {
        var hard = MagicWand.Area(Image, 12, 12, 20, contiguous: true, sample: 1, smooth: false);
        var soft = MagicWand.Area(Image, 12, 12, 20, contiguous: true, sample: 1, smooth: true);
        Assert.Equal(1f, soft[20 * W + 15]);                 // inside
        Assert.Equal(0f, soft[20 * W + 25]);                 // outside, away from the edge
        Assert.InRange(soft[20 * W + 10], 0.5f, 0.99f);      // edge pixel inside: 6 of 9
        Assert.InRange(soft[20 * W + 9], 0.01f, 0.5f);       // edge pixel outside: 3 of 9
        Assert.Equal(4f / 9, soft[10 * W + 10], 5);          // corner: 4 of 9
        Assert.Equal(hard.Sum(), soft.Sum(), 3);             // the area stays (a 3 × 3 mean along the edge)
    }

    [Fact]
    public void Selector_GivesTheSameAsComputingFromScratch()
    {
        var selector = new WandSelector(Image, Same);
        List<WandStep> steps = [new(WandOp.New, 2, 2, 20, true, 1)];
        AssertSame(steps);
        steps.Add(new(WandOp.Add, 12, 12, 20, true, 1));
        AssertSame(steps);
        steps[^1] = steps[^1] with { Tolerance = 40, Contiguous = false };   // the slider changes the last click
        AssertSame(steps);
        steps.Add(WandStep.Inverted);
        AssertSame(steps);
        steps.RemoveAt(steps.Count - 1);                                     // undo
        AssertSame(steps);
        steps.RemoveRange(1, steps.Count - 1);
        AssertSame(steps);
        Assert.Equal(new float[W * H], selector.Select([], true));

        void AssertSame(List<WandStep> s)
        {
            foreach (var smooth in new[] { false, true })
                Assert.Equal(MagicWand.Select(Image, s, Same, smooth), selector.Select(s, smooth));
        }
    }

    [Fact]
    public void WandImage_RejectsWrongSize()
    {
        Assert.Throws<ArgumentException>(() => new WandImage(new float[10], 2, 2));
        Assert.Throws<ArgumentException>(() => new WandImage([], 0, 0));
    }

    /// <summary>Grey background with a red square, as a 16-bit image.</summary>
    private static MagickImage Photo(int w, int h)
    {
        var img = new MagickImage(MagickColors.Black, (uint)w, (uint)h) { Depth = 16 };
        var data = new ushort[w * h * 3];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var red = x >= w / 3 && x < 2 * w / 3 && y >= h / 3 && y < 2 * h / 3;
            var i = (y * w + x) * 3;
            (data[i], data[i + 1], data[i + 2]) = red ? ((ushort)58982, (ushort)6553, (ushort)6553) : ((ushort)52428, (ushort)52428, (ushort)52428);
        }
        using (var pixels = img.GetPixelsUnsafe()) pixels.SetArea(0, 0, (uint)w, (uint)h, data);
        return img;
    }

    [Fact]
    public void WithoutModel_TheSelectionBecomesTransparent_TheRestStaysExactly()
    {
        using var img = Photo(300, 200);
        var region = new SourceRect(0, 0, 300, 200);
        var mask = BackgroundRemover.Plain(img, region);
        Assert.All(mask.Alpha, a => Assert.Equal(1f, a));
        var selection = MagicWand.Select(new WandImage(mask.Guide, mask.Width, mask.Height), [new WandStep(WandOp.New, 5, 5, 20, true, 1)],
            (x, y) => BackgroundRemover.ToWorkGrid(region, x, y), smooth: true);
        var marked = BackgroundRemover.WithoutSelection(mask, selection);
        var alpha = BackgroundRemover.Edit(marked, [], null);
        using var result = BackgroundRemover.Compose(img, marked, alpha, BackgroundMode.Transparent, 0, CancellationToken.None);

        using var pixels = result.GetPixelsUnsafe();
        var rgba = pixels.ToShortArray(0, 0, 300, 200, "RGBA")!;
        int At(int x, int y, int c) => rgba[(y * 300 + x) * 4 + c];
        Assert.Equal(0, At(10, 10, 3));                         // background: transparent
        Assert.Equal(0, At(290, 190, 3));
        Assert.Equal(65535, At(150, 100, 3));                   // the square: opaque, colour unchanged
        Assert.InRange(At(150, 100, 0), 58982 - 64, 58982 + 64);
        Assert.InRange(At(150, 100, 1), 6553 - 64, 6553 + 64);
    }

    [Fact]
    public void WorkGrid_MapsPixelsOfLargeRegions_OntoTheReducedGrid()
    {
        var region = new SourceRect(100, 50, 4096, 2048);
        Assert.Equal((2048, 1024), BackgroundRemover.WorkSize(region));
        Assert.Equal((0, 0), BackgroundRemover.ToWorkGrid(region, 100, 50));
        Assert.Equal((1000, 500), BackgroundRemover.ToWorkGrid(region, 2100.5, 1050.5));
        Assert.Equal(-1, BackgroundRemover.ToWorkGrid(region, 99, 50).X);   // outside the region: outside the grid
    }

    [Fact]
    public void WithoutSelection_RejectsAnotherSize()
    {
        var mask = new BackgroundMask(new SourceRect(0, 0, 2, 2), 2, 2, [1, 1, 1, 1], new float[12]);
        Assert.Throws<ArgumentException>(() => BackgroundRemover.WithoutSelection(mask, [1]));
        Assert.Equal([0f, 1, 0.5f, 1], BackgroundRemover.WithoutSelection(mask, [1, 0, 0.5f, -3]).Alpha);
    }
}
