using ImageConverter.Core.Imaging;
using ImageConverter.Core.Printing;
using ImageConverter.ViewModels;
using ImageMagick;

namespace ImageConverter.Tests;

/// <summary>Canvas: size from a ratio, anchor and shift, the pixels of the result, print and settings.</summary>
public class CanvasTests
{
    private static CanvasSettings Free(int w, int h, CanvasAnchor anchor = CanvasAnchor.Center, int dx = 0, int dy = 0, CanvasFill? fill = null) =>
        new(0, w, h, anchor, dx, dy, fill ?? CanvasFill.White);

    private static CanvasSettings Ratio(double r, CanvasAnchor anchor = CanvasAnchor.Center, CanvasFill? fill = null) =>
        new(r, 0, 0, anchor, 0, 0, fill ?? CanvasFill.White);

    [Theory]
    [InlineData(3000, 2000, 1.0, 3000, 3000)]
    [InlineData(3000, 2000, 0.8, 3000, 3750)]       // 4:5 portrait from landscape: the height grows
    [InlineData(2000, 3000, 16 / 9.0, 5333, 3000)]  // 16:9 from portrait: the width grows
    [InlineData(3000, 2000, 1.5, 3000, 2000)]       // the image has the ratio already
    [InlineData(4000, 1000, 1.0, 4000, 4000)]
    public void Ratio_GivesTheSmallestCanvasThatHoldsTheImage(int w, int h, double ratio, int cw, int ch)
    {
        Assert.Equal((cw, ch), Canvas.SmallestWithRatio(w, h, ratio));
    }

    [Theory]
    [InlineData(CanvasAnchor.TopLeft, 0, 0)]
    [InlineData(CanvasAnchor.Center, 500, 750)]
    [InlineData(CanvasAnchor.BottomRight, 1000, 1500)]
    [InlineData(CanvasAnchor.Right, 1000, 750)]
    [InlineData(CanvasAnchor.Bottom, 500, 1500)]
    public void Anchor_PlacesTheImage(CanvasAnchor anchor, int x, int y)
    {
        Assert.Equal((x, y), Canvas.ImagePosition(4000, 3500, 3000, 2000, anchor));
    }

    [Fact]
    public void Centre_RoundsDown_AndASmallerCanvasGivesNegativePositions()
    {
        Assert.Equal((500, 0), Canvas.ImagePosition(4001, 2000, 3000, 2000, CanvasAnchor.Center));
        Assert.Equal((-500, -250), Canvas.ImagePosition(2000, 1500, 3000, 2000, CanvasAnchor.Center));
    }

    [Fact]
    public void Placement_GivesExactlyTheEnteredPixels_AndScalesWithTheImage()
    {
        var p = Free(4000, 2500, CanvasAnchor.BottomRight, -100, -50).PlaceFor(3000, 2000);

        Assert.Equal((4000, 2500, 900, 450), p.PixelsFor(3000, 2000));
        Assert.Equal((2000, 1250, 450, 225), p.PixelsFor(1500, 1000));   // estimate sample, print: the same picture smaller
        Assert.True(Free(3000, 2000).PlaceFor(3000, 2000).IsIdentity);
    }

    [Fact]
    public void Fill_ReadsAndWritesItsText()
    {
        Assert.True(CanvasFill.TryParse("#F4EFE6", out var c));
        Assert.Equal(new CanvasFill(0xF4, 0xEF, 0xE6), c);
        Assert.Equal("#F4EFE6", c.ToString());
        Assert.True(CanvasFill.TryParse("transparent", out var t));
        Assert.True(t.IsTransparent);
        Assert.Equal("transparent", t.ToString());
        Assert.False(CanvasFill.TryParse("#12345", out _));
        Assert.False(CanvasFill.TryParse("rot", out _));
    }

    private static MagickImage Red16(int w = 300, int h = 200)
    {
        var img = new MagickImage(new MagickColor("#C81E1E"), (uint)w, (uint)h) { Depth = 16 };
        img.SetProfile(ColorProfiles.SRGB);
        img.SetAttribute("comment", "bleibt");
        return img;
    }

    private static IPixel<ushort> At(MagickImage img, int x, int y) => img.GetPixels().GetPixel(x, y);

    [Fact]
    public void Apply_White_KeepsTheImageAndItsDepthProfileAndMetadata()
    {
        using var img = Red16();
        Canvas.Apply(img, Ratio(1).PlaceFor(300, 200));

        Assert.Equal((300u, 300u), (img.Width, img.Height));
        Assert.Equal(65535, At(img, 150, 10)[1]);       // border: white
        Assert.Equal(65535, At(img, 150, 290)[2]);
        Assert.True(At(img, 150, 150)[0] > 50000 && At(img, 150, 150)[1] < 10000);   // image: red
        Assert.Equal(16u, img.Depth);
        Assert.NotNull(img.GetColorProfile());
        Assert.Equal("bleibt", img.GetAttribute("comment"));
        Assert.False(img.HasAlpha);
    }

    [Fact]
    public void Apply_Transparent_LeavesTheBorderSeeThrough()
    {
        using var img = Red16();
        Canvas.Apply(img, Free(400, 200, CanvasAnchor.Left, fill: CanvasFill.Transparent).PlaceFor(300, 200));

        Assert.True(img.HasAlpha);
        Assert.Equal((400u, 200u), (img.Width, img.Height));
        Assert.Equal(0, At(img, 350, 100)[3]);
        Assert.Equal(65535, At(img, 100, 100)[3]);
    }

    [Fact]
    public void Apply_KeepsTheImagesOwnTransparency_OnAColouredCanvas()
    {
        using var img = Red16();
        img.Alpha(AlphaOption.Opaque);
        img.GetPixels().SetPixel(0, 0, [65535, 0, 0, 0]);   // a transparent corner (rounded frame, removed background)

        Canvas.Apply(img, Free(320, 220, CanvasAnchor.BottomRight).PlaceFor(300, 200));

        Assert.Equal(0, At(img, 20, 20)[3]);          // the corner stays transparent, it is not filled white
        Assert.Equal(65535, At(img, 5, 5)[3]);        // the new border is white and opaque
        Assert.Equal(65535, At(img, 5, 5)[1]);
    }

    [Fact]
    public void Apply_SmallerCanvas_Crops()
    {
        using var img = new MagickImage(new MagickColor("#FFFFFF"), 300, 200);
        new ImageMagick.Drawing.Drawables().FillColor(new MagickColor("#0000FF")).Rectangle(100, 50, 199, 149).Draw(img);

        Canvas.Apply(img, Free(100, 100).PlaceFor(300, 200));

        Assert.Equal((100u, 100u), (img.Width, img.Height));
        Assert.True(At(img, 2, 2)[2] > 60000 && At(img, 2, 2)[0] < 5000, "the middle of the image (blue) is left");
        Assert.Equal(0, img.Page.X);
    }

    [Fact]
    public void ApplyBgra_PlacesTheThumbnail_WithThePremultipliedFill()
    {
        byte[] two = [1, 2, 3, 255, 4, 5, 6, 255];   // 2 × 1
        var (px, w, h) = Canvas.ApplyBgra(two, 2, 1, Free(4, 3, fill: new CanvasFill(10, 20, 30)).PlaceFor(2, 1));

        Assert.Equal((4, 3), (w, h));
        Assert.Equal([30, 20, 10, 255], px[..4]);                     // fill (BGRA)
        Assert.Equal(two, px[((1 * 4 + 1) * 4)..((1 * 4 + 3) * 4)]);  // row 1, columns 1–2
        var (clear, _, _) = Canvas.ApplyBgra(two, 2, 1, Free(4, 1, fill: CanvasFill.Transparent).PlaceFor(2, 1));
        Assert.Equal([0, 0, 0, 0], clear[..4]);
    }

    private static ExportOptions Options(int w, int h, CanvasPlacement? canvas, GrainSettings? grain = null) =>
        new(OutputFormat.Png, 90, false, w, h, ResampleFilter.Lanczos3, false, 0, 0, 1, 300, MetadataMode.KeepAll,
            ColorMode.ConvertToSrgb, Grain: grain, Canvas: canvas);

    [Fact]
    public void Export_CanvasComesLast_GrainDoesNotReachTheBorder()
    {
        using var img = Red16(600, 400);
        var o = Options(300, 200, Ratio(1).PlaceFor(300, 200), new GrainSettings(80, 40, 30, 0, 0));

        using var result = ImageExporter.Render(img, o);

        Assert.Equal((300, 300), o.FinalSize);
        Assert.Equal((300u, 300u), (result.Width, result.Height));
        var border = At(result, 150, 20);
        Assert.Equal([65535, 65535, 65535], new[] { (int)border[0], border[1], border[2] });
    }

    [Fact]
    public void Print_ItemHasTheCanvasSize_AndTheRenderedImageFillsIt()
    {
        using var img = Red16(600, 400);
        var o = Options(600, 400, Ratio(1).PlaceFor(600, 400));
        var item = PrintDocument.ToItem(1, o);
        Assert.Equal(600 / 300.0 * 25.4, item.WidthMm, 6);
        Assert.Equal(item.WidthMm, item.HeightMm, 6);

        var p = new Placement(1, 0, 0, 80, 80, false, 1);
        using var printed = new MagickImage(PrintDocument.RenderForPrint(img, o, p, false, 300));
        var (w, h) = PrintDocument.PixelSize(p, 300);
        Assert.InRange((int)printed.Width, w - 1, w + 1);
        Assert.InRange((int)printed.Height, h - 1, h + 1);
        Assert.True(At(printed, (int)printed.Width / 2, 3)[0] > 250 && At(printed, (int)printed.Width / 2, 3)[1] > 250, "white border above");
    }

    [Fact]
    public void Settings_OptionsCarryTheCanvas_AndTheProjectFileKeepsIt()
    {
        var vm = new MainViewModel { DeferHistoryTurns = false };
        var s = vm.SettingsFor("—", 3000, 2000, 72) with
        {
            SourceWidth = 3000, SourceHeight = 2000, TargetWidth = 1500, TargetHeight = 1000,
            CanvasRatio = "4:5", CanvasAnchor = CanvasAnchor.Top, CanvasOffsetY = 20, CanvasColor = "#102030",
        };

        var o = MainViewModel.OptionsFor(s);
        Assert.Equal((1500, 1875), o.FinalSize);
        Assert.Equal((1500, 1875, 0, 20), o.Canvas!.PixelsFor(1500, 1000));
        Assert.Equal(new CanvasFill(0x10, 0x20, 0x30), o.Canvas.Fill);

        var back = vm.FromProject(MainViewModel.ToProject(s));
        Assert.Equal(("4:5", CanvasAnchor.Top, 20, "#102030"), (back.CanvasRatio, back.CanvasAnchor, back.CanvasOffsetY, back.CanvasColor));
        Assert.Null(MainViewModel.OptionsFor(s with { CanvasRatio = MainViewModel.CanvasOff }).Canvas);
        Assert.Null(MainViewModel.ToProject(s with { CanvasRatio = MainViewModel.CanvasOff }).Canvas);
    }

    [Fact]
    public void AnchorButtons_PointAwayFromTheAnchor()
    {
        Assert.Equal("●", MainViewModel.AnchorGlyph(CanvasAnchor.Center, CanvasAnchor.Center));
        Assert.Equal("↖", MainViewModel.AnchorGlyph(CanvasAnchor.TopLeft, CanvasAnchor.Center));
        Assert.Equal("→", MainViewModel.AnchorGlyph(CanvasAnchor.Right, CanvasAnchor.Left));
        Assert.Equal("↘", MainViewModel.AnchorGlyph(CanvasAnchor.BottomRight, CanvasAnchor.TopLeft));
    }
}
