using System;
using System.Collections.Generic;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using ImageConverter.Core.Imaging;
using ImageMagick;

namespace ImageConverter.ViewModels;

/// <summary>
/// The frame of an image: a selection that stays on the image without cropping it. The image stays whole and the frame
/// can be moved at any time; export and printing take only its content, and the size fields refer to it.
/// </summary>
/// <remarks>
/// Stored as fractions of the finished image (0 … 1), so that it keeps its place when the image changes size (AI
/// upscaling, a geometry stage switched on or off). The corner radius is a fraction of the frame's shorter side.
/// </remarks>
/// <param name="X">Left edge as a fraction of the width of the finished image.</param>
/// <param name="Y">Top edge as a fraction of its height.</param>
/// <param name="W">Width as a fraction of its width.</param>
/// <param name="H">Height as a fraction of its height.</param>
/// <param name="Radius">Rounded corners as a fraction of the shorter side of the frame in pixels.</param>
internal readonly record struct ImageFrame(double X, double Y, double W, double H, double Radius)
{
    /// <summary>The frame for a selection in pixels of a finished image.</summary>
    /// <param name="r">Selection in pixels.</param>
    /// <param name="width">Width of the finished image in px.</param>
    /// <param name="height">Height of the finished image in px.</param>
    /// <param name="radius">Corner radius in px.</param>
    /// <returns>The frame, clamped to the image.</returns>
    public static ImageFrame FromPixels(Rect r, int width, int height, double radius)
    {
        double w = Math.Max(1, width), h = Math.Max(1, height);
        var x0 = Math.Clamp(r.X, 0, w - 1);
        var y0 = Math.Clamp(r.Y, 0, h - 1);
        var x1 = Math.Clamp(r.Right, x0 + 1, w);
        var y1 = Math.Clamp(r.Bottom, y0 + 1, h);
        var shorter = Math.Max(1, Math.Min(x1 - x0, y1 - y0));
        return new ImageFrame(x0 / w, y0 / h, (x1 - x0) / w, (y1 - y0) / h, Math.Max(0, radius) / shorter);
    }

    /// <summary>The frame in whole pixels of a finished image of the given size, at least 1 × 1 and inside the image.</summary>
    /// <param name="width">Width of the finished image in px.</param>
    /// <param name="height">Height of the finished image in px.</param>
    /// <returns>Left, top, width and height in px.</returns>
    public (int X, int Y, int W, int H) Pixels(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        var x = Math.Clamp((int)Math.Round(X * width), 0, width - 1);
        var y = Math.Clamp((int)Math.Round(Y * height), 0, height - 1);
        var w = Math.Clamp((int)Math.Round(W * width), 1, width - x);
        var h = Math.Clamp((int)Math.Round(H * height), 1, height - y);
        return (x, y, w, h);
    }

    /// <summary>The frame as a selection in pixels of a finished image of the given size.</summary>
    /// <param name="width">Width of the finished image in px.</param>
    /// <param name="height">Height of the finished image in px.</param>
    /// <returns>The selection rectangle.</returns>
    public Rect ToRect(int width, int height)
    {
        var (x, y, w, h) = Pixels(width, height);
        return new Rect(x, y, w, h);
    }

    /// <summary>The corner radius in px for a finished image of the given size.</summary>
    /// <param name="width">Width of the finished image in px.</param>
    /// <param name="height">Height of the finished image in px.</param>
    /// <returns>The radius in px.</returns>
    public double RadiusPixels(int width, int height)
    {
        var (_, _, w, h) = Pixels(width, height);
        return Radius * Math.Min(w, h);
    }

    /// <summary>The same frame after the image has been rotated by 90° clockwise.</summary>
    public ImageFrame RotatedRight() => new(1 - Y - H, X, H, W, Radius);

    /// <summary>The same frame after the image has been rotated by 90° counter-clockwise.</summary>
    public ImageFrame RotatedLeft() => new(Y, 1 - X - W, H, W, Radius);

    /// <summary>The same frame after the image has been mirrored left ↔ right.</summary>
    public ImageFrame Flipped() => new(1 - X - W, Y, W, H, Radius);

    /// <summary>Crops an image of the finished size to the frame, with rounded corners where set.</summary>
    /// <param name="image">The finished image (or a copy of it at another scale, such as the AI upscaling); not modified.</param>
    /// <returns>A new image owned by the caller.</returns>
    public MagickImage CropOf(MagickImage image)
    {
        int iw, ih;
        lock (image) (iw, ih) = ((int)image.Width, (int)image.Height);
        var (x, y, w, h) = Pixels(iw, ih);
        lock (image) return ImageOps.Crop(image, x, y, w, h, Radius * Math.Min(w, h));
    }

    /// <summary>The rounded corners of the frame on an image that already is its content, such as the AI upscaling of it.</summary>
    /// <param name="content">The content of the frame at any scale; not modified.</param>
    /// <returns>A new image owned by the caller.</returns>
    public MagickImage RoundedCopy(MagickImage content)
    {
        lock (content)
        {
            int w = (int)content.Width, h = (int)content.Height;
            return ImageOps.Crop(content, 0, 0, w, h, Radius * Math.Min(w, h));
        }
    }
}

// The frame per image: kept independently of the shared settings, because it belongs to the individual image like
// rotation and crop (with "Same settings for all images" every image still has its own frame).
public partial class MainViewModel
{
    /// <summary>The frames of the open images, by path.</summary>
    private readonly Dictionary<string, ImageFrame> _frames = new(StringComparer.Ordinal);

    /// <summary>Size of the finished image of the current file in px; the frame refers to it.</summary>
    private (int Width, int Height) _resultSize = (4000, 3000);

    /// <summary>Set while the program itself puts the stored frame on screen; the store then stays as it is.</summary>
    private bool _restoringFrame;

    /// <summary>Entry in the "Ratio" list: frames take over the ratio of the first frame (with "Same settings for all images").</summary>
    internal const string SharedFrameRatio = "Wie die anderen Rahmen";

    /// <summary>
    /// Width : height that new frames take over (preset <see cref="SharedFrameRatio"/>); set from the first frame drawn
    /// while "Same settings for all images" is ticked. 0 = none.
    /// </summary>
    [ObservableProperty] public partial double FrameRatio { get; set; }

    partial void OnFrameRatioChanged(double value) => OnPropertyChanged(nameof(AspectRatio));

    /// <summary>The selection on screen is the frame: no geometry tool is open (those use the selection for themselves).</summary>
    private bool FrameEditable => !RotationTool && !PerspectiveTool && !DewarpTool;

    /// <summary>Whether the current image has a frame.</summary>
    public bool HasFrame => CurrentPath is { } path && _frames.ContainsKey(path);

    /// <summary>The frame of an image, if it has one.</summary>
    /// <param name="path">Path of the image.</param>
    /// <returns>The frame, or null.</returns>
    internal ImageFrame? FrameOf(string path) => _frames.TryGetValue(path, out var f) ? f : null;

    /// <summary>The image cropped to its frame for export and printing, or null if it has none.</summary>
    /// <param name="path">Path of the image.</param>
    /// <param name="finished">The finished image of that file; not modified.</param>
    /// <returns>A new image owned by the caller, or null.</returns>
    internal MagickImage? FramedCopy(string path, MagickImage finished) => FrameOf(path) is { } f ? f.CropOf(finished) : null;

    /// <summary>Size the size fields refer to: the frame of the current image, otherwise the finished image.</summary>
    private (int Width, int Height) FramedSize()
    {
        if (CurrentPath is { } path && _frames.TryGetValue(path, out var f))
        {
            var (_, _, w, h) = f.Pixels(_resultSize.Width, _resultSize.Height);
            return (w, h);
        }
        return _resultSize;
    }

    /// <summary>Takes over a changed selection as the frame of the current image (drawn, moved, removed, undone).</summary>
    /// <param name="value">The selection in pixels of the finished image, or null.</param>
    private void StoreFrame(Rect? value)
    {
        if (_restoringFrame || !FrameEditable || CurrentPath is not { } path || _resultSize.Width <= 0) return;
        if (value is { Width: >= 1, Height: >= 1 } r)
            _frames[path] = ImageFrame.FromPixels(r, _resultSize.Width, _resultSize.Height, CornerRadius);
        else
            _frames.Remove(path);
        OnPropertyChanged(nameof(HasFrame));
        OnPropertyChanged(nameof(ViewOutputSize));
        if (!_isSyncingSize) FollowFrameSize();
    }

    /// <summary>The corner radius changed: belongs to the frame.</summary>
    partial void OnCornerRadiusChanged(double value)
    {
        if (_restoringFrame || !FrameEditable || CurrentPath is not { } path || !_frames.TryGetValue(path, out var f)) return;
        var (_, _, w, h) = f.Pixels(_resultSize.Width, _resultSize.Height);
        _frames[path] = f with { Radius = Math.Max(0, value) / Math.Max(1, Math.Min(w, h)) };
    }

    /// <summary>Puts the stored frame of the current image on screen (after a new image state, a tool closed, an image switch).</summary>
    private void ShowStoredFrame()
    {
        _restoringFrame = true;
        try
        {
            if (FrameEditable && CurrentPath is { } path && _frames.TryGetValue(path, out var f))
            {
                CropSelection = f.ToRect(_resultSize.Width, _resultSize.Height);
                CornerRadius = f.RadiusPixels(_resultSize.Width, _resultSize.Height);
            }
            else if (FrameEditable)
            {
                CropSelection = null;
            }
        }
        finally
        {
            _restoringFrame = false;
        }
        OnPropertyChanged(nameof(HasFrame));
    }

    /// <summary>A state for the current image with its own frame instead of the one of the state (image switch).</summary>
    /// <param name="s">The state, for example converted from another image.</param>
    /// <returns>The state with the stored frame of the current image.</returns>
    private SettingsState WithStoredFrame(SettingsState s)
    {
        if (CurrentPath is { } path && _frames.TryGetValue(path, out var f))
            return s with { CropSelection = f.ToRect(_resultSize.Width, _resultSize.Height), CornerRadius = f.RadiusPixels(_resultSize.Width, _resultSize.Height) };
        return s with { CropSelection = null, CornerRadius = 0 };
    }

    /// <summary>Changes the stored frame of the current image along with a rotation or mirroring of the image.</summary>
    /// <param name="change">How the frame moves.</param>
    private void TurnFrame(Func<ImageFrame, ImageFrame> change)
    {
        if (CurrentPath is { } path && _frames.TryGetValue(path, out var f)) _frames[path] = change(f);
    }

    /// <summary>
    /// The frame changed in size: the size fields refer to it. Untouched size → the frame's size; chain closed → the edge
    /// entered last stays and the other follows the frame; chain open → the dimensions stay as set.
    /// </summary>
    private void FollowFrameSize()
    {
        var (w, h) = FramedSize();
        if (w <= 0 || h <= 0 || (w == SourceWidth && h == SourceHeight)) return;
        var untouched = TargetWidth == SourceWidth && TargetHeight == SourceHeight;
        _isSyncingSize = true;
        try
        {
            SourceWidth = w;
            SourceHeight = h;
            if (untouched)
            {
                TargetWidth = w;
                TargetHeight = h;
                WidthIsLeading = true;
            }
            else if (KeepAspectRatio)
            {
                if (WidthIsLeading) TargetHeight = Math.Max(1, (int)Math.Round(TargetWidth * (double)h / w));
                else TargetWidth = Math.Max(1, (int)Math.Round(TargetHeight * (double)w / h));
            }
        }
        finally
        {
            _isSyncingSize = false;
        }
        _calc = new ResizeCalculator(w, h);
        UpdatePrintSizeFromPixels();
        NotifySizeDerived();
    }

    /// <summary>
    /// End of drawing a frame with "Same settings for all images" ticked and the ratio free: its ratio becomes the one
    /// for the frames of all other images.
    /// </summary>
    /// <remarks>Belongs to the same undo step as drawing the frame, so one undo removes both.</remarks>
    private void TakeOverFrameRatio()
    {
        if (!ApplyToAll || CurrentPath is null || SelectedAspectPreset != "Frei" || !FrameEditable
            || CropSelection is not { Width: >= 2, Height: >= 2 } r) return;
        using (SuppressHistory())
        {
            FrameRatio = r.Width / r.Height;
            SelectedAspectPreset = SharedFrameRatio;
        }
    }
}
