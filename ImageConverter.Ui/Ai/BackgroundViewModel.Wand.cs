using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageConverter.Controls;
using ImageConverter.Core.Ai;
using ImageConverter.Core.Ai.Upscale;
using ImageConverter.Core.Imaging;
using ImageConverter.ViewModels;
using ImageMagick;

namespace ImageConverter.Ai;

/// <summary>
/// Magic wand of the "Hintergrund" tab: clicks select areas of similar colour, new, added or taken away; only "Auswahl
/// entfernen" (or "Hintergrund entfernen" with the model) turns what is selected into background (docs/KI-HINTERGRUND.md,
/// „Zauberstab“).
/// </summary>
/// <remarks>
/// The clicks are kept in pixels of the pixel image, so they stay valid when the image is flipped, rotated or cropped.
/// The selection is computed on the same reduced region as the model's mask (<see cref="BackgroundRemover.Guide"/>), so
/// that the preview shows exactly what "Anwenden" removes.
/// </remarks>
public partial class BackgroundViewModel
{
    /// <summary>Model identifier of a background step without a model: only the magic wand says what is background.</summary>
    internal const string WandOnlyId = "wand-only";

    /// <summary>The entry "Ohne Modell" at the end of the model list.</summary>
    public static AiModel WandOnly { get; } = new(WandOnlyId, "Ohne Modell", "Nur Zauberstab und Pinsel, keine KI",
        "Ohne Modell sagt allein der Zauberstab, was Hintergrund ist – schnell und genau bei einfarbigem Hintergrund, etwa bei Produktfotos vor Weiß. Kanten und Farben werden trotzdem am Foto verfeinert.",
        AiModelKind.Background, "", 0, "", false, "", "", false, "");

    /// <summary>Choices for the sample square of the wand.</summary>
    internal static readonly string[] WandSampleLabels = ["Einzelner Pixel", "Mittel aus 3 × 3", "Mittel aus 5 × 5"];

    private static readonly int[] WandSampleSizes = [1, 3, 5];

    // Selection colour: the accent blue, tinted over the image; its edge dashed light and dark so that it shows on any colour
    private const byte TintR = 0x2F, TintG = 0x7B, TintB = 0xF6;
    private const double TintAlpha = 0.45;

    // ------------------------------------------------------------ Tool and settings

    /// <summary>Whether the mouse is the magic wand.</summary>
    public bool IsWand
    {
        get => Tool == BackgroundTool.Wand;
        set { if (value) Tool = BackgroundTool.Wand; }
    }

    /// <summary>Whether clicks in the preview select: wand chosen, tab selected, an image loaded, no computation running.</summary>
    public bool IsWanding => IsTabActive && Tool == BackgroundTool.Wand && _main.HasImage && !IsRunning;

    /// <summary>What a click without Shift or Alt does: new selection, add or take away.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWandNew), nameof(IsWandAdd), nameof(IsWandSubtract))]
    public partial WandOp WandMode { get; set; } = WandOp.New;

    public bool IsWandNew => IsWand && WandMode == WandOp.New;
    public bool IsWandAdd => IsWand && WandMode == WandOp.Add;
    public bool IsWandSubtract => IsWand && WandMode == WandOp.Subtract;

    /// <summary>Chooses what a click does and makes the mouse the wand.</summary>
    [RelayCommand]
    private void SetWandMode(WandOp mode)
    {
        if (mode is WandOp.New or WandOp.Add or WandOp.Subtract) WandMode = mode;
        Tool = BackgroundTool.Wand;
    }

    /// <summary>
    /// Tolerance 0 … 100: how different a colour may be and still be selected (<see cref="MagicWand.Threshold"/>). Changing
    /// it changes the last click as well, so the selection can be adjusted after clicking.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WandToleranceLabel))]
    public partial double WandTolerance { get; set; } = MagicWand.DefaultTolerance;

    public string WandToleranceLabel => $"{WandTolerance:0}";

    /// <summary>Only the area connected to the click; off: every pixel of a similar colour in the shown area.</summary>
    [ObservableProperty] public partial bool WandContiguous { get; set; } = true;

    /// <summary>
    /// Width of the soft edge of the selection in pixels of the image, half inside and half outside; 0 = an edge as sharp as
    /// the photo (<see cref="MagicWand.Matte"/>, <see cref="MagicWand.Feather"/>, <see cref="BackgroundRemover.Compose"/>).
    /// Values between 0 and the narrowest soft edge the image allows (<see cref="FeatherMinimum"/>) snap to the nearer of
    /// the two, so that the slider shows the edge that is computed.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WandFeatherLabel))]
    public partial double WandFeather { get; set; }

    /// <summary>The soft edge that is computed: at least <see cref="FeatherMinimum"/> when there is one.</summary>
    public string WandFeatherLabel => $"{(WandFeather > 0 ? Math.Max(WandFeather, FeatherMinimum()) : 0):0} px";

    /// <summary>Widest soft edge the slider offers, in pixels.</summary>
    public const double MaxWandFeather = 100;

    public IReadOnlyList<string> WandSamples => WandSampleLabels;

    /// <summary>Which colour a click compares with: the clicked pixel or the mean of the square around it.</summary>
    [ObservableProperty] public partial string SelectedWandSample { get; set; } = WandSampleLabels[0];

    private int WandSample => WandSampleSizes[Math.Max(0, Array.IndexOf(WandSampleLabels, SelectedWandSample))];

    private bool _syncingWand;   // the settings follow the last click after undo, not the other way round

    partial void OnWandToleranceChanged(double value) => RetuneLastClick();
    partial void OnWandContiguousChanged(bool value) => RetuneLastClick();
    partial void OnSelectedWandSampleChanged(string value) => RetuneLastClick();

    partial void OnWandFeatherChanged(double value)
    {
        var least = FeatherMinimum();
        if (value > 0 && value < least)
        {
            WandFeather = value < least / 2 ? 0 : least;   // calls this again with the snapped value
            return;
        }
        if (WandSteps.Count > 0) WandApplied = false;
        RefreshWand();
    }

    /// <summary>
    /// Narrowest soft edge the current image allows, in pixels: one pixel of the working grid the selection is computed on
    /// (1 px up to <see cref="BackgroundRemover.WorkEdge"/> pixels shown, 3 px on a 24-megapixel photo). A narrower one
    /// cannot be computed on the grid and would come out the same as this one.
    /// </summary>
    private double FeatherMinimum()
    {
        if (_main.CurrentImage is not { } current) return 1;
        var start = _main.LastBackground()?.Base ?? current;
        int pw, ph;
        lock (start) (pw, ph) = ((int)start.Width, (int)start.Height);
        return Math.Max(1, Math.Ceiling(1 / BackgroundRemover.WorkScale(ShownRegion(pw, ph)) - 1e-6));
    }

    /// <summary>The settings changed: the last click takes them (the selection follows the slider).</summary>
    private void RetuneLastClick()
    {
        if (_syncingWand || WandSteps.Count == 0 || WandSteps[^1] is not { Op: not WandOp.Invert } last) return;
        WandSteps = [.. WandSteps.Take(WandSteps.Count - 1), last with { Tolerance = WandTolerance, Contiguous = WandContiguous, Sample = WandSample }];
        WandApplied = false;
        RefreshWand();
    }

    // ------------------------------------------------------------ Selection

    /// <summary>The steps of the selection, oldest first; click positions in pixels of the pixel image.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWand))]
    [NotifyCanExecuteChangedFor(nameof(UndoWandCommand), nameof(ClearWandCommand), nameof(RemoveSelectionCommand))]
    public partial IReadOnlyList<WandStep> WandSteps { get; set; } = [];

    public bool HasWand => WandSteps.Count > 0;

    /// <summary>The selection has been applied: hidden in the preview until it changes.</summary>
    [ObservableProperty] public partial bool WandApplied { get; set; }

    partial void OnWandAppliedChanged(bool value)
    {
        if (value) RefreshWand();   // hide it; the other changes refresh themselves
    }

    /// <summary>The selection as shown over the displayed image; null when there is none or it is hidden.</summary>
    [ObservableProperty] public partial Bitmap? WandOverlay { get; set; }

    /// <summary>How much is selected, or why nothing is shown.</summary>
    [ObservableProperty] public partial string? WandInfo { get; set; }

    /// <summary>A click in the preview: Shift adds, Alt takes away, otherwise <see cref="WandMode"/>.</summary>
    [RelayCommand]
    private void WandClick(WandPick pick)
    {
        if (!IsWanding) return;
        var (x, y) = _main.ShownToPixels(pick.X, pick.Y);
        var op = pick.Add ? WandOp.Add : pick.Subtract ? WandOp.Subtract : WandMode;
        var step = new WandStep(op, x, y, WandTolerance, WandContiguous, WandSample);
        WandSteps = op == WandOp.New ? [step] : [.. WandSteps, step];
        WandApplied = false;
        Status = null;
        RefreshWand();
    }

    private bool CanEditWand => HasWand && !IsRunning;

    /// <summary>Takes back the last click (or "invert"); the settings jump to the click that is now last.</summary>
    [RelayCommand(CanExecute = nameof(CanEditWand))]
    private void UndoWand()
    {
        WandSteps = WandSteps.Take(WandSteps.Count - 1).ToArray();
        if (WandSteps.LastOrDefault(s => s.Op != WandOp.Invert) is { } last)
        {
            _syncingWand = true;
            try
            {
                WandTolerance = last.Tolerance;
                WandContiguous = last.Contiguous;
                SelectedWandSample = WandSampleLabels[Math.Max(0, Array.IndexOf(WandSampleSizes, last.Sample))];
            }
            finally
            {
                _syncingWand = false;
            }
        }
        WandApplied = false;
        RefreshWand();
    }

    /// <summary>Removes the whole selection; the next "Anwenden" is without the wand again.</summary>
    [RelayCommand(CanExecute = nameof(CanEditWand))]
    private void ClearWand()
    {
        ClearWandSteps();
        Status = null;
    }

    private bool CanInvertWand => _main.HasImage && !IsRunning;

    /// <summary>Swaps selected and not selected: to click the subject instead of the background.</summary>
    [RelayCommand(CanExecute = nameof(CanInvertWand))]
    private void InvertWand()
    {
        WandSteps = [.. WandSteps, WandStep.Inverted];
        WandApplied = false;
        RefreshWand();
    }

    /// <summary>"Auswahl entfernen" or, with a blurred background, "Auswahl unscharf machen".</summary>
    public string RemoveSelectionText => Mode == BackgroundMode.Blur ? Tr.T("Auswahl unscharf machen") : Tr.T("Auswahl entfernen");

    private bool CanRemoveSelection => HasWand && !IsRunning && _main.HasImage && !_main.IsEditing;

    /// <summary>
    /// Turns what is selected into background (transparent or blurred, as chosen in the tab). A result of the model stays:
    /// the last background step with a model is computed again with its remembered mask and the selection – no new
    /// detection; without such a step only the selection counts.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRemoveSelection))]
    private Task RemoveSelection() => Run(ModelToKeep());

    /// <summary>The model of the last background step if it had one that is still installed; otherwise <see cref="WandOnly"/>.</summary>
    private AiModel ModelToKeep() =>
        _main.LastStep(ImageStepKind.Background)?.Step.Spec is BackgroundStepSpec { ModelId: var id } && id != WandOnlyId
        && Available.FirstOrDefault(m => m.Id == id) is { } model
            ? model
            : WandOnly;

    private void ClearWandSteps()
    {
        WandSteps = [];
        WandApplied = false;
        _wand = null;   // its grid belongs to the image
        RefreshWand();
    }

    /// <summary>Takes the selection of the wand steps out of a mask (as background); the mask itself if there are none.</summary>
    /// <param name="mask">Mask of the model or <see cref="BackgroundRemover.Plain"/>.</param>
    /// <param name="steps">Wand steps in pixels of the pixel image.</param>
    /// <param name="feather">Width of the soft edge in pixels of the image (<see cref="WandFeather"/>).</param>
    /// <param name="selector">The selector of the preview if it was computed on the same image and region; null = compute.</param>
    /// <returns>The mask, and the softened selection for <see cref="BackgroundRemover.Compose"/> (null with a hard edge).</returns>
    private static (BackgroundMask Mask, float[]? Soft) WithWand(BackgroundMask mask, IReadOnlyList<WandStep> steps, double feather, WandSelector? selector)
    {
        if (steps.Count == 0) return (mask, null);
        var (image, selection) = selector is { Image: var img } && img.Width == mask.Width && img.Height == mask.Height
            ? (img, selector.Select(steps))
            : SelectOn(new WandImage(mask.Guide, mask.Width, mask.Height), mask.Region, steps);
        var (edge, soft) = Edge(selection, image, mask.Region, steps, feather);
        return (BackgroundRemover.WithoutSelection(mask, edge), soft);
    }

    private static (WandImage Image, float[] Selection) SelectOn(WandImage image, SourceRect region, IReadOnlyList<WandStep> steps) =>
        (image, MagicWand.Select(image, steps, (x, y) => BackgroundRemover.ToWorkGrid(region, x, y)));

    /// <summary>
    /// The edge of the selection as it is applied: following the colours of the photo (<see cref="MagicWand.Matte"/>) and,
    /// with a soft edge, softened over its width – at least one pixel of the working grid (<see cref="FeatherMinimum"/>).
    /// </summary>
    /// <returns>The selection with its edge; with a soft edge the same array again as the edge <see cref="BackgroundRemover.Compose"/>
    /// takes as set (null without one: the edge is refined at the photo).</returns>
    private static (float[] Edge, float[]? Soft) Edge(float[] selection, WandImage image, SourceRect region, IReadOnlyList<WandStep> steps, double feather)
    {
        var matte = MagicWand.Matte(selection, image, MagicWand.Tolerance(steps));
        if (!(feather > 0)) return (matte, null);
        var soft = MagicWand.Feather(matte, image.Width, image.Height, Math.Max(1, feather * BackgroundRemover.WorkScale(region)));
        return (soft, soft);
    }

    // ------------------------------------------------------------ Preview

    /// <summary>Colours of the shown region for the wand, per image and region (built on the first click).</summary>
    private (MagickImage Image, SourceRect Region, WandSelector Selector)? _wand;

    private bool _wandBusy, _wandAgain;

    /// <summary>What the overlay is computed from, read on the UI thread.</summary>
    private sealed record WandInput(MagickImage Start, SourceRect Region, WandStep[] Steps, double Feather, int PixelWidth, int PixelHeight,
        AiPreviewSize Size, (GeometryRecipe Recipe, GeometryStages Stages) Geometry, WandSelector? Selector);

    /// <summary>
    /// Computes the selection and its overlay in the background; calls while one is running are merged into one more run
    /// with the newest state (dragging the tolerance slider).
    /// </summary>
    private async void RefreshWand()
    {
        if (_wandBusy)
        {
            _wandAgain = true;
            return;
        }
        _wandBusy = true;
        try
        {
            while (true)
            {
                _wandAgain = false;
                if (WandInputNow() is not { } input)
                {
                    WandOverlay = null;
                    WandInfo = HasWand && WandApplied ? Tr.T("Auswahl angewendet. Ein neuer Klick oder eine geänderte Einstellung zeigt sie wieder.") : null;
                    OnPropertyChanged(nameof(WandFeatherLabel));   // the image, and with it the narrowest soft edge, may have changed
                    return;
                }
                var (frame, share, selector) = await Task.Run(() => RenderWand(input));
                if (_wandAgain) continue;   // changed meanwhile: compute the newest state
                _wand = (input.Start, input.Region, selector);
                OnPropertyChanged(nameof(WandFeatherLabel));
                WandOverlay = ImageConverter.Imaging.BitmapOps.FromBgra(frame.Bgra, frame.Width, frame.Height);
                WandInfo = Tr.T("Ausgewählt: {0:0.#} % des sichtbaren Bildes.", share * 100);
                return;
            }
        }
        catch (Exception ex) when (ex is MagickException or InvalidOperationException or ArgumentException)
        {
            WandOverlay = null;
            WandInfo = Tr.T("Fehler: {0}", ex.Message);
        }
        finally
        {
            _wandBusy = false;
        }
    }

    /// <summary>The state to show the selection for; null when nothing is to be shown.</summary>
    private WandInput? WandInputNow()
    {
        if (!IsTabActive || WandSteps.Count == 0 || WandApplied || _main.CurrentImage is not { } current) return null;
        // The image a run starts from (before the last background step), as in Apply
        var start = _main.LastBackground()?.Base ?? current;
        int pw, ph;
        lock (start) (pw, ph) = ((int)start.Width, (int)start.Height);
        var region = ShownRegion(pw, ph);
        var preview = _main.PreviewSize();
        var size = AiPreviewSize.Fit(pw, ph, Math.Max(preview.Width, preview.Height));
        var selector = _wand is { } w && ReferenceEquals(w.Image, start) && w.Region == region ? w.Selector : null;
        return new WandInput(start, region, WandSteps.ToArray(), WandFeather, pw, ph, size, _main.ShownGeometry, selector);
    }

    /// <summary>Computes the selection and draws it over the whole pixel image at preview size, then with the geometry shown.</summary>
    private static (AiPreviewFrame Frame, double Share, WandSelector Selector) RenderWand(WandInput input)
    {
        var region = input.Region;
        var selector = input.Selector;
        if (selector is null)
        {
            var (w, h) = BackgroundRemover.WorkSize(region);
            selector = new WandSelector(new WandImage(BackgroundRemover.Guide(input.Start, region), w, h),
                (x, y) => BackgroundRemover.ToWorkGrid(region, x, y));
        }
        int gw = selector.Image.Width, gh = selector.Image.Height;
        var (selection, _) = Edge(selector.Select(input.Steps), selector.Image, region, input.Steps, input.Feather);   // shown as it will be applied
        var share = selection.Length == 0 ? 0 : selection.Average(v => (double)v);

        // Selection on the preview grid of the whole pixel image (0 outside the shown region)
        int fw = input.Size.Width, fh = input.Size.Height;
        var values = new float[fw * fh];
        double sx = input.PixelWidth / (double)fw, sy = input.PixelHeight / (double)fh, scale = gw / (double)region.Width;
        Parallel.For(0, fh, v =>
        {
            var py = (v + 0.5) * sy;
            if (py < region.Y || py >= region.Y + region.Height) return;
            var gy = Math.Clamp((py - region.Y) * scale - 0.5, 0, gh - 1);
            int y0 = (int)gy, y1 = Math.Min(y0 + 1, gh - 1);
            var fy = (float)(gy - y0);
            for (var u = 0; u < fw; u++)
            {
                var px = (u + 0.5) * sx;
                if (px < region.X || px >= region.X + region.Width) continue;
                var gx = Math.Clamp((px - region.X) * scale - 0.5, 0, gw - 1);
                int x0 = (int)gx, x1 = Math.Min(x0 + 1, gw - 1);
                var fx = (float)(gx - x0);
                var top = selection[y0 * gw + x0] * (1 - fx) + selection[y0 * gw + x1] * fx;
                var bottom = selection[y1 * gw + x0] * (1 - fx) + selection[y1 * gw + x1] * fx;
                values[v * fw + u] = top * (1 - fy) + bottom * fy;
            }
        });

        // Tint, and a dashed edge on both sides of the border (half selected)
        var bgra = new byte[fw * fh * 4];
        Parallel.For(0, fh, v =>
        {
            for (var u = 0; u < fw; u++)
            {
                var i = v * fw + u;
                var inside = values[i] >= 0.5f;
                var edge = u > 0 && values[i - 1] >= 0.5f != inside || u < fw - 1 && values[i + 1] >= 0.5f != inside
                           || v > 0 && values[i - fw] >= 0.5f != inside || v < fh - 1 && values[i + fw] >= 0.5f != inside;
                var o = i * 4;
                if (edge)
                {
                    var light = (u + v) / 4 % 2 == 0;
                    bgra[o] = bgra[o + 1] = bgra[o + 2] = light ? (byte)255 : (byte)0;
                    bgra[o + 3] = 230;
                }
                else if (values[i] > 0)
                {
                    (bgra[o], bgra[o + 1], bgra[o + 2]) = (TintB, TintG, TintR);
                    bgra[o + 3] = (byte)Math.Round(values[i] * TintAlpha * 255);
                }
            }
        });
        var frame = MainViewModel.ShowWithGeometry(new AiPreviewFrame(bgra, fw, fh), 0, false, input.Geometry.Recipe, input.Geometry.Stages);
        return (frame, share, selector);
    }
}
