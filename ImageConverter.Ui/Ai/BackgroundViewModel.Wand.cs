using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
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
/// <para>
/// What was removed stays removed: the background step keeps every selection removed in it
/// (<see cref="BackgroundStepSpec.WandPasses"/>), and a new attempt computes all of them again from the image before the
/// step, so that the edges are as clean as with one selection. A click with "Neu" after a removal begins another selection,
/// which the next removal adds as its own undo step; changing the selection just removed (settings, last click, Shift or
/// Alt) replaces it in the step (No. 138).
/// </para>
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
    /// Tolerance of hue and saturation, 0 … 100 (<see cref="WandTolerance.ColourLimit"/>). Changing it changes the chosen
    /// click as well (<see cref="WandRows"/>), so the selection can be adjusted after clicking; the same for <see cref="WandLightness"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WandColourLabel))]
    public partial double WandColour { get; set; } = WandTolerance.Default.Colour;

    public string WandColourLabel => $"{WandColour:0}";

    /// <summary>Tolerance of the lightness, 0 … 100 (<see cref="WandTolerance.LightnessLimit"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WandLightnessLabel))]
    public partial double WandLightness { get; set; } = WandTolerance.Default.Lightness!.Value;

    public string WandLightnessLabel => $"{WandLightness:0}";

    private WandTolerance Tolerance => new(WandColour, WandLightness);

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

    private bool _syncingWand;   // the settings follow the chosen click, not the other way round

    partial void OnWandColourChanged(double value) => RetuneChosen();
    partial void OnWandLightnessChanged(double value) => RetuneChosen();
    partial void OnWandContiguousChanged(bool value) => RetuneChosen();
    partial void OnSelectedWandSampleChanged(string value) => RetuneChosen();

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

    // ------------------------------------------------------------ Selection

    /// <summary>The steps of the selection in the order they are applied (<see cref="WandRows"/>); click positions in pixels of the pixel image.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWand))]
    [NotifyCanExecuteChangedFor(nameof(UndoWandCommand), nameof(ClearWandCommand), nameof(InvertWandCommand), nameof(RemoveSelectionCommand))]
    public partial IReadOnlyList<WandStep> WandSteps { get; set; } = [];

    public bool HasWand => WandSteps.Count > 0;

    /// <summary>The selection has been applied: hidden in the preview until it changes.</summary>
    [ObservableProperty] public partial bool WandApplied { get; set; }

    /// <summary>
    /// The background step whose last selection <see cref="WandSteps"/> is: changing it and removing again replaces that
    /// selection. null when the clicks begin a new selection, which is removed in addition to the earlier ones.
    /// </summary>
    private BackgroundStepSpec? _wandAppliedIn;

    /// <summary>The last background step the image still contains, since the last "Apply selection"; null for none.</summary>
    private BackgroundStepSpec? LastBackgroundSpec => _main.LastStep(ImageStepKind.Background)?.Step.Spec as BackgroundStepSpec;

    /// <summary>Whether the selection is part of the image as it is now (not after undoing the removal).</summary>
    private bool WandShownApplied => WandApplied && _wandAppliedIn is { } applied && ReferenceEquals(LastBackgroundSpec, applied);

    /// <summary>
    /// The selections a new attempt keeps from the last background step: all of them while the clicks are a new selection,
    /// all but the last while they change the selection removed last (No. 138).
    /// </summary>
    /// <param name="last">The last background step the image contains; null for none.</param>
    /// <param name="appliedIn">The step whose last selection the current clicks change; null when they are a new selection.
    /// Another step than <paramref name="last"/> (its removal was undone) counts as a new selection.</param>
    /// <param name="clicks">Number of steps of the current selection.</param>
    /// <returns>The selections to keep, oldest first, and whether the current one is added to them (a new undo step) rather
    /// than replacing the one removed last.</returns>
    internal static (IReadOnlyList<WandPass> Before, bool Adds) KeptSelections(BackgroundStepSpec? last, BackgroundStepSpec? appliedIn, int clicks)
    {
        if (last is null) return ([], clicks > 0);
        return ReferenceEquals(last, appliedIn) ? (last.WandBefore ?? [], false) : (last.WandPasses, clicks > 0);
    }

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
        var step = new WandStep(op, x, y, Tolerance, WandContiguous, WandSample);
        if (op == WandOp.New) _wandAppliedIn = null;   // a new selection: what was removed before stays removed
        AddRow(step);
        WandApplied = false;
        Status = null;
        RefreshWand();
    }

    private bool CanEditWand => HasWand && !IsRunning;

    /// <summary>Takes back the last click (or "invert"); if it was the chosen one, the newest one left is chosen.</summary>
    [RelayCommand(CanExecute = nameof(CanEditWand))]
    private void UndoWand()
    {
        if (NewestRow is { } newest) DropRow(newest);
        WandApplied = false;
        RefreshWand();
    }

    /// <summary>Removes the whole selection; what was removed with it before stays removed.</summary>
    [RelayCommand(CanExecute = nameof(CanEditWand))]
    private void ClearWand()
    {
        ClearWandSteps();
        Status = null;
    }

    /// <summary>Swaps selected and not selected: to click the subject instead of the background.</summary>
    [RelayCommand(CanExecute = nameof(CanEditWand))]
    private void InvertWand()
    {
        if (WandRows[^1].IsClick) AddRow(WandStep.Inverted);
        else DropRow(WandRows[^1]);   // twice is the same as not at all
        WandApplied = false;
        RefreshWand();
    }

    /// <summary>"Auswahl entfernen" or, with a blurred background, "Auswahl unscharf machen".</summary>
    public string RemoveSelectionText => Mode == BackgroundMode.Blur ? Tr.T("Auswahl unscharf machen") : Tr.T("Auswahl entfernen");

    private bool CanRemoveSelection => HasWand && !IsRunning && _main.HasImage && !_main.IsEditing;

    /// <summary>
    /// Turns what is selected into background (transparent or blurred, as chosen in the tab), in addition to what was removed
    /// before. A result of the model stays: the last background step with a model is computed again with its remembered mask
    /// and the selections – no new detection; without such a step only the selections count.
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
        WandRows.Clear();
        TakeRows(null);
        WandApplied = false;
        _wandAppliedIn = null;
        _wand = null;   // its grid belongs to the image
        RefreshWand();
    }

    /// <summary>
    /// Takes the selections of a background step out of a mask (as background), each with its own edge
    /// (<see cref="MagicWand.Merge"/>); the mask itself if there are none.
    /// </summary>
    /// <param name="mask">Mask of the model or <see cref="BackgroundRemover.Plain"/>.</param>
    /// <param name="passes">The selections, oldest first (<see cref="BackgroundStepSpec.WandPasses"/>), click positions in
    /// pixels of the pixel image.</param>
    /// <param name="selector">The selector of the preview if it was computed on the same image and region; null = compute. It
    /// gives the last selection (the one shown); the earlier ones are computed without it, so that its cache stays.</param>
    /// <returns>The mask, and the soft edges for <see cref="BackgroundRemover.Compose"/> (null if every selection has a hard edge).</returns>
    internal static (BackgroundMask Mask, float[]? Soft) WithWand(BackgroundMask mask, IReadOnlyList<WandPass> passes, WandSelector? selector)
    {
        if (passes.Count == 0) return (mask, null);
        var region = mask.Region;
        var shown = selector is { Image: var img } && img.Width == mask.Width && img.Height == mask.Height ? selector : null;
        var image = shown?.Image ?? new WandImage(mask.Guide, mask.Width, mask.Height);
        float[] Selected(int p) => p == passes.Count - 1 && shown is not null
            ? shown.Select(passes[p].Steps)
            : MagicWand.Select(image, passes[p].Steps, (x, y) => BackgroundRemover.ToWorkGrid(region, x, y));

        var (edge, soft) = passes.Count == 1
            ? Edge(Selected(0), image, region, passes[0].Steps, passes[0].Feather)
            : MagicWand.Merge(passes.Select((pass, p) => (Selected(p), pass.Feather * BackgroundRemover.WorkScale(region))).ToList(), image,
                passes.Select(pass => MagicWand.Tolerance(pass.Steps)).Aggregate(WandTolerance.Larger));
        return (BackgroundRemover.WithoutSelection(mask, edge), soft);
    }

    /// <summary>
    /// The edge of the selection as it is applied: following the colours of the photo (<see cref="MagicWand.Matte"/>) and,
    /// with a soft edge, softened over its width – at least one pixel of the working grid (<see cref="FeatherMinimum"/>).
    /// </summary>
    /// <returns>The selection with its edge; with a soft edge the same array again as the edge <see cref="BackgroundRemover.Compose"/>
    /// takes as set (null without one: the edge is refined at the photo).</returns>
    private static (float[] Edge, float[]? Soft) Edge(float[] selection, WandImage image, SourceRect region, IReadOnlyList<WandStep> steps, double feather)
    {
        // Several clicks: areas of different colour side by side, as with selections removed one after the other
        if (steps.Count(s => s.Op != WandOp.Invert) > 1) selection = MagicWand.CloseSeams(selection, image);
        var matte = MagicWand.Matte(selection, image, MagicWand.Tolerance(steps));
        if (!(feather > 0)) return (matte, null);
        var soft = MagicWand.Feather(matte, image.Width, image.Height, Math.Max(1, feather * BackgroundRemover.WorkScale(region)));
        return (soft, soft);
    }

    // ------------------------------------------------------------ Preview

    /// <summary>
    /// Colours of the shown region for the wand, per image and region: computed when the pointer first moves over the image or
    /// on the first click, whichever comes first.
    /// </summary>
    private (MagickImage Image, int Width, int Height, SourceRect Region, Task<WandSelector> Selector)? _wand;

    /// <summary>The selector for an image and region: the cached one, or a new one being computed.</summary>
    private Task<WandSelector> SelectorFor(MagickImage start, SourceRect region, int width, int height)
    {
        if (ReadySelector(start, region) is { } ready) return ready;
        var computing = Task.Run(() =>
        {
            var (w, h) = BackgroundRemover.WorkSize(region);
            return new WandSelector(new WandImage(BackgroundRemover.Guide(start, region), w, h), (x, y) => BackgroundRemover.ToWorkGrid(region, x, y));
        });
        _wand = (start, width, height, region, computing);
        return computing;
    }

    /// <summary>The cached selector for an image and region, finished or still being computed; null if there is none.</summary>
    private Task<WandSelector>? ReadySelector(MagickImage start, SourceRect region) =>
        _wand is { } w && ReferenceEquals(w.Image, start) && w.Region == region && !w.Selector.IsFaulted ? w.Selector : null;

    /// <summary>
    /// Gives the preview the colour a click at a position would compare with; replaced when the colours are ready, so that the
    /// swatch at the pointer appears without moving it.
    /// </summary>
    [ObservableProperty] public partial ColourProbe? WandProbe { get; set; }

    private ColourProbe NewProbe() => new(WandColourAt);

    /// <summary>
    /// The colour a click compares with: of the image the selection is computed on – before a removed background and without
    /// the adjustments of the preview – and averaged over the sample square. null while the colours are being computed.
    /// </summary>
    private Color? WandColourAt(double x, double y)
    {
        if (!IsWanding || StartNow(wait: false) is not var (start, region, pw, ph)) return null;
        var selector = SelectorFor(start, region, pw, ph);
        if (!selector.IsCompleted) ShowProbeWhenReady(selector);
        if (!selector.IsCompletedSuccessfully) return null;
        var (px, py) = _main.ShownToPixels(x, y);
        var (gx, gy) = BackgroundRemover.ToWorkGrid(region, px, py);
        return selector.Result.Image.ColourAt(gx, gy, WandSample) is var (r, g, b) ? Color.FromRgb(r, g, b) : null;
    }

    private Task<WandSelector>? _probeAwaits;

    private async void ShowProbeWhenReady(Task<WandSelector> selector)
    {
        if (ReferenceEquals(_probeAwaits, selector)) return;
        _probeAwaits = selector;
        await selector.ContinueWith(_ => { }, TaskScheduler.Default);   // a failure is reported by the click that needs the colours
        if (!ReferenceEquals(_probeAwaits, selector)) return;
        _probeAwaits = null;
        WandProbe = NewProbe();
    }

    private bool _wandBusy, _wandAgain;

    /// <summary>What the overlay is computed from, read on the UI thread; <c>Added</c>: the newest click if it adds a colour.</summary>
    private sealed record WandInput(SourceRect Region, WandStep[] Steps, double Feather, int PixelWidth, int PixelHeight,
        AiPreviewSize Size, (GeometryRecipe Recipe, GeometryStages Stages) Geometry, WandStep? Added, Task<WandSelector> Selector);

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
                    WandInfo = HasWand && WandShownApplied
                        ? Tr.T("Auswahl angewendet. Ein neuer Klick wählt weiter aus, das bisher Ausgewählte bleibt Hintergrund; eine geänderte Einstellung zeigt die Auswahl wieder zum Nachbessern.")
                        : null;
                    OnPropertyChanged(nameof(WandFeatherLabel));   // the image, and with it the narrowest soft edge, may have changed
                    return;
                }
                var selector = await input.Selector;
                ColourRows(selector);
                var (frame, share, hidden) = await Task.Run(() => RenderWand(input, selector));
                if (_wandAgain) continue;   // changed meanwhile: compute the newest state
                OnPropertyChanged(nameof(WandFeatherLabel));
                WandOverlay = ImageConverter.Imaging.BitmapOps.FromBgra(frame.Bgra, frame.Width, frame.Height);
                WandInfo = Tr.T("Ausgewählt: {0:0.#} % des sichtbaren Bildes.", share * 100)
                           + (hidden ? " " + Tr.T("Der letzte Klick liegt in einer abgezogenen Farbe – Abgezogenes geht vor.") : "");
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
        if (!IsTabActive || WandSteps.Count == 0 || WandShownApplied || StartNow(wait: true) is not var (start, region, pw, ph)) return null;
        var preview = _main.PreviewSize();
        var size = AiPreviewSize.Fit(pw, ph, Math.Max(preview.Width, preview.Height));
        return new WandInput(region, WandSteps.ToArray(), WandFeather, pw, ph, size, _main.ShownGeometry,
            NewestRow is { IsClick: true, IsSubtracted: false } added ? added.Step : null, SelectorFor(start, region, pw, ph));
    }

    /// <summary>The image a run starts from (before the last background step), as in Apply, its shown region and its size.</summary>
    /// <param name="wait">Wait while a computation holds the image; otherwise the answer is null then – a pointer move must
    /// not stop the window for as long as the colours are being computed.</param>
    /// <returns>null without an image.</returns>
    private (MagickImage Start, SourceRect Region, int Width, int Height)? StartNow(bool wait)
    {
        if (_main.CurrentImage is not { } current) return null;
        var start = _main.LastBackground()?.Base ?? current;
        int pw, ph;
        if (_wand is { } w && ReferenceEquals(w.Image, start)) (pw, ph) = (w.Width, w.Height);
        else
        {
            var held = false;
            try
            {
                if (wait) Monitor.Enter(start, ref held);
                else Monitor.TryEnter(start, ref held);
                if (!held) return null;
                (pw, ph) = ((int)start.Width, (int)start.Height);
            }
            finally
            {
                if (held) Monitor.Exit(start);
            }
        }
        return (start, ShownRegion(pw, ph), pw, ph);
    }

    /// <summary>Computes the selection and draws it over the whole pixel image at preview size, then with the geometry shown.</summary>
    /// <returns>The overlay, the selected share of the shown region, and whether the newest colour was added at a place that a
    /// subtracted one takes away – the click then seems to do nothing.</returns>
    private static (AiPreviewFrame Frame, double Share, bool Hidden) RenderWand(WandInput input, WandSelector selector)
    {
        var region = input.Region;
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
        return (frame, share, input.Added is { } added && !selector.IsSelected(input.Steps, added.X, added.Y));
    }
}
