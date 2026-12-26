using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageConverter.Core.Imaging;

namespace ImageConverter.ViewModels;

/// <summary>One of the nine anchor buttons of the canvas: an arrow away from the anchor, a dot on the anchor itself.</summary>
/// <param name="anchor">The anchor of this button.</param>
public sealed partial class CanvasAnchorChoice(CanvasAnchor anchor) : ObservableObject
{
    public CanvasAnchor Anchor { get; } = anchor;
    [ObservableProperty] public partial string Glyph { get; set; } = "";
    [ObservableProperty] public partial bool IsSelected { get; set; }

    /// <summary>Tooltip: where the image sits with this anchor.</summary>
    public string Tip => Anchor switch
    {
        CanvasAnchor.TopLeft => Tr.T("Bild oben links"),
        CanvasAnchor.Top => Tr.T("Bild oben in der Mitte"),
        CanvasAnchor.TopRight => Tr.T("Bild oben rechts"),
        CanvasAnchor.Left => Tr.T("Bild links in der Mitte"),
        CanvasAnchor.Center => Tr.T("Bild in der Mitte"),
        CanvasAnchor.Right => Tr.T("Bild rechts in der Mitte"),
        CanvasAnchor.BottomLeft => Tr.T("Bild unten links"),
        CanvasAnchor.Bottom => Tr.T("Bild unten in der Mitte"),
        _ => Tr.T("Bild unten rechts"),
    };
}

/// <summary>
/// Canvas: the finished image keeps its size and scaling, only the area around it changes – larger with a coloured or
/// transparent border, for example for another aspect ratio, or smaller, which crops. Applied after "Size", as the last
/// step before saving (see <see cref="Canvas"/>).
/// </summary>
public partial class MainViewModel
{
    internal const string CanvasOff = "Aus";
    internal const string CanvasFree = "Frei";
    internal const string CustomFillLabel = "Eigene Farbe";

    /// <summary>Off, a fixed size, or an aspect ratio (width:height) for the smallest canvas that holds the image.</summary>
    internal static readonly string[] CanvasRatioLabels = [CanvasOff, CanvasFree, "1:1", "4:5", "5:4", "3:2", "2:3", "4:3", "3:4", "16:9", "9:16"];

    /// <summary>Fill colours offered; the values are the German texts (keys), the colours follow from <see cref="FillOfLabel"/>.</summary>
    internal static readonly string[] CanvasFillLabels = ["Weiß", "Schwarz", "Grau", "Transparent", CustomFillLabel];

    public IReadOnlyList<string> CanvasRatios => CanvasRatioLabels;
    public IReadOnlyList<string> CanvasFills => CanvasFillLabels;

    /// <summary>Off, "Free" (fixed size) or an aspect ratio.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCanvas), nameof(CanvasSizeEditable))]
    public partial string SelectedCanvasRatio { get; set; } = CanvasOff;

    /// <summary>Canvas width in output pixels for "Free".</summary>
    [ObservableProperty] public partial int CanvasWidth { get; set; }

    /// <summary>Canvas height in output pixels for "Free".</summary>
    [ObservableProperty] public partial int CanvasHeight { get; set; }

    /// <summary>Where the image sits on the canvas before the shift.</summary>
    [ObservableProperty] public partial CanvasAnchor CanvasAnchor { get; set; } = CanvasAnchor.Center;

    /// <summary>Shift of the image to the right (negative: left), in output pixels.</summary>
    [ObservableProperty] public partial int CanvasOffsetX { get; set; }

    /// <summary>Shift of the image downwards (negative: up), in output pixels.</summary>
    [ObservableProperty] public partial int CanvasOffsetY { get; set; }

    /// <summary>Colour of the free area as stored: "transparent" or "#RRGGBB".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedCanvasFill), nameof(CanvasCustomColor), nameof(HasCustomFill))]
    public partial string CanvasColor { get; set; } = CanvasFill.White.ToString();

    public bool HasCanvas => SelectedCanvasRatio != CanvasOff;

    /// <summary>The size fields are entered by hand only for "Free"; with a ratio they show the computed size.</summary>
    public bool CanvasSizeEditable => SelectedCanvasRatio == CanvasFree;

    /// <summary>The nine anchor buttons, row by row.</summary>
    public IReadOnlyList<CanvasAnchorChoice> CanvasAnchors { get; } = Enum.GetValues<CanvasAnchor>()
        .Select(a => new CanvasAnchorChoice(a) { Glyph = AnchorGlyph(a, CanvasAnchor.Center), IsSelected = a == CanvasAnchor.Center }).ToList();

    [RelayCommand]
    private void SetCanvasAnchor(CanvasAnchor anchor) => CanvasAnchor = anchor;

    /// <summary>Puts the image back on its anchor.</summary>
    [RelayCommand]
    private void ResetCanvasOffset()
    {
        CanvasOffsetX = 0;
        CanvasOffsetY = 0;
    }

    // ------------------------------------------------------------ Fields

    /// <summary>Width field: entered for "Free", otherwise the canvas computed from the ratio.</summary>
    public decimal? CanvasWidthField
    {
        get => CurrentCanvas() is { } c ? c.SizeFor(EffectiveTarget().Width, EffectiveTarget().Height).Width : null;
        set
        {
            if (value is { } v && CanvasSizeEditable) CanvasWidth = (int)Math.Clamp(Math.Round(v), 1, MaxCanvasSide);
            OnPropertyChanged();
        }
    }

    /// <summary>Height field: entered for "Free", otherwise the canvas computed from the ratio.</summary>
    public decimal? CanvasHeightField
    {
        get => CurrentCanvas() is { } c ? c.SizeFor(EffectiveTarget().Width, EffectiveTarget().Height).Height : null;
        set
        {
            if (value is { } v && CanvasSizeEditable) CanvasHeight = (int)Math.Clamp(Math.Round(v), 1, MaxCanvasSide);
            OnPropertyChanged();
        }
    }

    public decimal CanvasOffsetXField
    {
        get => CanvasOffsetX;
        set => CanvasOffsetX = (int)Math.Clamp(Math.Round(value), -MaxCanvasSide, MaxCanvasSide);
    }

    public decimal CanvasOffsetYField
    {
        get => CanvasOffsetY;
        set => CanvasOffsetY = (int)Math.Clamp(Math.Round(value), -MaxCanvasSide, MaxCanvasSide);
    }

    /// <summary>Largest canvas side; the same limit as the export size.</summary>
    internal const int MaxCanvasSide = 100_000;

    /// <summary>Fill colour as a list entry: a preset, or "Own colour" for any other value.</summary>
    public string SelectedCanvasFill
    {
        get => CanvasFillLabels.FirstOrDefault(l => l != CustomFillLabel && FillOfLabel(l).ToString() == CanvasColor) ?? CustomFillLabel;
        set
        {
            if (value is null || value == SelectedCanvasFill) return;
            if (value == CustomFillLabel)
            {
                // keep the colour, only open the field; a transparent canvas starts from light grey
                if (CanvasColor == CanvasFill.Transparent.ToString()) CanvasColor = "#E0E0E0";
                else OnPropertyChanged(nameof(HasCustomFill));
                _customFillChosen = true;
            }
            else
            {
                _customFillChosen = false;
                CanvasColor = FillOfLabel(value).ToString();
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasCustomFill));
        }
    }

    private bool _customFillChosen;

    /// <summary>The colour field is shown for "Own colour" (also when a stored colour is no preset).</summary>
    public bool HasCustomFill => _customFillChosen || SelectedCanvasFill == CustomFillLabel;

    /// <summary>Own colour as "#RRGGBB"; invalid input is ignored until it is complete.</summary>
    public string CanvasCustomColor
    {
        get => CanvasColor == CanvasFill.Transparent.ToString() ? "" : CanvasColor;
        set
        {
            if (CanvasFill.TryParse(value, out var fill) && !fill.IsTransparent)
            {
                _customFillChosen = true;
                CanvasColor = fill.ToString();
            }
        }
    }

    internal static CanvasFill FillOfLabel(string label) => label switch
    {
        "Schwarz" => new CanvasFill(0, 0, 0),
        "Grau" => new CanvasFill(128, 128, 128),
        "Transparent" => CanvasFill.Transparent,
        _ => CanvasFill.White,
    };

    // ------------------------------------------------------------ Derived

    /// <summary>The canvas of the current settings, or null when it is off.</summary>
    internal CanvasSettings? CurrentCanvas() => CanvasOf(SelectedCanvasRatio, CanvasWidth, CanvasHeight, CanvasAnchor,
        CanvasOffsetX, CanvasOffsetY, CanvasColor);

    /// <summary>The canvas of a settings state, or null when it is off.</summary>
    internal static CanvasSettings? CanvasOf(SettingsState s) => CanvasOf(s.CanvasRatio, s.CanvasWidth, s.CanvasHeight, s.CanvasAnchor,
        s.CanvasOffsetX, s.CanvasOffsetY, s.CanvasColor);

    private static CanvasSettings? CanvasOf(string ratio, int width, int height, CanvasAnchor anchor, int dx, int dy, string colour)
    {
        if (ratio == CanvasOff || !CanvasRatioLabels.Contains(ratio)) return null;
        var r = ratio == CanvasFree ? 0 : RatioOf(ratio);
        if (r == 0 && (width <= 0 || height <= 0)) return null;
        return new CanvasSettings(r, width, height, anchor, dx, dy,
            CanvasFill.TryParse(colour, out var f) ? f : CanvasFill.White);
    }

    private static double RatioOf(string label)
    {
        var parts = label.Split(':');
        return parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var w)
               && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var h) && h > 0 ? w / h : 0;
    }

    /// <summary>Canvas placement for the export job of the current image (output size from "Size").</summary>
    private CanvasPlacement? CurrentCanvasPlacement()
    {
        var (w, h) = EffectiveTarget();
        return CurrentCanvas()?.PlaceFor(w, h) is { IsIdentity: false } p ? p : null;
    }

    /// <summary>Size of the file and a hint when the canvas crops or cannot be transparent.</summary>
    public string CanvasInfo
    {
        get
        {
            if (CurrentCanvas() is not { } c) return "";
            var (w, h) = EffectiveTarget();
            var p = c.PlaceFor(w, h);
            var (cw, ch, x, y) = p.PixelsFor(w, h);
            var text = Tr.T("Datei {0} × {1} px – das Bild selbst bleibt {2} × {3} px.", cw, ch, w, h);
            if (x < 0 || y < 0 || x + w > cw || y + h > ch) text += " " + Tr.T("Was über die Leinwand hinausragt, wird abgeschnitten.");
            if (c.Fill.IsTransparent && !ImageExporter.SupportsAlpha(CurrentFormat))
                text += " " + Tr.T("{0} kennt keine Transparenz – die freie Fläche wird weiß.", SelectedFormat);
            return text;
        }
    }

    /// <summary>
    /// The canvas in the preview, in pixels of the displayed image: around the frame if there is one, otherwise around the
    /// whole image. Null when off or while a geometry tool shows the image differently.
    /// </summary>
    public Rect? CanvasArea
    {
        get
        {
            if (CurrentCanvasPlacement() is not { } p || !FrameEditable || DocumentSize.Width <= 0 || _resultSize.Width <= 0) return null;
            var region = new Rect(0, 0, _resultSize.Width, _resultSize.Height);
            if (CurrentPath is { } path && _frames.TryGetValue(path, out var f))
            {
                var (fx, fy, fw, fh) = f.Pixels(_resultSize.Width, _resultSize.Height);
                region = new Rect(fx, fy, fw, fh);
            }
            // the displayed image may be shown in other pixels than the result
            var sx = DocumentSize.Width / (double)_resultSize.Width;
            var sy = DocumentSize.Height / (double)_resultSize.Height;
            return new Rect((region.X + p.X * region.Width) * sx, (region.Y + p.Y * region.Height) * sy,
                p.Width * region.Width * sx, p.Height * region.Height * sy);
        }
    }

    /// <summary>Colour of the canvas in the preview, as the file will have it; null = transparent (checkerboard).</summary>
    public Color? CanvasPreviewColor
    {
        get
        {
            if (!CanvasFill.TryParse(CanvasColor, out var f)) f = CanvasFill.White;
            if (f.IsTransparent) return ImageExporter.SupportsAlpha(CurrentFormat) ? null : Colors.White;
            return Color.FromRgb(f.R, f.G, f.B);
        }
    }

    // Properties the derived canvas values depend on, besides the canvas settings themselves
    private static readonly HashSet<string> CanvasDependencies =
    [
        nameof(TargetWidth), nameof(TargetHeight), nameof(SourceWidth), nameof(SourceHeight), nameof(HiddenSteps),
        nameof(CropSelection), nameof(HasFrame), nameof(DocumentSize), nameof(SelectedFormat),
        nameof(RotationTool), nameof(PerspectiveTool), nameof(DewarpTool),
        nameof(SelectedCanvasRatio), nameof(CanvasWidth), nameof(CanvasHeight), nameof(CanvasAnchor),
        nameof(CanvasOffsetX), nameof(CanvasOffsetY), nameof(CanvasColor),
    ];

    // The canvas settings themselves
    private static readonly HashSet<string> CanvasSettingNames =
    [
        nameof(SelectedCanvasRatio), nameof(CanvasWidth), nameof(CanvasHeight), nameof(CanvasAnchor),
        nameof(CanvasOffsetX), nameof(CanvasOffsetY), nameof(CanvasColor),
    ];

    private void NotifyCanvasDerived()
    {
        OnPropertyChanged(nameof(CanvasWidthField));
        OnPropertyChanged(nameof(CanvasHeightField));
        OnPropertyChanged(nameof(CanvasOffsetXField));
        OnPropertyChanged(nameof(CanvasOffsetYField));
        OnPropertyChanged(nameof(CanvasInfo));
        OnPropertyChanged(nameof(CanvasArea));
        OnPropertyChanged(nameof(CanvasPreviewColor));
        foreach (var choice in CanvasAnchors)
        {
            choice.IsSelected = choice.Anchor == CanvasAnchor;
            choice.Glyph = AnchorGlyph(choice.Anchor, CanvasAnchor);
        }
    }

    /// <summary>Dot on the anchor, otherwise an arrow pointing away from it: the direction the canvas grows to.</summary>
    internal static string AnchorGlyph(CanvasAnchor cell, CanvasAnchor anchor)
    {
        var dx = Math.Sign((int)cell % 3 - (int)anchor % 3);
        var dy = Math.Sign((int)cell / 3 - (int)anchor / 3);
        return (dx, dy) switch
        {
            (0, 0) => "●",
            (-1, -1) => "↖",
            (0, -1) => "↑",
            (1, -1) => "↗",
            (-1, 0) => "←",
            (1, 0) => "→",
            (-1, 1) => "↙",
            (0, 1) => "↓",
            _ => "↘",
        };
    }

    /// <summary>
    /// Switching on: "Free" starts from the current canvas (the computed one of a ratio, otherwise the image itself), so
    /// that nothing jumps until a field is changed.
    /// </summary>
    partial void OnSelectedCanvasRatioChanging(string oldValue, string newValue)
    {
        if (_suppressHistory > 0 || newValue != CanvasFree) return;
        var (w, h) = EffectiveTarget();
        var (cw, ch) = CurrentCanvas()?.SizeFor(w, h) ?? (w, h);
        CanvasWidth = cw;
        CanvasHeight = ch;
    }
}
