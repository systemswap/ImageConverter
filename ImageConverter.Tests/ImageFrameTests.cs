using System.Reflection;
using Avalonia;
using ImageConverter.Core.Ai.Upscale;
using ImageConverter.Core.Imaging;
using ImageConverter.Models;
using ImageConverter.ViewModels;
using ImageMagick;

namespace ImageConverter.Tests;

/// <summary>The frame of an image: stored relative to the finished image, turned with it, and cut out for export.</summary>
public class ImageFrameTests
{
    [Fact]
    public void Pixels_RoundTrip_IsExact()
    {
        var r = new Rect(600, 400, 1200, 800);
        var f = ImageFrame.FromPixels(r, 3000, 2000, 0);
        Assert.Equal(r, f.ToRect(3000, 2000));
        Assert.Equal((300, 200, 600, 400), f.Pixels(1500, 1000));   // the same place on the image at half the size
    }

    [Fact]
    public void FromPixels_ClampsToTheImage()
    {
        var f = ImageFrame.FromPixels(new Rect(-50, 1900, 400, 500), 3000, 2000, 0);
        Assert.Equal(new Rect(0, 1900, 350, 100), f.ToRect(3000, 2000));
    }

    [Fact]
    public void RotatedRight_FollowsTheImageContent()
    {
        // 3000 × 2000, frame at 600,400 1200 × 800 → after rotating clockwise the image is 2000 × 3000:
        // the left edge (x = 600) becomes the top edge, the top edge (y = 400) moves to the right side
        var f = ImageFrame.FromPixels(new Rect(600, 400, 1200, 800), 3000, 2000, 0).RotatedRight();
        Assert.Equal(new Rect(800, 600, 800, 1200), f.ToRect(2000, 3000));
    }

    [Fact]
    public void Turns_AndMirroring_CancelOut()
    {
        var f = ImageFrame.FromPixels(new Rect(123, 45, 678, 910), 3000, 2000, 30);
        Assert.Equal(f.ToRect(3000, 2000), f.RotatedRight().RotatedLeft().ToRect(3000, 2000));
        Assert.Equal(f.ToRect(3000, 2000), f.RotatedRight().RotatedRight().RotatedRight().RotatedRight().ToRect(3000, 2000));
        Assert.Equal(f.ToRect(3000, 2000), f.Flipped().Flipped().ToRect(3000, 2000));
        Assert.Equal(f.Radius, f.RotatedRight().Radius, 12);
    }

    [Fact]
    public void Radius_ScalesWithTheFrame()
    {
        var f = ImageFrame.FromPixels(new Rect(0, 0, 400, 200), 1000, 1000, 50);   // 50 px on a shorter side of 200
        Assert.Equal(0.25, f.Radius, 12);
        Assert.Equal(25, f.RadiusPixels(500, 500), 6);                           // half the image size, half the radius
    }

    [Fact]
    public void CropOf_TakesOnlyTheFrame_WithRoundedCorners()
    {
        using var image = new MagickImage(MagickColors.Green, 300, 200);
        new ImageMagick.Drawing.Drawables().FillColor(MagickColors.Red).Rectangle(150, 0, 299, 199).Draw(image);
        var f = ImageFrame.FromPixels(new Rect(100, 50, 100, 100), 300, 200, 20);

        using var cut = f.CropOf(image);
        Assert.Equal(100u, cut.Width);
        Assert.Equal(100u, cut.Height);
        var px = cut.GetPixels();
        Assert.True(px.GetPixel(20, 50).ToColor()!.G > 30000);             // left half green
        Assert.True(px.GetPixel(80, 50).ToColor()!.R > 30000);             // right half red
        Assert.True(cut.HasAlpha);
        Assert.True(px.GetPixel(0, 0).ToColor()!.A < 1000);                // outside the rounded corner: transparent
    }

    [Fact]
    public void RoundedCopy_KeepsTheContent_AndRoundsItsCorners()
    {
        using var content = new MagickImage(MagickColors.Red, 400, 200);   // the content of a frame at four times the size
        using var rounded = new ImageFrame(0.1, 0.1, 0.2, 0.1, 0.25).RoundedCopy(content);
        Assert.Equal((400u, 200u), (rounded.Width, rounded.Height));
        var px = rounded.GetPixels();
        Assert.True(px.GetPixel(200, 100).ToColor()!.R > 60000);
        Assert.True(px.GetPixel(0, 0).ToColor()!.A < 1000);

        using var square = new ImageFrame(0.1, 0.1, 0.2, 0.1, 0).RoundedCopy(content);
        Assert.False(square.HasAlpha);
    }

    /// <summary>A view model with an image of the given size open, without loading one (that needs a window).</summary>
    private static MainViewModel WithImage(int width, int height)
    {
        var vm = new MainViewModel { DeferHistoryTurns = false };
        const BindingFlags inner = BindingFlags.NonPublic | BindingFlags.Instance;
        ((List<string>)typeof(MainViewModel).GetField("_files", inner)!.GetValue(vm)!).Add("image.png");
        typeof(MainViewModel).GetField("_fileIndex", inner)!.SetValue(vm, 0);
        typeof(MainViewModel).GetMethod("ApplySourceSize", inner)!.Invoke(vm, [width, height]);
        vm.DocumentSize = new PixelSize(width, height);
        return vm;
    }

    /// <summary>
    /// The display shows the whole image, also with a frame: computed at the size of the frame it was blurred and distorted,
    /// and the loupe showed the wrong place (No. 143).
    /// </summary>
    [Fact]
    public void WithAFrame_TheWholeImageKeepsItsSizeInTheDisplay()
    {
        var vm = WithImage(6000, 4000);
        var size = vm.PreviewSize();
        vm.CropSelection = new Rect(5000, 100, 350, 700);

        Assert.True(vm.HasFrame);
        Assert.Equal((350, 700), (vm.TargetWidth, vm.TargetHeight));   // the size fields refer to the frame
        Assert.Equal(new PixelSize(6000, 4000), vm.ViewOutputSize);
        Assert.Equal(size, vm.PreviewSize());
        Assert.Equal(6000, vm.CurrentLook().TargetWidth);              // the sharpening radius belongs to the whole image
    }

    [Fact]
    public void WithAFrame_TheWholeImageFollowsTheScaleOfTheOutput()
    {
        var vm = WithImage(6000, 4000);
        vm.CropSelection = new Rect(5000, 100, 350, 700);
        vm.TargetWidth = 700;   // twice the size, the height follows

        Assert.Equal(1400, vm.TargetHeight);
        Assert.Equal(new PixelSize(12000, 8000), vm.ViewOutputSize);
        Assert.Equal(12000, vm.CurrentLook().TargetWidth);
        Assert.Equal(1.5, vm.PreviewSize().Width / (double)vm.PreviewSize().Height, 2);
    }

    /// <summary>The preview puts the AI upscaling of the frame at its place and leaves the image around it alone (No. 144).</summary>
    [Fact]
    public void ResizeWithDetail_ReplacesOnlyTheFrame()
    {
        using var image = new MagickImage(MagickColors.Green, 300, 200);
        using var detail = new MagickImage(MagickColors.Red, 400, 200);   // 100 × 50 px at four times the size
        using var shown = MainViewModel.ResizeWithDetail(image, detail, new SourceRect(150, 100, 100, 50), 600, 400,
            FilterOption.Lanczos.Filter, gamma: false);

        Assert.Equal((600u, 400u), (shown.Width, shown.Height));
        var px = shown.GetPixels();
        bool Red(int x, int y) => px.GetPixel(x, y).ToColor()!.R > 60000;
        Assert.True(Red(300, 200) && Red(499, 299));
        Assert.False(Red(299, 200) || Red(300, 199) || Red(500, 299) || Red(499, 300));
    }
}
