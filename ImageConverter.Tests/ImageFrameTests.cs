using Avalonia;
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
}
