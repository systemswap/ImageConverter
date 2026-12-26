using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using ImageConverter.Core.Imaging;
using ImageConverter.Models;
using ImageConverter.Projects;
using ImageMagick;

namespace ImageConverter.ViewModels;

// Project file: saves the open images with their settings, geometry and frames, and opens them again with them.
public partial class MainViewModel
{
    /// <summary>
    /// Geometry from an imported project for images not loaded yet; it goes into the image's history when the image is
    /// shown, and export and printing apply it before then.
    /// </summary>
    private readonly Dictionary<string, GeometryRecipe> _projectRecipes = new(StringComparer.Ordinal);

    /// <summary>Set by the view: asks where to save the project file (suggested name); null = cancelled.</summary>
    public Func<string, Task<string?>>? PickProjectSave { get; set; }

    /// <summary>Set by the view: asks for the project file to import; null = cancelled.</summary>
    public Func<Task<string?>>? PickProjectOpen { get; set; }

    private bool CanSaveProject => HasImage && !IsExporting && !IsEditing && !IsUpscaling;

    /// <summary>Saves the open images (or only the one shown) with their settings into a project file.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveProject))]
    private async Task SaveProject()
    {
        CommitPendingSettings();
        if (!ApplyToAll && CurrentPath is { } current) _fileSettings[current] = CaptureSettings();
        var files = OpenFiles;
        if (files.Count == 0 || CurrentPath is not { } shown) return;

        var paths = files;
        if (files.Count > 1 && ChoiceRequested is { } ask)
        {
            var answer = await ask(new ChoiceRequest(Tr.T("Projektdatei speichern"),
                Tr.T("Welche Bilder sollen mit ihren Einstellungen in die Projektdatei?"),
                [Tr.T("Alle geöffneten Bilder ({0})", files.Count), Tr.T("Nur das angezeigte Bild"), Tr.T("Abbrechen")]));
            if (answer is < 0 or 2) return;
            if (answer == 1) paths = [shown];
        }

        var suggested = (Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(shown))) is { Length: > 0 } folder ? folder : "Projekt")
                        + ProjectFile.Extension;
        if (PickProjectSave is not { } pick || await pick(suggested) is not { } target) return;

        try
        {
            var document = BuildProject(paths, target, out var incomplete);
            await Task.Run(() => ProjectFile.Write(target, document));
            ErrorMessage = null;
            StatusMessage = Tr.T("Projektdatei gespeichert: {0}", Path.GetFileName(target)) + incomplete switch
            {
                0 => "",
                1 => "  ·  " + Tr.T("Bei 1 Bild ließen sich die KI-Schritte nicht speichern."),
                _ => "  ·  " + Tr.T("Bei {0} Bildern ließen sich die KI-Schritte nicht speichern.", incomplete),
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorMessage = Tr.T("Projektdatei ließ sich nicht speichern: {0}", e.Message);
        }
    }

    /// <summary>Opens the images of a project file with their settings; they replace the open images.</summary>
    [RelayCommand]
    private async Task ImportProject()
    {
        if (PickProjectOpen is not { } pick || await pick() is not { } file) return;
        ProjectDocument document;
        try
        {
            document = await Task.Run(() => ProjectFile.Read(file));
        }
        catch (ProjectFileException e)
        {
            ErrorMessage = e.Message;
            return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorMessage = Tr.T("Projektdatei ließ sich nicht lesen: {0}", e.Message);
            return;
        }
        await LoadProjectAsync(document, file);
    }

    // ------------------------------------------------------------ Saving

    /// <summary>The project contents for the given images.</summary>
    /// <param name="paths">Images to save, in their order.</param>
    /// <param name="target">Path of the project file (for the relative paths).</param>
    /// <param name="incomplete">Number of images whose AI steps could not be described (saved without them).</param>
    internal ProjectDocument BuildProject(IReadOnlyList<string> paths, string target, out int incomplete)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(target)) ?? "";
        var missing = 0;
        var images = paths.Select(path =>
        {
            var steps = SavedStepsOf(path, out var complete);
            if (!complete) missing++;
            var settings = path == CurrentPath ? CaptureSettings()
                : !ApplyToAll && _fileSettings.TryGetValue(path, out var own) ? own
                : !ApplyToAll && _individualTemplate is { } template ? template
                : CaptureSettings();
            var recipe = _histories.TryGetValue(path, out var h) ? h.Recipe
                : _projectRecipes.TryGetValue(path, out var pending) ? pending : GeometryRecipe.None;
            var full = Path.GetFullPath(path);
            var relative = Path.GetRelativePath(folder, full);
            return new ProjectImage
            {
                Path = full,
                RelativePath = Path.IsPathRooted(relative) ? null : relative,
                Settings = ToProject(settings),
                Frame = _frames.TryGetValue(path, out var f) ? new ProjectFrame { X = f.X, Y = f.Y, W = f.W, H = f.H, Radius = f.Radius } : null,
                Geometry = recipe.IsNone ? null : ToProject(recipe),
                Steps = steps.Count == 0 ? null : steps.Select(ToProject).ToList(),
            };
        }).ToList();
        incomplete = missing;
        return new ProjectDocument
        {
            SameSettingsForAll = ApplyToAll,
            Current = Math.Max(0, paths.ToList().IndexOf(CurrentPath ?? "")),
            Images = images,
        };
    }

    internal static ProjectSettings ToProject(SettingsState s) => new()
    {
        Format = s.SelectedFormat, Quality = s.Quality, Lossless = s.Lossless, HighBitDepth = s.HighBitDepth,
        Metadata = s.SelectedMetadataMode, Colour = s.SelectedColorMode, OutputFolder = s.OutputFolder, NamePattern = s.NamePattern,
        SizeUnit = s.SelectedSizeUnit, KeepAspectRatio = s.KeepAspectRatio, WidthIsLeading = s.WidthIsLeading,
        SourceWidth = s.SourceWidth, SourceHeight = s.SourceHeight, TargetWidth = s.TargetWidth, TargetHeight = s.TargetHeight,
        PrintWidthIn = s.PrintWidthIn, PrintHeightIn = s.PrintHeightIn, RatioWidth = s.Calc.SourceWidth, RatioHeight = s.Calc.SourceHeight,
        Filter = s.SelectedFilter.Name, GammaCorrect = s.GammaCorrect, Dpi = s.Dpi,
        Upscaler = s.Upscaler, UpscaleFidelity = s.UpscaleFidelity, UpscaleDetails = s.UpscaleDetails, UpscaleTwice = s.UpscaleTwice,
        AspectPreset = s.SelectedAspectPreset, FrameRatio = s.FrameRatio,
        SharpenAmount = s.SharpenAmount, SharpenRadius = s.SharpenRadius, NoiseReduction = s.NoiseReduction, ColorNoiseReduction = s.ColorNoiseReduction,
        Dehaze = s.Dehaze, DehazePasses = s.DehazePasses, DehazeClarity = s.DehazeClarity, DehazeContrast = s.DehazeContrast,
        DehazeVibrance = s.DehazeVibrance, DehazeSharpen = s.DehazeSharpen, DehazeEdge = s.DehazeEdge, DehazeBrightness = s.DehazeBrightness,
        DehazeDeband = s.DehazeDeband, DehazeCast = s.DehazeCast,
        WbNeutral = ToProject(s.WbNeutral), WbBlack = ToProject(s.WbBlack), WbWhite = ToProject(s.WbWhite),
        MatchGlobal = s.MatchGlobal, MatchLuminance = s.MatchLuminance, MatchTarget = s.MatchTarget, MatchLimit = s.MatchLimit,
        Neutralize = s.Neutralize, Warmth = s.Warmth, MaskAmount = s.MaskAmount, MaskEnd = s.MaskEnd, MaskCurve = s.MaskCurve,
        Brightness = s.Brightness, Contrast = s.Contrast, Shadows = s.Shadows, Highlights = s.Highlights,
        Vibrance = s.Vibrance, Saturation = s.Saturation, Tint = s.SelectedTint, TintHue = s.TintHue,
        GrainAmount = s.GrainAmount, GrainSize = s.GrainSize, GrainRoughness = s.GrainRoughness, GrainColor = s.GrainColor,
        GrainHardness = s.GrainHardness, Hidden = s.Hidden,
        Canvas = s.CanvasRatio == CanvasOff ? null : new ProjectCanvas
        {
            Ratio = s.CanvasRatio, Width = s.CanvasWidth, Height = s.CanvasHeight, Anchor = s.CanvasAnchor,
            OffsetX = s.CanvasOffsetX, OffsetY = s.CanvasOffsetY, Color = s.CanvasColor,
        },
    };

    private static ProjectWhiteBalance? ToProject(WbSample? w) => w is { } v ? new ProjectWhiteBalance { R = v.R, G = v.G, B = v.B, Count = v.Count } : null;

    internal static ProjectGeometry ToProject(GeometryRecipe r) => new()
    {
        Quad = r.Quad is { } q ? [q.X0, q.Y0, q.X1, q.Y1, q.X2, q.Y2, q.X3, q.Y3] : null,
        Angle = r.Angle,
        Crop = r.Crop is { } c ? [c.X, c.Y, c.Width, c.Height] : null,
        CornerRadius = r.CornerRadius,
        Turns = r.Turns,
        Flip = r.Flip,
        Dewarp = r.Dewarp is { } d ? new ProjectDewarp
        {
            Lines = d.Lines.Select(l => new ProjectWarpLine { Kind = l.Kind, Points = l.Points.Select(p => new[] { p.X, p.Y }).ToList() }).ToList(),
            Focal35 = d.Focal35,
            GridOnly = d.GridOnly,
            Grid = d.Grid is { } g ? new ProjectGrid
            {
                Nx = g.Nx, Ny = g.Ny, Sx = ProjectFile.Pack(g.Sx), Sy = ProjectFile.Pack(g.Sy), RelWidth = g.RelWidth, RelHeight = g.RelHeight,
                PageAspect = g.PageAspect, Din = g.Din,
                Shading = g.Shading is { } sh ? new ProjectShading
                {
                    Width = sh.Width, Height = sh.Height, Rgb = ProjectFile.Pack(sh.Rgb), Strength = sh.Strength, On = sh.On,
                } : null,
            } : null,
        } : null,
    };

    // ------------------------------------------------------------ Reading

    /// <summary>A settings state from a project entry, starting from the state after program start for anything missing.</summary>
    internal SettingsState FromProject(ProjectSettings p)
    {
        static double F(double v, double fallback) => double.IsFinite(v) ? v : fallback;
        var s = _startSettings;
        int sw = Math.Max(1, p.SourceWidth), sh = Math.Max(1, p.SourceHeight);
        return s with
        {
            SelectedFormat = FormatByLabel.ContainsKey(p.Format) ? p.Format : s.SelectedFormat,
            Quality = Math.Clamp(F(p.Quality, s.Quality), 1, 100),
            Lossless = p.Lossless,
            HighBitDepth = p.HighBitDepth,
            SelectedMetadataMode = MetadataByLabel.ContainsKey(p.Metadata) ? p.Metadata : s.SelectedMetadataMode,
            SelectedColorMode = ColorByLabel.ContainsKey(p.Colour) ? p.Colour : s.SelectedColorMode,
            OutputFolder = p.OutputFolder ?? "",
            NamePattern = string.IsNullOrWhiteSpace(p.NamePattern) ? s.NamePattern : p.NamePattern,
            SelectedSizeUnit = p.SizeUnit is "mm" ? "mm" : "Pixel",
            KeepAspectRatio = p.KeepAspectRatio,
            WidthIsLeading = p.WidthIsLeading,
            SourceWidth = sw,
            SourceHeight = sh,
            TargetWidth = Math.Max(1, p.TargetWidth),
            TargetHeight = Math.Max(1, p.TargetHeight),
            PrintWidthIn = F(p.PrintWidthIn, sw / 72.0),
            PrintHeightIn = F(p.PrintHeightIn, sh / 72.0),
            Calc = new ResizeCalculator(p.RatioWidth > 0 ? p.RatioWidth : sw, p.RatioHeight > 0 ? p.RatioHeight : sh),
            SelectedFilter = FilterOption.All.FirstOrDefault(f => f.Name == p.Filter) ?? FilterOption.Lanczos,
            GammaCorrect = p.GammaCorrect,
            Dpi = Math.Clamp(p.Dpi, 1, 2400),
            Upscaler = Enum.IsDefined(p.Upscaler) ? p.Upscaler : s.Upscaler,
            UpscaleFidelity = F(p.UpscaleFidelity, 1),
            UpscaleDetails = F(p.UpscaleDetails, 1),
            UpscaleTwice = p.UpscaleTwice,
            SelectedAspectPreset = AspectPresets.Contains(p.AspectPreset) ? p.AspectPreset : "Frei",
            FrameRatio = F(p.FrameRatio, 0),
            CropSelection = null,   // the frame is restored separately (relative to the finished image)
            CornerRadius = 0,
            RotationAngle = 0,
            SharpenAmount = F(p.SharpenAmount, 0), SharpenRadius = F(p.SharpenRadius, s.SharpenRadius),
            NoiseReduction = F(p.NoiseReduction, 0), ColorNoiseReduction = F(p.ColorNoiseReduction, 0),
            Dehaze = F(p.Dehaze, 0), DehazePasses = F(p.DehazePasses, s.DehazePasses), DehazeClarity = F(p.DehazeClarity, s.DehazeClarity),
            DehazeContrast = F(p.DehazeContrast, s.DehazeContrast), DehazeVibrance = F(p.DehazeVibrance, s.DehazeVibrance),
            DehazeSharpen = F(p.DehazeSharpen, s.DehazeSharpen), DehazeEdge = F(p.DehazeEdge, 0), DehazeBrightness = F(p.DehazeBrightness, s.DehazeBrightness),
            DehazeDeband = F(p.DehazeDeband, s.DehazeDeband), DehazeCast = F(p.DehazeCast, s.DehazeCast),
            WbNeutral = FromProject(p.WbNeutral), WbBlack = FromProject(p.WbBlack), WbWhite = FromProject(p.WbWhite),
            MatchGlobal = F(p.MatchGlobal, 0), MatchLuminance = F(p.MatchLuminance, 0), MatchTarget = F(p.MatchTarget, 0),
            MatchLimit = F(p.MatchLimit, 100), Neutralize = F(p.Neutralize, 0), Warmth = F(p.Warmth, 0),
            MaskAmount = F(p.MaskAmount, 0), MaskEnd = F(p.MaskEnd, 75), MaskCurve = F(p.MaskCurve, 30),
            Brightness = F(p.Brightness, 0), Contrast = F(p.Contrast, 0), Shadows = F(p.Shadows, 0), Highlights = F(p.Highlights, 0),
            Vibrance = F(p.Vibrance, 0), Saturation = F(p.Saturation, 0),
            SelectedTint = Tints.Contains(p.Tint) ? p.Tint : s.SelectedTint, TintHue = F(p.TintHue, s.TintHue),
            GrainAmount = F(p.GrainAmount, 0), GrainSize = F(p.GrainSize, 40), GrainRoughness = F(p.GrainRoughness, 30),
            GrainColor = F(p.GrainColor, 0), GrainHardness = F(p.GrainHardness, 0),
            Hidden = p.Hidden,
            CanvasRatio = p.Canvas is { } pc && CanvasRatioLabels.Contains(pc.Ratio) && pc.Ratio != CanvasOff ? pc.Ratio : CanvasOff,
            CanvasWidth = Math.Clamp(p.Canvas?.Width ?? 0, 0, MaxCanvasSide),
            CanvasHeight = Math.Clamp(p.Canvas?.Height ?? 0, 0, MaxCanvasSide),
            CanvasAnchor = p.Canvas is { } a && Enum.IsDefined(a.Anchor) ? a.Anchor : CanvasAnchor.Center,
            CanvasOffsetX = Math.Clamp(p.Canvas?.OffsetX ?? 0, -MaxCanvasSide, MaxCanvasSide),
            CanvasOffsetY = Math.Clamp(p.Canvas?.OffsetY ?? 0, -MaxCanvasSide, MaxCanvasSide),
            CanvasColor = CanvasFill.TryParse(p.Canvas?.Color, out var colour) ? colour.ToString() : CanvasFill.White.ToString(),
        };
    }

    private static WbSample? FromProject(ProjectWhiteBalance? w) =>
        w is { } v && double.IsFinite(v.R) && double.IsFinite(v.G) && double.IsFinite(v.B) ? new WbSample(v.R, v.G, v.B, Math.Max(1, v.Count)) : null;

    /// <summary>A recipe from a project entry.</summary>
    /// <exception cref="ProjectFileException">Values missing or not finite.</exception>
    internal static GeometryRecipe FromProject(ProjectGeometry? g)
    {
        if (g is null) return GeometryRecipe.None;
        static double V(double v) => double.IsFinite(v) ? v : throw new ProjectFileException(Tr.T("Die Projektdatei ist beschädigt: {0}", "geometry"));
        var quad = g.Quad is { Length: 8 } q ? new RelQuad(V(q[0]), V(q[1]), V(q[2]), V(q[3]), V(q[4]), V(q[5]), V(q[6]), V(q[7])) : (RelQuad?)null;
        var crop = g.Crop is { Length: 4 } c ? new RelRect(V(c[0]), V(c[1]), V(c[2]), V(c[3])) : (RelRect?)null;
        DewarpSpec? dewarp = null;
        if (g.Dewarp is { } d)
        {
            var lines = d.Lines.Select(l => new WarpLine(l.Kind, l.Points.Where(p => p.Length == 2).Select(p => (V(p[0]), V(p[1]))).ToArray())).ToList();
            DewarpGrid? grid = null;
            if (d.Grid is { } pg && pg.Nx is > 1 and <= 4096 && pg.Ny is > 1 and <= 4096)
            {
                DewarpShading? shading = null;
                if (pg.Shading is { } ps && ps.Width is > 0 and <= 8192 && ps.Height is > 0 and <= 8192)
                    shading = new DewarpShading(ps.Width, ps.Height, ProjectFile.Unpack(ps.Rgb, ps.Width * ps.Height * 3), V(ps.Strength), ps.On);
                grid = new DewarpGrid(pg.Nx, pg.Ny, ProjectFile.Unpack(pg.Sx, pg.Nx * pg.Ny), ProjectFile.Unpack(pg.Sy, pg.Nx * pg.Ny),
                    V(pg.RelWidth), V(pg.RelHeight), pg.PageAspect is { } a ? V(a) : null, pg.Din, shading);
            }
            dewarp = new DewarpSpec(lines, V(d.Focal35), d.GridOnly, grid);
        }
        return new GeometryRecipe(quad, V(g.Angle), crop, V(g.CornerRadius), g.Turns, g.Flip, dewarp);
    }

    /// <summary>
    /// Opens the images of a project with their settings, geometry and frames; they replace the open images. Images not
    /// found are reported.
    /// </summary>
    /// <param name="document">Contents of the project file.</param>
    /// <param name="file">Path of the project file (for the relative paths).</param>
    internal async Task LoadProjectAsync(ProjectDocument document, string file)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(file)) ?? "";
        var found = new List<(string Path, ProjectImage Image)>();
        var missing = new List<string>();
        foreach (var image in document.Images)
        {
            if (ProjectFile.Resolve(image, folder) is { } path && !found.Any(f => f.Path == path)) found.Add((path, image));
            else missing.Add(Path.GetFileName(image.RelativePath ?? image.Path));
        }
        if (found.Count == 0)
        {
            ErrorMessage = Tr.T("Keines der Bilder aus der Projektdatei wurde gefunden.");
            return;
        }

        SettingsState[] states;
        GeometryRecipe[] recipes;
        List<SavedStep>[] steps;
        try
        {
            states = found.Select(f => FromProject(f.Image.Settings)).ToArray();
            recipes = found.Select(f => FromProject(f.Image.Geometry)).ToArray();
            steps = found.Select(f => (f.Image.Steps ?? []).Select(FromProject).ToList()).ToArray();
        }
        catch (ProjectFileException e)
        {
            ErrorMessage = e.Message;
            return;
        }

        _openingProject = true;   // the images shown while opening compute their AI steps only at the end
        try
        {
            await OpenAsync(found.Select(f => f.Path), withFolder: false);
            if (_files.Count == 0) return;

            // Project data onto the opened images; no undo steps for it
            using (SuppressHistory()) ApplyToAll = document.SameSettingsForAll;
            _fileSettings.Clear();
            _frames.Clear();
            _projectRecipes.Clear();
            _projectSteps.Clear();
            _projectStepsDeclined.Clear();
            for (var i = 0; i < found.Count; i++)
            {
                var path = found[i].Path;
                if (found[i].Image.Frame is { } f && f.W > 0 && f.H > 0)
                    _frames[path] = new ImageFrame(Math.Clamp(f.X, 0, 1), Math.Clamp(f.Y, 0, 1), Math.Clamp(f.W, 0, 1), Math.Clamp(f.H, 0, 1), Math.Max(0, f.Radius));
                if (!recipes[i].IsNone)
                {
                    if (_histories.TryGetValue(path, out var h)) h.Recipe = recipes[i];
                    else _projectRecipes[path] = recipes[i];
                }
                if (steps[i].Count > 0) _projectSteps[path] = steps[i];
                if (!document.SameSettingsForAll) _fileSettings[path] = states[i];
            }

            var current = Math.Clamp(found.FindIndex(f => ReferenceEquals(f.Image, document.Images.ElementAtOrDefault(document.Current))), 0, found.Count - 1);
            if (!document.SameSettingsForAll) _individualTemplate = states[current];

            // Show the image of the project afresh: the image opened first does not keep its start state
            _fileIndex = -1;
            _history = null;
            await ShowFileAsync(_files.IndexOf(found[current].Path));
            if (document.SameSettingsForAll) ApplySettings(WithStoredFrame(states[current]));

            _undo.Clear();
            _redo.Clear();
            ResetHistoryBaseline();
            NotifyUndoRedo();
            RequestEditRows();
            RequestEstimate();
        }
        finally
        {
            _openingProject = false;
        }

        var models = _projectSteps.Values.SelectMany(s => s).Select(s => MissingModel(s.Spec)).OfType<string>().Distinct().ToList();
        StatusMessage = Tr.T("Projektdatei geöffnet: {0}", Path.GetFileName(file))
                        + (_projectSteps.Count > 0 ? "  ·  " + Tr.T("KI-Schritte werden neu gerechnet, sobald ein Bild angezeigt wird.") : "");
        var problems = new List<string>();
        if (missing.Count > 0) problems.Add(Tr.T("Nicht gefunden: {0}", string.Join(", ", missing.Take(5)) + (missing.Count > 5 ? " …" : "")));
        if (models.Count > 0)
            problems.Add(Tr.T("Für die KI-Schritte fehlen Modelle: {0} – bitte in den Einstellungen herunterladen. Bis dahin zeigt und exportiert das Programm die Bilder ohne diese Schritte.",
                string.Join(", ", models)));
        ErrorMessage = problems.Count == 0 ? null : string.Join("  ·  ", problems);
        await ComputeProjectStepsAsync();
    }
}
