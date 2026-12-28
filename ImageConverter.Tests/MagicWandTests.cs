using ImageConverter.Ai;
using ImageConverter.Core.Ai;
using ImageConverter.Core.Ai.Upscale;
using ImageConverter.Core.Imaging;
using ImageConverter.ViewModels;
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

    private static int Count(bool[] area) => area.Count(v => v);

    /// <summary>The same limit for colour and for lightness: (tolerance / 100)².</summary>
    private static WandTolerance T(double tolerance) => new WandTolerance(tolerance, null).Separate();

    [Fact]
    public void Tolerances_AreQuadratic_FromNothingToEverything()
    {
        Assert.Equal(0f, WandTolerance.LightnessLimit(0));
        Assert.Equal(0.09f, WandTolerance.LightnessLimit(30), 4);
        Assert.Equal(1f, WandTolerance.LightnessLimit(100));
        Assert.Equal(1f, WandTolerance.LightnessLimit(250));     // clamped
        Assert.Equal(0f, WandTolerance.LightnessLimit(double.NaN));
        Assert.Equal(0.0576f, WandTolerance.ColourLimit(30), 4);

        // 100 accepts every colour: green and magenta are the furthest apart in sRGB
        var far = new WandImage([0, 1, 0, 1, 0, 1], 2, 1);
        Assert.Equal(2, Count(MagicWand.Area(far, 0, 0, new(100, 100), true, 1)));
        Assert.Equal(1, Count(MagicWand.Area(far, 0, 0, new(95, 100), true, 1)));
        // greys are one colour, whatever their lightness, also with tolerance 0 for the colour
        var greys = new WandImage(Enumerable.Range(0, 256).SelectMany(v => new[] { v / 255f, v / 255f, v / 255f }).ToArray(), 256, 1);
        Assert.Equal(256, Count(MagicWand.Area(greys, 200, 0, new(0, 100), true, 1)));
        Assert.Equal(1, Count(MagicWand.Area(greys, 200, 0, new(100, 0), true, 1)));
    }

    /// <summary>
    /// Paper in uneven light (grey 0.85 on the left, 0.5 on the right) with strokes of red ink, thick and thin (rows 5…8 and
    /// 15…16, the thin ones half as strong), and black print (rows 25…28).
    /// </summary>
    private static WandImage Worksheet()
    {
        const int w = 100, h = 34;
        var rgb = new float[w * h * 3];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var light = 0.85f - 0.35f * x / (w - 1);
            var ink = x % 20 is < 4 or > 15 ? 0 : y is >= 5 and < 9 ? 1f : y is 15 or 16 ? 0.5f : 0f;
            var print = y is >= 25 and < 29 && x % 10 < 5;
            var i = (y * w + x) * 3;
            (rgb[i], rgb[i + 1], rgb[i + 2]) = print ? (0.1f, 0.1f, 0.1f) : (light * (1 - 0.1f * ink), light * (1 - 0.55f * ink), light * (1 - 0.5f * ink));
        }
        return new WandImage(rgb, w, h);
    }

    [Fact]
    public void RedWriting_OnPaperInUnevenLight_CanBeSelectedWithoutThePaper()
    {
        var image = Worksheet();
        bool Red(int i) => image.Rgb[i * 3] - image.Rgb[i * 3 + 1] > 0.05f;
        (int Red, int Other) Selected(WandTolerance tolerance)
        {
            var area = MagicWand.Area(image, 50, 6, tolerance, contiguous: false, sample: 1);
            return (Enumerable.Range(0, area.Length).Count(i => area[i] && Red(i)), Enumerable.Range(0, area.Length).Count(i => area[i] && !Red(i)));
        }
        var all = Enumerable.Range(0, 100 * 34).Count(Red);

        // With a lightness tolerance of its own the hue tolerance has a wide range that takes all of the writing and nothing else
        for (var colour = 34; colour <= 40; colour++) Assert.Equal((all, 0), Selected(new(colour, 60)));
        // One tolerance for both together has none: before the last stroke is in, the paper comes along (No. 140)
        for (var both = 1; both <= 100; both++) Assert.True(Selected(new(both, null)) is var (red, other) && (red < all || other > 0));
    }

    [Fact]
    public void Tolerance_AsText_DoesNotCallItself() =>
        Assert.Contains("35", new WandStep(WandOp.New, 1, 2, new(30, 35), true, 1).ToString());

    [Fact]
    public void JointTolerance_AsInOlderProjectFiles_ComparesTheDistanceOfBothTogether()
    {
        // 0.05 lighter and 0.05 more red each: within 0.06 on their own, together 0.071 away
        var limits = new WandTolerance(Math.Sqrt(0.06) * 100, null);
        Assert.False(limits.ToLimits().Accept(0.05f, 0.05f, 0));
        Assert.True(limits.ToLimits().Accept(0.05f, 0.03f, 0));
        Assert.True(limits.Separate().ToLimits().Accept(0.05f, 0.05f, 0));
        Assert.Equal(limits, WandTolerance.Larger(limits, new(10, null)));                 // both joint: stays joint
        Assert.Equal(new WandTolerance(50, 40), WandTolerance.Larger(new(50, 20), new(10, 40)));
    }

    [Fact]
    public void ColourAt_IsTheColourAClickComparesWith()
    {
        var red = Image.ColourAt(12, 12, 1)!.Value;                                         // 0.9, 0.1, 0.1
        Assert.True(red.R is 229 or 230 && red.G is 25 or 26 && red.B is 25 or 26, $"{red}");
        Assert.Equal(((byte)204, (byte)204, (byte)204), Image.ColourAt(2, 2, 5)!.Value);
        var mixed = Image.ColourAt(10, 15, 3)!.Value;                                       // edge of the square: 2/3 red, 1/3 grey
        Assert.InRange(mixed.G, 60, 160);
        Assert.Null(Image.ColourAt(-1, 5, 1));
        Assert.Null(Image.ColourAt(W, 5, 5));
        Assert.Equal(Image.ColourAt(12, 12, 1), new WandSelector(Image, Same).ColourAt(12.7, 12.2, 1));
        Assert.Null(new WandSelector(Image, Same).ColourAt(double.NaN, 3, 1));
    }

    [Fact]
    public void Contiguous_SelectsOnlyTheClickedSquare_WholeImageBoth()
    {
        var one = MagicWand.Area(Image, 12, 12, T(20), contiguous: true, sample: 1);
        Assert.Equal(200, Count(one));
        Assert.True(one[12 * W + 15]);
        Assert.False(one[12 * W + 45]);

        var both = MagicWand.Area(Image, 12, 12, T(20), contiguous: false, sample: 1);
        Assert.Equal(400, Count(both));
        Assert.True(both[12 * W + 45]);
    }

    [Fact]
    public void Tolerance_DecidesWhetherTheDarkerStripeBelongs()
    {
        // grey 0.8 against 0.72: Oklab distance 0.064 (tolerance 26 accepts 0.0676, 25 only 0.0625)
        var strict = MagicWand.Area(Image, 2, 2, T(25), contiguous: true, sample: 1);
        var loose = MagicWand.Area(Image, 2, 2, T(26), contiguous: true, sample: 1);
        Assert.Equal(W * 34 - 400, Count(strict));
        Assert.Equal(W * H - 400, Count(loose));
        Assert.True(MagicWand.Area(Image, 2, 2, T(0), contiguous: true, sample: 1)[3 * W + 3]);   // exactly the same colour
    }

    [Fact]
    public void Sample_AveragesTheSquare_AroundTheClick()
    {
        // At the edge of the stripe a 5 × 5 square is mixed (2 rows 0.8, 3 rows 0.72): its mean lies between both greys
        // (0.038 and 0.026 away), so a tolerance that takes only the stripe from a single pixel (0.064 away from the
        // background) takes both
        var single = MagicWand.Area(Image, 2, 34, T(22), contiguous: true, sample: 1);
        var mean = MagicWand.Area(Image, 2, 34, T(22), contiguous: true, sample: 5);
        Assert.Equal(W * 6, Count(single));
        Assert.Equal(W * H - 400, Count(mean));
    }

    [Fact]
    public void ClickOutside_SelectsNothing_TheClickedPixelAlways()
    {
        Assert.Equal(0, Count(MagicWand.Area(Image, -1, 5, T(100), true, 1)));
        Assert.Equal(0, Count(MagicWand.Area(Image, W, 5, T(100), true, 1)));
        // a 5 × 5 square at the corner of a red square averages red and grey; the clicked pixel still counts
        var corner = MagicWand.Area(Image, 10, 10, T(0), contiguous: true, sample: 5);
        Assert.True(corner[10 * W + 10]);
    }

    [Fact]
    public void Steps_AddSubtractInvertAndNew_Combine()
    {
        WandStep Click(WandOp op, int x, int y, bool contiguous = true) => new(op, x, y, T(20), contiguous, 1);

        var add = MagicWand.Select(Image, [Click(WandOp.New, 12, 12), Click(WandOp.Add, 42, 12)], Same);
        Assert.Equal(400, Count(add));
        var subtract = MagicWand.Select(Image, [Click(WandOp.New, 12, 12, contiguous: false), Click(WandOp.Subtract, 42, 12)], Same);
        Assert.Equal(200, Count(subtract));
        Assert.Equal(1f, subtract[12 * W + 12]);
        var inverted = MagicWand.Select(Image, [Click(WandOp.New, 12, 12), WandStep.Inverted], Same);
        Assert.Equal(W * H - 200, Count(inverted));
        var fresh = MagicWand.Select(Image, [Click(WandOp.New, 12, 12), Click(WandOp.New, 2, 2)], Same);
        Assert.Equal(0f, fresh[12 * W + 12]);
        // starting with "add" or "invert": from nothing selected
        Assert.Equal(W * H, Count(MagicWand.Select(Image, [WandStep.Inverted], Same)));
        Assert.Equal(200, Count(MagicWand.Select(Image, [Click(WandOp.Add, 42, 12)], Same)));
    }

    /// <summary>White on the left (x &lt; 20), one column 30 % black (x = 20, as anti-aliased text), black from x = 21 on.</summary>
    private static WandImage TextEdge(float mixed = 0.7f)
    {
        const int w = 40, h = 20;
        var rgb = new float[w * h * 3];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var v = x < 20 ? 1f : x == 20 ? mixed : 0f;
            var i = (y * w + x) * 3;
            (rgb[i], rgb[i + 1], rgb[i + 2]) = (v, v, v);
        }
        return new WandImage(rgb, w, h);
    }

    [Fact]
    public void Matte_GivesAntiAliasedPixels_TheirShareOfBackground()
    {
        var image = TextEdge();
        var selection = MagicWand.Select(image, [new WandStep(WandOp.New, 2, 2, T(30), true, 1)], Same);
        Assert.Equal(0f, selection[10 * 40 + 20]);                     // the mixed column is beyond the tolerance
        var matte = MagicWand.Matte(selection, image, T(30));
        float At(int x) => matte[10 * 40 + x];
        Assert.Equal(0.7f, At(20), 2);                                  // 70 % white: 70 % background (a 3 × 3 share gave 1/3)
        Assert.Equal(1f, At(19), 3);                                    // white next to the edge stays background
        Assert.Equal(0f, At(21), 3);                                    // black next to the edge stays subject
        Assert.Equal(1f, At(5));
        Assert.Equal(0f, At(30));
        Assert.Equal(0.7f, matte[0 * 40 + 20], 2);                      // also at the image border
    }

    [Fact]
    public void Matte_KeepsNoiseFaint_ButRealDetailsSubject()
    {
        // A single pixel the wand left out: slightly darker (noise) stays almost background, as the share of its neighbours;
        // black (a real detail) stays subject
        foreach (var (value, low, high) in new[] { (0.72f, 0.8f, 0.9f), (0f, 0f, 0.01f) })
        {
            var rgb = Scene();
            var i = (20 * W + 30) * 3;
            (rgb[i], rgb[i + 1], rgb[i + 2]) = (value, value, value);
            var image = new WandImage(rgb, W, H);
            var selection = MagicWand.Select(image, [new WandStep(WandOp.New, 2, 2, T(20), true, 1)], Same);
            Assert.Equal(0f, selection[20 * W + 30]);
            var matte = MagicWand.Matte(selection, image, T(20));
            Assert.InRange(matte[20 * W + 30], low, high);
            Assert.InRange(matte[20 * W + 31], 8f / 9 - 0.001f, 1f);    // its neighbours: background
        }
    }

    [Fact]
    public void Matte_RejectsAnotherSize_AndTakesTheLargestTolerance()
    {
        Assert.Throws<ArgumentException>(() => MagicWand.Matte(new float[3], Image, T(30)));
        Assert.Equal(WandTolerance.Default, MagicWand.Tolerance([]));
        Assert.Equal(WandTolerance.Default, MagicWand.Tolerance([WandStep.Inverted]));
        Assert.Equal(T(45), MagicWand.Tolerance([new(WandOp.New, 1, 1, T(20), true, 1), WandStep.Inverted, new(WandOp.Subtract, 1, 1, T(45), true, 1)]));
    }

    [Fact]
    public void Selector_GivesTheSameAsComputingFromScratch()
    {
        var selector = new WandSelector(Image, Same);
        List<WandStep> steps = [new(WandOp.New, 2, 2, T(20), true, 1)];
        AssertSame(steps);
        steps.Add(new(WandOp.Add, 12, 12, T(20), true, 1));
        AssertSame(steps);
        steps[^1] = steps[^1] with { Tolerance = T(40), Contiguous = false };   // the slider changes the last click
        AssertSame(steps);
        steps.Add(WandStep.Inverted);
        AssertSame(steps);
        foreach (var tolerance in (double[])[5, 100, 20])                    // the slider after inverting (No. 139)
        {
            steps[^2] = steps[^2] with { Tolerance = T(tolerance) };
            AssertSame(steps);
        }
        steps[0] = steps[0] with { Tolerance = T(90) };                      // another colour of the list
        AssertSame(steps);
        steps[0] = steps[0] with { Tolerance = T(20) };
        AssertSame(steps);
        steps.Add(WandStep.Inverted);
        AssertSame(steps);
        steps.Add(new(WandOp.Subtract, 2, 2, T(20), true, 1));
        AssertSame(steps);
        steps.RemoveRange(steps.Count - 2, 2);
        AssertSame(steps);
        steps.RemoveAt(steps.Count - 1);                                     // undo
        AssertSame(steps);
        steps.RemoveRange(1, steps.Count - 1);
        AssertSame(steps);
        Assert.Equal(new float[W * H], selector.Select([]));

        void AssertSame(List<WandStep> s) => Assert.Equal(MagicWand.Select(Image, s, Same), selector.Select(s));
    }

    [Fact]
    public void ColourList_AddedFirstThenTakenAway_EachWithItsOwnSettings()
    {
        var vm = new MainViewModel().Background;
        WandStep Click(WandOp op, int x) => new(op, x, 2, WandTolerance.Default, true, 1);
        string Order() => string.Join(" ", vm.WandRows.Select(r => (r.StartsGroup ? "|" : "") + r.Sign + (r.IsClick ? $"{r.Step.X:0}" : "")));

        vm.AddRow(Click(WandOp.New, 1));
        vm.AddRow(Click(WandOp.Subtract, 2));
        vm.AddRow(Click(WandOp.Add, 3));                                     // before what is taken away
        vm.AddRow(Click(WandOp.Subtract, 4));
        Assert.Equal("|+1 +3 |−2 −4", Order());
        Assert.Equal(vm.WandRows.Select(r => r.Step), vm.WandSteps);
        Assert.Equal(3, vm.WandRows.ToList().FindIndex(r => r.IsChosen));   // the newest click has the sliders

        // Another colour is chosen: the sliders show its values and change only it
        vm.WandColour = 12;
        vm.WandRows[1].ChooseCommand.Execute(null);
        Assert.Equal(30, vm.WandColour);
        (vm.WandColour, vm.WandLightness, vm.WandContiguous) = (44, 55, false);
        Assert.Equal(new WandStep(WandOp.Add, 3, 2, new(44, 55), false, 1), vm.WandSteps[1]);
        Assert.Equal([30, 44, 30, 12], vm.WandSteps.Select(s => s.Tolerance.Colour));

        // Inverting keeps the sliders at the chosen colour (No. 139); clicks after it change the inverted selection
        vm.InvertWandCommand.Execute(null);
        vm.WandColour = 20;
        Assert.Equal(20, vm.WandSteps[1].Tolerance.Colour);
        vm.AddRow(Click(WandOp.Add, 5));
        Assert.Equal("|+1 +3 |−2 −4 ⇄ |+5", Order());
        vm.UndoWandCommand.Execute(null);
        vm.InvertWandCommand.Execute(null);                                  // twice: not inverted
        Assert.Equal("|+1 +3 |−2 −4", Order());

        // "Last click" goes by time, not by place in the list
        vm.AddRow(Click(WandOp.Add, 6));
        Assert.Equal("|+1 +3 +6 |−2 −4", Order());
        vm.UndoWandCommand.Execute(null);
        Assert.Equal("|+1 +3 |−2 −4", Order());
        Assert.Equal(12, vm.WandColour);                                     // the newest one left is chosen

        vm.WandRows[0].DeleteCommand.Execute(null);
        vm.WandRows[0].DeleteCommand.Execute(null);
        Assert.Equal("|−2 −4", Order());
        vm.InvertWandCommand.Execute(null);
        vm.WandRows[0].DeleteCommand.Execute(null);
        vm.WandRows[0].DeleteCommand.Execute(null);
        Assert.Empty(vm.WandRows);                                           // "inverted" alone would select everything
        Assert.False(vm.HasWand);

        for (var i = 0; i < 25; i++) vm.AddRow(Click(i % 3 == 2 ? WandOp.Subtract : WandOp.Add, i));
        Assert.Equal(25, vm.WandRows.Count);
        Assert.Equal(2, vm.WandRows.Count(r => r.StartsGroup));
    }

    [Fact]
    public void TakenAway_StaysAway_WhenAnotherColourIsWidened()
    {
        // red square added, grey taken away; then the red one is widened until it accepts everything
        var steps = new[] { new WandStep(WandOp.New, 12, 12, T(20), false, 1), new WandStep(WandOp.Subtract, 2, 2, T(30), false, 1) };
        Assert.Equal(400, Count(MagicWand.Select(Image, steps, Same)));
        steps[0] = steps[0] with { Tolerance = new(100, 100) };
        Assert.Equal(400, Count(MagicWand.Select(Image, steps, Same)));
        var selector = new WandSelector(Image, Same);
        Assert.True(selector.IsSelected(steps, 12, 12));
        Assert.False(selector.IsSelected(steps, 2, 2));
        Assert.False(selector.IsSelected(steps, -5, 2));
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

    /// <summary>The selection of one click with its edge following the photo, as it is applied with a hard edge.</summary>
    private static float[] WandMatte(BackgroundMask mask, SourceRect region, double x, double y, double tolerance)
    {
        var image = new WandImage(mask.Guide, mask.Width, mask.Height);
        var selection = MagicWand.Select(image, [new WandStep(WandOp.New, x, y, T(tolerance), true, 1)], (px, py) => BackgroundRemover.ToWorkGrid(region, px, py));
        return MagicWand.Matte(selection, image, T(tolerance));
    }

    [Fact]
    public void WithoutModel_TheSelectionBecomesTransparent_TheRestStaysExactly()
    {
        using var img = Photo(300, 200);
        var region = new SourceRect(0, 0, 300, 200);
        var mask = BackgroundRemover.Plain(img, region);
        Assert.All(mask.Alpha, a => Assert.Equal(1f, a));
        var marked = BackgroundRemover.WithoutSelection(mask, WandMatte(mask, region, 5, 5, 20));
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
    public void Feather_FadesOverTheGivenWidth_HalfInsideHalfOutside()
    {
        var half = new float[W * H];                                   // the left half (x < 30) selected
        for (var y = 0; y < H; y++)
        for (var x = 0; x < 30; x++) half[y * W + x] = 1;
        var soft = MagicWand.Feather(half, W, H, 10);
        float At(int x, int y) => soft[y * W + x];

        // Triangle kernel with half width h = 5: at distance d inside the border 1 − (1 − d / h)² / 2
        Assert.Equal(1f, At(24, 20));                                  // 5.5 px inside: beyond the half width
        Assert.InRange(At(26, 20), 0.94f, 0.98f);                      // 3.5 px: 0.955
        Assert.Equal(1f, At(29, 20) + At(30, 20), 4);                  // symmetric around the border between 29 and 30
        Assert.InRange(At(29, 20), 0.57f, 0.63f);                      // 0.5 px: 0.595
        Assert.InRange(At(33, 20), 0.02f, 0.06f);
        Assert.Equal(0f, At(35, 20));
        for (var x = 26; x < 33; x++) Assert.True(At(x, 20) > At(x + 1, 20));   // falling steadily
        for (var y = 0; y < H; y++) Assert.Equal(At(27, 20), At(27, y));       // the image border is no edge
    }

    [Fact]
    public void Feather_LetsSinglePixelsFade_InsteadOfGrowingAnEdgeAroundThem()
    {
        // Noise leaves single pixels out of a selected background: they must not turn into half-transparent spots
        var full = Enumerable.Repeat(1f, W * H).ToArray();
        full[20 * W + 30] = 0;
        var soft = MagicWand.Feather(full, W, H, 20);
        Assert.InRange(soft[20 * W + 30], 0.98f, 1f);                  // a dent of (2 / 20)² = 1 %
        Assert.InRange(soft[20 * W + 36], 0.995f, 1f);
        Assert.Equal(1f, soft[20 * W + 45]);
        var dot = new float[W * H];
        dot[20 * W + 30] = 1;
        Assert.InRange(MagicWand.Feather(dot, W, H, 20).Max(), 0, 0.02f);
    }

    [Fact]
    public void Feather_LeavesNarrowEdgesAndUniformSelectionsAlone()
    {
        var some = new float[] { 0, 0.4f, 0.6f, 1 };
        Assert.Same(some, MagicWand.Feather(some, 2, 2, 0.5));          // under one pixel: unchanged
        Assert.Same(some, MagicWand.Feather(some, 2, 2, double.NaN));
        Assert.All(MagicWand.Feather(Enumerable.Repeat(1f, 12).ToArray(), 4, 3, 20), v => Assert.Equal(1f, v, 5));   // the border is no edge
        Assert.All(MagicWand.Feather(new float[12], 4, 3, 20), v => Assert.Equal(0f, v));
    }

    [Fact]
    public void SoftEdge_IsTakenAsSet_InsteadOfSnappingToTheColourEdge()
    {
        using var img = Photo(300, 200);                               // the red square spans x 100 … 199, y 66 … 132
        var region = new SourceRect(0, 0, 300, 200);
        var mask = BackgroundRemover.Plain(img, region);
        var soft = MagicWand.Feather(WandMatte(mask, region, 5, 5, 20), mask.Width, mask.Height, 20);
        var marked = BackgroundRemover.WithoutSelection(mask, soft);
        var alpha = BackgroundRemover.Edit(marked, [], null);

        int[] Row(float[]? edge)
        {
            using var result = BackgroundRemover.Compose(img, marked, alpha, BackgroundMode.Transparent, 0, CancellationToken.None, soft: edge);
            using var pixels = result.GetPixelsUnsafe();
            var rgba = pixels.ToShortArray(0, 100, 300, 1, "RGBA")!;
            return rgba.Select(v => (int)v).ToArray();
        }
        var set = Row(soft);
        int Alpha(int x) => set[x * 4 + 3];
        // Half width 10: 4.5 px outside the square (1 − 0.55)² / 2 = 0.151 visible; 4.5 px inside 0.849
        Assert.InRange(Alpha(95), 0.135 * 65535, 0.17 * 65535);
        Assert.InRange(Alpha(104), 0.83 * 65535, 0.865 * 65535);
        Assert.InRange(Alpha(99) + Alpha(100), 65535 - 64, 65535 + 64);
        Assert.Equal(0, Alpha(85));
        Assert.InRange(Alpha(115), 65535 - 64, 65535);               // beyond the soft edge: refined as usual
        Assert.InRange(set[95 * 4], 52428 - 64, 52428 + 64);           // the photo fades out: grey stays grey
        Assert.InRange(set[104 * 4 + 1], 6553 - 64, 6553 + 64);         // and red stays red

        var refined = Row(null);                                        // the refinement snaps the edge back towards a step
        int Step(int[] row, int x) => row[(x + 1) * 4 + 3] - row[x * 4 + 3];
        Assert.InRange(Step(set, 99) - Step(set, 98), -0.02 * 65535, 0.02 * 65535);   // across the colour edge the ramp goes on evenly
        Assert.True(Step(refined, 99) - Step(refined, 98) > 0.1 * 65535);             // refined: a jump there
    }

    [Fact]
    public void HardEdge_FollowsThePhoto_WithoutAVeilAroundDarkText()
    {
        // White with a black bar (x 1000.3 … 1006.8) and a thin line (x 1100.4 … 1101.9), anti-aliased, rows 4 … 59, on an
        // image twice as wide as the working grid – as text on a large photo. The selection with a 3 × 3 share at its edge
        // left the white beside the bar up to a fifth opaque, about 18 pixels wide (No. 137).
        const int w = 4096, h = 64;
        static double Cover(int x, double from, double to) => Math.Clamp(Math.Min(x + 1, to) - Math.Max(x, from), 0, 1);
        using var img = new MagickImage(MagickColors.White, w, h) { Depth = 16 };
        var data = new ushort[w * h * 3];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var ink = y is >= 4 and < 60 ? Cover(x, 1000.3, 1006.8) + Cover(x, 1100.4, 1101.9) : 0;
            data[(y * w + x) * 3] = data[(y * w + x) * 3 + 1] = data[(y * w + x) * 3 + 2] = (ushort)Math.Round((1 - ink) * 65535);
        }
        using (var pixels = img.GetPixelsUnsafe()) pixels.SetArea(0, 0, w, h, data);
        var region = new SourceRect(0, 0, w, h);
        var mask = BackgroundRemover.Plain(img, region);
        Assert.Equal(2048, mask.Width);
        var marked = BackgroundRemover.WithoutSelection(mask, WandMatte(mask, region, 5, 5, 30));
        using var result = BackgroundRemover.Compose(img, marked, BackgroundRemover.Edit(marked, [], null), BackgroundMode.Transparent, 0, CancellationToken.None);
        using var res = result.GetPixelsUnsafe();
        var rgba = res.ToShortArray(0, h / 2, w, 1, "RGBA")!;
        double Alpha(int x) => rgba[x * 4 + 3] / 65535.0;

        for (var d = 2; d <= 20; d++)
        {
            Assert.InRange(Alpha(1006 + d), 0, 0.01);                   // no veil right of the bar …
            Assert.InRange(Alpha(1000 - d), 0, 0.01);                   // … nor left of it
            Assert.InRange(Alpha(1101 + d), 0, 0.01);                   // nor around the thin line
        }
        Assert.InRange(Alpha(1000), 0.62, 0.78);                        // the anti-aliased pixels keep their share (0.7, 0.8)
        Assert.InRange(Alpha(1006), 0.72, 0.88);
        Assert.InRange(Alpha(1003), 0.99, 1);
        Assert.InRange(rgba[1003 * 4], 0, 300);                         // and black stays black
        // The thin line is narrower than a pixel of the grid: its darkest pixels there count as the subject colour, so it
        // comes out a little stronger (0.6 and 0.9 become about 0.9 and 1), but as sharp
        Assert.InRange(Alpha(1100), 0.5, 0.95);
        Assert.InRange(Alpha(1101), 0.85, 1);
    }

    [Fact]
    public void HardEdge_BetweenTwoColours_HasNoVeil_TheGuideNoForeignColours()
    {
        // Green with a red block from x = 900 on, 3000 px wide (grid 2048): reduced with Lanczos, the guide overshot beside
        // the edge into colours beyond green and red, and 2 to 4 % of the green stayed beside the block (No. 137)
        const int w = 3000, h = 60;
        using var img = new MagickImage(MagickColors.White, w, h) { Depth = 16 };
        var data = new ushort[w * h * 3];
        ushort[] green = [11308, 35466, 14906], red = [53456, 8224, 8224];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            for (var c = 0; c < 3; c++) data[(y * w + x) * 3 + c] = x >= 900 && y is >= 10 and < 50 ? red[c] : green[c];
        using (var pixels = img.GetPixelsUnsafe()) pixels.SetArea(0, 0, w, h, data);
        var region = new SourceRect(0, 0, w, h);
        var mask = BackgroundRemover.Plain(img, region);
        for (var i = 0; i < mask.Guide.Length; i++)
        {
            var c = i % 3;
            Assert.InRange(mask.Guide[i] * 65535, Math.Min(green[c], red[c]) - 2, Math.Max(green[c], red[c]) + 2);
        }

        var marked = BackgroundRemover.WithoutSelection(mask, WandMatte(mask, region, 5, 5, 30));
        using var result = BackgroundRemover.Compose(img, marked, BackgroundRemover.Edit(marked, [], null), BackgroundMode.Transparent, 0, CancellationToken.None);
        using var res = result.GetPixelsUnsafe();
        var rgba = res.ToShortArray(0, h / 2, w, 1, "RGBA")!;
        double Alpha(int x) => rgba[x * 4 + 3] / 65535.0;
        for (var x = 870; x < 899; x++) Assert.InRange(Alpha(x), 0, 0.015);
        for (var x = 901; x < 930; x++) Assert.InRange(Alpha(x), 0.985, 1);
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

    /// <summary>A grey image of 40 rows whose colour only depends on the column.</summary>
    private static WandImage Columns(params float[] greys) =>
        new(Enumerable.Range(0, greys.Length * 40).SelectMany(i => Enumerable.Repeat(greys[i % greys.Length], 3)).ToArray(), greys.Length, 40);

    [Fact]
    public void CloseSeams_FillsMixedPixelsBetweenTwoBackgrounds_NotStrokes()
    {
        const float white = 0.95f, shadow = 0.65f;
        // white | two mixed pixels | shadow | a dark stroke | shadow | a stroke | white
        var image = Columns(white, white, white, 0.87f, 0.74f, shadow, shadow, 0.1f, shadow, shadow, 0.4f, white, white, white);
        float[] picked = [1, 1, 1, 0, 0, 1, 1, 0, 1, 1, 0, 1, 1, 1];
        var selection = Enumerable.Range(0, picked.Length * 40).Select(i => picked[i % picked.Length]).ToArray();
        var before = (float[])selection.Clone();
        var closed = MagicWand.CloseSeams(selection, image);
        for (var y = 0; y < 40; y++)
            Assert.Equal([1f, 1, 1, 1, 1, 1, 1, 0, 1, 1, 0, 1, 1, 1], closed[(y * picked.Length)..((y + 1) * picked.Length)]);
        Assert.Equal(before, selection);                               // the input stays
        Assert.Throws<ArgumentException>(() => MagicWand.CloseSeams([1f], image));
    }

    [Fact]
    public void Merge_KeepsEachSoftEdgeWhereTheSubjectIs_AndLeavesNoStripBetweenTheAreas()
    {
        // x 0 … 19 white, removed with a hard edge; 20 … 39 shadow, removed with a soft edge of 10 px; 40 … 59 dark, stays
        const int w = 60, h = 40;
        var image = Columns(Enumerable.Range(0, w).Select(x => x < 20 ? 0.95f : x < 40 ? 0.65f : 0.1f).ToArray());
        float[] Area(int from, int to) => Enumerable.Range(0, w * h).Select(i => i % w >= from && i % w <= to ? 1f : 0).ToArray();
        float At(int x, float[] a) => a[20 * w + x];
        var (white, shadow) = (Area(0, 19), Area(20, 39));
        var (edge, soft) = MagicWand.Merge([(white, 0), (shadow, 10)], image, T(20));

        for (var x = 0; x < 34; x++) Assert.Equal(1f, At(x, edge), 5);   // also at the former border, 19 | 20
        var alone = MagicWand.Feather(shadow, w, h, 10);
        for (var x = 34; x < w; x++) Assert.Equal(At(x, alone), At(x, edge), 5);   // towards the subject: its own soft edge
        Assert.InRange(At(39, soft!), 0.04f, 0.05f);                   // taken as set there
        Assert.Equal(0f, At(10, soft!));

        Assert.Null(MagicWand.Merge([(white, 0), (shadow, 0)], image, T(20)).Soft);   // only hard edges: refined at the photo
        Assert.Throws<ArgumentException>(() => MagicWand.Merge([], image, T(20)));
        Assert.Throws<ArgumentException>(() => MagicWand.Merge([(white, 0), ([1f], 0)], image, T(20)));
    }

    [Fact]
    public void Merge_StrayLineOfASoftSelection_DoesNotSoftenAnotherEdge()
    {
        // The white (0 … 19) removed with a hard edge; the soft selection lies at the far right and has caught the mixed column 20
        const int w = 80, h = 40;
        var image = Columns(Enumerable.Range(0, w).Select(x => x < 20 ? 0.95f : x == 20 ? 0.6f : x < 60 ? 0.25f : 0.6f).ToArray());
        float[] Picked(Func<int, bool> pick) => Enumerable.Range(0, w * h).Select(i => pick(i % w) ? 1f : 0).ToArray();
        var (edge, _) = MagicWand.Merge([(Picked(x => x < 20), 0), (Picked(x => x is 20 or >= 60), 16)], image, T(20));
        float At(int x) => edge[20 * w + x];
        Assert.InRange(At(20), 0.4f, 0.6f);                            // half white, half subject – not cut away
        Assert.InRange(At(23), 0f, 0.02f);                             // and no soft edge into the subject
        Assert.InRange(At(16), 0.98f, 1f);
        Assert.InRange(At(59), 0.35f, 0.5f);                           // at the soft selection itself there is one
    }

    /// <summary>
    /// White on the left (x &lt; 100), a grey shadow on the right with one mixed column between (x 100), a dark square in the
    /// shadow (x 200 … 249) and one in the white (x 30 … 69) whose left column is 60 % white; rows 60 … 139.
    /// </summary>
    private static MagickImage WhiteAndShadow()
    {
        const int w = 300, h = 200;
        var img = new MagickImage(MagickColors.Black, w, h) { Depth = 16 };
        var data = new ushort[w * h * 3];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var square = y is >= 60 and < 140;
            ushort v = x < 100 ? (ushort)60000 : x == 100 ? (ushort)45000 : (ushort)30000;
            if (square && x is >= 200 and < 250 or >= 31 and < 70) v = 5000;
            if (square && x == 30) v = 38000;                          // 0.6 × 60000 + 0.4 × 5000
            var i = (y * w + x) * 3;
            data[i] = data[i + 1] = data[i + 2] = v;
        }
        using (var pixels = img.GetPixelsUnsafe()) pixels.SetArea(0, 0, w, h, data);
        return img;
    }

    /// <summary>Alpha of one row after removing the selections one after the other in one background step.</summary>
    private static int[] RemovedRow(MagickImage img, IReadOnlyList<WandPass> passes, int row)
    {
        var region = new SourceRect(0, 0, 300, 200);
        var (marked, soft) = BackgroundViewModel.WithWand(BackgroundRemover.Plain(img, region), passes, null);
        using var result = BackgroundRemover.Compose(img, marked, BackgroundRemover.Edit(marked, [], null), BackgroundMode.Transparent, 0,
            CancellationToken.None, soft: soft);
        using var pixels = result.GetPixelsUnsafe();
        var rgba = pixels.ToShortArray(0, row, 300, 1, "RGBA")!;
        return Enumerable.Range(0, 300).Select(x => (int)rgba[x * 4 + 3]).ToArray();
    }

    private static WandPass Click(double x, double y, double tolerance, double feather = 0) =>
        new([new WandStep(WandOp.New, x, y, T(tolerance), true, 1)], feather);

    [Fact]
    public void NewSelection_KeepsWhatWasRemovedBefore_ChangingTheLastOneReplacesIt()
    {
        var (a, b) = (Click(5, 5, 20), Click(150, 10, 30, 12));
        BackgroundStepSpec Step(WandPass? last, params WandPass[] before) => new(BackgroundViewModel.WandOnlyId, new SourceRect(0, 0, 300, 200), [],
            BackgroundMode.Transparent, 0, last?.Steps, last?.Feather ?? 0, before.Length > 0 ? before : null);
        void Kept(IReadOnlyList<WandPass> expected, bool adds, BackgroundStepSpec? last, BackgroundStepSpec? appliedIn, int clicks)
        {
            var (before, isNew) = BackgroundViewModel.KeptSelections(last, appliedIn, clicks);
            Assert.Equal(expected, before);
            Assert.Equal(adds, isNew);
        }

        var first = Step(a);
        var second = Step(b, a);
        Assert.Equal([a, b], second.WandPasses);
        Kept([], true, null, null, 1);                                 // nothing removed yet
        Kept([a], true, first, null, 1);                               // a new click: the first selection stays removed (No. 138)
        Kept([a, b], true, second, null, 1);
        Kept([], false, first, first, 1);                              // the slider moved after removing: takes its place
        Kept([a], false, second, second, 2);
        Kept([a], true, first, second, 1);                             // the second removal was undone: it counts as new again
        Kept([a, b], false, second, null, 0);                          // no clicks (selection cleared): everything stays removed
        Kept([a], false, Step(null, a), null, 0);
    }

    [Fact]
    public void RemovedOneAfterTheOther_EverythingStaysRemoved_TheBorderBetweenLeavesNoLine()
    {
        using var img = WhiteAndShadow();
        var alpha = RemovedRow(img, [Click(5, 5, 20), Click(150, 10, 20)], 100);
        Assert.InRange(alpha[10], 0, 64);                              // the white of the first selection stays removed
        Assert.InRange(alpha[150], 0, 64);                             // the shadow of the second
        Assert.InRange(alpha[100], 0, (int)(0.02 * 65535));            // the mixed column between them: no line (the larger share alone left 50 %)
        Assert.InRange(alpha[50], 65535 - 64, 65535);                  // the squares stay
        Assert.InRange(alpha[225], 65535 - 64, 65535);
        var above = RemovedRow(img, [Click(5, 5, 20), Click(150, 10, 20)], 20);
        Assert.All(above, a => Assert.InRange(a, 0, (int)(0.02 * 65535)));   // above the squares: everything gone
    }

    [Fact]
    public void RemovedOneAfterTheOther_IsTheSameAsSelectedAtOnce()
    {
        using var img = WhiteAndShadow();
        WandPass Both(double feather) => new([Click(5, 5, 20).Steps[0], Click(150, 10, 20).Steps[0] with { Op = WandOp.Add }], feather);
        foreach (var feather in new[] { 0.0, 20 })
            foreach (var row in new[] { 20, 60, 100, 139 })
                Assert.Equal(RemovedRow(img, [Both(feather)], row), RemovedRow(img, [Click(5, 5, 20, feather), Click(150, 10, 20, feather)], row));
    }

    [Fact]
    public void SameAreaRemovedAgain_DoesNotEatIntoTheSubject()
    {
        using var img = WhiteAndShadow();
        var once = RemovedRow(img, [Click(5, 5, 20)], 100);
        var twice = RemovedRow(img, [Click(5, 5, 20), Click(80, 150, 25)], 100);
        Assert.InRange(once[30], 0.3 * 65535, 0.5 * 65535);            // the column that is 60 % white: 40 % visible
        Assert.InRange(twice[30], once[30] - 0.01 * 65535, once[30] + 0.01 * 65535);   // adding both shares would remove it
        Assert.Equal(once[..100], twice[..100]);
    }

    [Fact]
    public void EachSelection_KeepsItsOwnSoftEdge()
    {
        using var img = WhiteAndShadow();
        // The white with a hard edge, the shadow with 20 px: the square in the white keeps its sharp edge
        var hard = RemovedRow(img, [Click(5, 5, 20)], 100);
        var mixed = RemovedRow(img, [Click(5, 5, 20), Click(150, 10, 20, 20)], 100);
        Assert.InRange(mixed[29], 0, 64);
        Assert.InRange(mixed[30], hard[30] - 0.01 * 65535, hard[30] + 0.01 * 65535);
        Assert.InRange(mixed[195], 0.12 * 65535, 0.2 * 65535);         // the square in the shadow fades out: 4.5 px before it 15 %
        Assert.InRange(mixed[204], 0.8 * 65535, 0.88 * 65535);
    }

    [Fact]
    public void WithoutSelection_RejectsAnotherSize()
    {
        var mask = new BackgroundMask(new SourceRect(0, 0, 2, 2), 2, 2, [1, 1, 1, 1], new float[12]);
        Assert.Throws<ArgumentException>(() => BackgroundRemover.WithoutSelection(mask, [1]));
        Assert.Equal([0f, 1, 0.5f, 1], BackgroundRemover.WithoutSelection(mask, [1, 0, 0.5f, -3]).Alpha);
    }
}
