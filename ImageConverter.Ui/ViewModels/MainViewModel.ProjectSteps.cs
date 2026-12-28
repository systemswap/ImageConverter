using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using ImageConverter.Core.Ai;
using ImageConverter.Core.Ai.Upscale;
using ImageConverter.Core.Imaging;
using ImageConverter.Projects;
using ImageMagick;

namespace ImageConverter.ViewModels;

// Project file, image steps that change the pixels (AI enhancement and faces, removal, background): saved as descriptions
// (StepSpec) and computed again when the image is needed. Once computed they are in the history like steps done in this
// session: eyes, Ctrl+Z and new attempts work on them.
public partial class MainViewModel
{
    /// <summary>
    /// Image steps of an imported project not computed yet, per image (oldest first). They are computed when the image is
    /// shown (<see cref="ComputeProjectStepsAsync()"/>); export and printing compute them themselves before then.
    /// </summary>
    private readonly Dictionary<string, IReadOnlyList<SavedStep>> _projectSteps = new(StringComparer.Ordinal);

    /// <summary>Images whose project steps failed or were cancelled; tried again only when the image is shown again.</summary>
    private readonly HashSet<string> _projectStepsDeclined = new(StringComparer.Ordinal);

    private CancellationTokenSource? _projectStepsCts;
    private bool _computingProjectSteps;

    /// <summary>While a project file is being opened: images shown meanwhile do not compute their steps yet.</summary>
    private bool _openingProject;

    // ------------------------------------------------------------ Computing one step

    /// <summary>Computes a described step on an image.</summary>
    /// <param name="spec">The step.</param>
    /// <param name="input">Image to compute from; not modified.</param>
    /// <param name="ct">Cancels the computation.</param>
    /// <returns>The result and, for AI with "Skin &amp; details", the result without them; owned by the caller.</returns>
    /// <exception cref="InvalidOperationException">A model is not installed.</exception>
    private (MagickImage Result, MagickImage? Plain) ComputeStep(StepSpec spec, MagickImage input, CancellationToken ct) => spec switch
    {
        AiStepSpec ai => Ai.Compute(ai, input, ct),
        RetouchStepSpec retouch => (Retouch.Compute(retouch, input, ct), null),
        BackgroundStepSpec background => (Background.Compute(background, input, ct), null),
        _ => throw new InvalidOperationException(spec.GetType().Name),
    };

    /// <summary>The step repeated on another image (an earlier step switched off).</summary>
    private StepReplay ReplayOf(StepSpec spec) =>
        spec is AiStepSpec ai ? Ai.ReplayOf(ai) : (input, _, ct) => ComputeStep(spec, input, ct).Result;

    /// <summary>The name of a model the step needs that is not installed; null if everything is there.</summary>
    private string? MissingModel(StepSpec spec) => spec switch
    {
        AiStepSpec ai => Ai.MissingModel(ai),
        RetouchStepSpec retouch => Retouch.MissingModel(retouch),
        BackgroundStepSpec background => Background.MissingModel(background),
        _ => null,
    };

    /// <summary>Whether the not yet computed steps of an image can be computed (all models installed).</summary>
    private bool ProjectStepsComputable(string path) =>
        _projectSteps.TryGetValue(path, out var steps) && steps.All(s => MissingModel(s.Spec) is null);

    // ------------------------------------------------------------ Saving

    /// <summary>
    /// The pixel steps of an image for the project file: steps of an imported project not computed yet first, then the
    /// chain of its history (<see cref="StepChain.Flatten"/>).
    /// </summary>
    /// <param name="path">Path of the image.</param>
    /// <param name="complete">false if a step of the history has no description; the chain of the history is left out then.</param>
    private List<SavedStep> SavedStepsOf(string path, out bool complete)
    {
        complete = true;
        var steps = _projectSteps.TryGetValue(path, out var waiting) ? waiting.ToList() : [];
        if (!_histories.ContainsKey(path)) return steps;
        var chain = StepChain.Flatten(LiveStepsOf(path).Select(s => (s.Step!.Kind, s.Step.Label, s.Step.Detail, s.Step.SkinDetail, s.Step.Spec)));
        if (chain is null) complete = false;
        else steps.AddRange(chain);
        return steps;
    }

    // ------------------------------------------------------------ Export and printing before the image was shown

    /// <summary>
    /// The pixel image with the project steps not computed yet: for export and printing of an image that was not shown
    /// since the project was opened. Kinds of step switched off in the "Edits" list are left out, as in the display.
    /// </summary>
    /// <param name="steps">The steps (read on the UI thread).</param>
    /// <param name="pixels">The pixel image to start from.</param>
    /// <param name="ownsPixels">Whether <paramref name="pixels"/> may be disposed once replaced.</param>
    /// <param name="hidden">What is switched off for the image (read on the UI thread).</param>
    /// <returns>The result, or <paramref name="pixels"/> if nothing was computed.</returns>
    private MagickImage WithProjectSteps(IReadOnlyList<SavedStep> steps, MagickImage pixels, bool ownsPixels, EditSteps hidden)
    {
        var skip = StepRows.Where(r => (hidden & r.Row) != 0).Select(r => r.Kind).ToHashSet();
        var plainAt = (hidden & EditSteps.SkinDetails) != 0 && !skip.Contains(ImageStepKind.Ai)
            ? steps.ToList().FindLastIndex(s => s.Kind == ImageStepKind.Ai)
            : -1;
        var (current, owned) = (pixels, ownsPixels);
        for (var i = 0; i < steps.Count; i++)
        {
            if (skip.Contains(steps[i].Kind)) continue;
            var spec = i == plainAt && steps[i].Spec is AiStepSpec ai ? ai.WithoutDetails() : steps[i].Spec;
            var (result, plain) = ComputeStep(spec, current, CancellationToken.None);
            plain?.Dispose();
            if (owned) current.Dispose();
            (current, owned) = (result, true);
        }
        return current;
    }

    // ------------------------------------------------------------ Into the history

    /// <summary>
    /// Computes the project steps of the images loaded by now, one image after another, the shown one first; afterwards
    /// they are in the history of the image. Runs as an image step (nothing else edits meanwhile) and can be cancelled.
    /// </summary>
    /// <returns>A task that completes when all waiting images are done.</returns>
    private async Task ComputeProjectStepsAsync()
    {
        if (_computingProjectSteps || _openingProject || IsEditing || _projectSteps.Count == 0) return;
        _computingProjectSteps = true;
        try
        {
            while (NextWaitingForSteps() is { } path)
                if (!await ComputeProjectStepsAsync(path)) break;
        }
        finally
        {
            _computingProjectSteps = false;
        }
    }

    /// <summary>
    /// The next loaded image whose project steps can be computed: still unedited (the steps start from the image file),
    /// all models there, not declined. The shown image first.
    /// </summary>
    private string? NextWaitingForSteps()
    {
        bool Waiting(string p) => !_projectStepsDeclined.Contains(p) && _histories.TryGetValue(p, out var h)
                                  && ReferenceEquals(h.Current, h.Original) && ImageStepsOf(p).Count == 0 && ProjectStepsComputable(p);
        if (CurrentPath is { } shown && Waiting(shown)) return shown;
        return _projectSteps.Keys.FirstOrDefault(Waiting);
    }

    /// <summary>Computes the project steps of one image and puts them into its history.</summary>
    /// <returns>false if cancelled (no further image is computed then).</returns>
    private async Task<bool> ComputeProjectStepsAsync(string path)
    {
        var h = _histories[path];
        var steps = _projectSteps[path];
        var name = Path.GetFileName(path);
        using var cts = new CancellationTokenSource();
        _projectStepsCts = cts;
        IsEditing = true;
        _editingHistory = h;   // stays alive while computing, even if another image is shown meanwhile (No. 85)
        ActivityCancel = CancelProjectStepsCommand;
        var results = new List<(MagickImage Input, MagickImage Result, MagickImage? Plain)>();
        try
        {
            var input = h.Original;
            for (var i = 0; i < steps.Count; i++)
            {
                ActivityText = steps.Count == 1
                    ? Tr.T("Projektdatei: KI-Schritt für „{0}“ wird gerechnet …", name)
                    : Tr.T("Projektdatei: KI-Schritt {1} von {2} für „{0}“ wird gerechnet …", name, i + 1, steps.Count);
                ActivityProgress = -1;
                var (spec, from) = (steps[i].Spec, input);
                var (result, plain) = await Task.Run(() => ComputeStep(spec, from, cts.Token));
                results.Add((input, result, plain));
                input = result;
            }

            // New images were opened meanwhile: the steps no longer belong anywhere
            if (!_histories.TryGetValue(path, out var still) || still != h || !_projectSteps.ContainsKey(path))
            {
                Release(results);
                return true;
            }

            // Below the steps done since the project was opened: they come before them, as in the session they were done in
            await StopPreviewAsync();
            var settings = path == CurrentPath || ApplyToAll ? CaptureSettings()
                : _fileSettings.TryGetValue(path, out var own) ? own : CaptureSettings();
            var newer = _undo.ToArray();   // newest first
            _undo.Clear();
            for (var i = 0; i < results.Count; i++)
            {
                var (from, _, plain) = results[i];
                var saved = steps[i];
                var baked = (saved.Spec as AiStepSpec)?.Baked;
                // Undo brings back the image before and, if the step had rendered the look in, the look
                var before = baked is { IsNone: false } look ? WithLook(settings, look) : settings;
                _undo.Push(new Snapshot(path, from, before, Step: new ImageStep(saved.Kind, saved.Label, saved.Detail, ReplayOf(saved.Spec), saved.SkinDetail)
                {
                    Plain = plain, Base = from, Baked = baked, Spec = saved.Spec,
                }));
            }
            for (var k = newer.Length - 1; k >= 0; k--) _undo.Push(newer[k]);
            h.Current = results[^1].Result;
            _projectSteps.Remove(path);
            if (h == _history) await ShowCurrentAsync();
            return true;
        }
        catch (OperationCanceledException)
        {
            Release(results);
            _projectStepsDeclined.Add(path);
            StatusMessage = Tr.T("KI-Schritte für „{0}“ abgebrochen – das Bild wird ohne sie gezeigt; beim nächsten Anzeigen werden sie wieder gerechnet.", name);
            return false;
        }
        catch (Exception e)
        {
            Release(results);
            _projectStepsDeclined.Add(path);
            ErrorMessage = Tr.T("KI-Schritte für „{0}“ ließen sich nicht rechnen: {1}", name, e.Message);
            return true;
        }
        finally
        {
            ActivityText = null;
            ActivityProgress = -1;
            ActivityCancel = null;
            _projectStepsCts = null;
            _editingHistory = null;
            foreach (var img in _disposeAfterEdit) img.Dispose();   // new images were opened meanwhile (No. 85)
            _disposeAfterEdit.Clear();
            IsEditing = false;
            NotifyUndoRedo();
            if (h != _history) await ReleaseIfUnusedAsync(path, h);
        }

        static void Release(List<(MagickImage Input, MagickImage Result, MagickImage? Plain)> computed)
        {
            foreach (var (_, result, plain) in computed)
            {
                result.Dispose();
                plain?.Dispose();
            }
        }
    }

    [RelayCommand]
    private void CancelProjectSteps() => _projectStepsCts?.Cancel();

    /// <summary>An image is shown: its project steps are computed (also if they were declined before).</summary>
    private void ProjectStepsOnShow(string path)
    {
        if (!_projectSteps.ContainsKey(path)) return;
        _projectStepsDeclined.Remove(path);
        _ = ComputeProjectStepsAsync();
    }

    /// <summary>An image step ended: images shown meanwhile compute their project steps now.</summary>
    private void ProjectStepsAfterEditing()
    {
        if (_projectSteps.Count > 0) Dispatcher.UIThread.Post(() => _ = ComputeProjectStepsAsync(), DispatcherPriority.Background);
    }

    // ------------------------------------------------------------ File format

    /// <summary>A step for the project file.</summary>
    internal static ProjectStep ToProject(SavedStep s) => s.Spec switch
    {
        AiStepSpec a => new ProjectStep
        {
            Kind = s.Kind, Model = a.ModelId, Label = s.Label, Detail = s.Detail, SkinDetail = s.SkinDetail,
            Blend = new ProjectBlend { Strength = a.Blend.Strength, Texture = a.Blend.Texture, Folds = a.Blend.Folds, Grain = a.Blend.Grain, GrainSize = a.Blend.GrainSize },
            Details = a.Details, Fidelity = a.Fidelity, Turns = a.Turns, Flip = a.Flip,
            Baked = a.Baked is { } look ? ToProject(look) : null, ShownWidth = a.ShownWidth,
            Geometry = a.Recipe.IsNone ? null : ToProject(a.Recipe), Stages = a.Stages,
        },
        RetouchStepSpec r => new ProjectStep
        {
            Kind = s.Kind, Model = r.ModelId, Label = s.Label, Detail = s.Detail, Strokes = r.Strokes.Select(ToProject).ToList(),
        },
        BackgroundStepSpec b => new ProjectStep
        {
            Kind = s.Kind, Model = b.ModelId, Label = s.Label, Detail = s.Detail, Strokes = b.Strokes.Select(ToProject).ToList(),
            Region = [b.Region.X, b.Region.Y, b.Region.Width, b.Region.Height], Mode = b.Mode, Blur = b.Blur,
            Wand = b.Wand is { Count: > 0 } wand ? ToProject(wand) : null,
            WandFeather = b.WandFeather,
            WandBefore = b.WandBefore is { Count: > 0 } before
                ? before.Select(p => new ProjectWandPass { Steps = ToProject(p.Steps), Feather = p.Feather }).ToList()
                : null,
        },
        _ => throw new ArgumentException(s.Spec.GetType().Name, nameof(s)),
    };

    private static List<ProjectWandStep> ToProject(IReadOnlyList<WandStep> steps) =>
        steps.Select(w => new ProjectWandStep
        {
            Op = w.Op, X = w.X, Y = w.Y, Tolerance = w.Tolerance.Colour, Lightness = w.Tolerance.Lightness, Contiguous = w.Contiguous, Sample = w.Sample,
        }).ToList();

    private static ProjectStroke ToProject(BrushStroke s) => new()
    {
        Points = ProjectFile.Pack(s.Points.SelectMany(p => new[] { (float)p.X, (float)p.Y }).ToArray()),
        Radius = s.Radius, Keep = s.Keep, Strength = s.Strength, Hardness = s.Hardness, Layer = s.Layer,
    };

    private static ProjectLook ToProject(Look l)
    {
        var a = l.Adjust;
        return new ProjectLook
        {
            Noise = l.Noise, ColorNoise = l.ColorNoise, SharpenAmount = l.SharpenAmount, SharpenRadius = l.SharpenRadius, TargetWidth = l.TargetWidth,
            Adjust = new ProjectAdjustments
            {
                Brightness = a.Brightness, Contrast = a.Contrast, Shadows = a.Shadows, Highlights = a.Highlights, Saturation = a.Saturation,
                Tint = a.Tint, Vibrance = a.Vibrance, TintHue = a.TintHue, Dehaze = a.Dehaze, MatchLuminance = a.MatchLuminance,
                Neutralize = a.Neutralize, Warmth = a.Warmth, DehazePasses = a.DehazePasses, DehazeClarity = a.DehazeClarity,
                DehazeContrast = a.DehazeContrast, DehazeVibrance = a.DehazeVibrance, DehazeSharpen = a.DehazeSharpen, DehazeEdge = a.DehazeEdge,
                DehazeBrightness = a.DehazeBrightness, DehazeDeband = a.DehazeDeband, DehazeCast = a.DehazeCast,
                WbNeutral = ToProject(a.WbNeutral), WbBlack = ToProject(a.WbBlack), WbWhite = ToProject(a.WbWhite),
                MatchLimit = a.MatchLimit, MatchTarget = a.MatchTarget, MatchGlobal = a.MatchGlobal,
                MaskAmount = a.MaskAmount, MaskEnd = a.MaskEnd, MaskCurve = a.MaskCurve,
            },
        };
    }

    /// <summary>Largest number of strokes per step and points per stroke read from a project file.</summary>
    private const int MaxStrokes = 100_000, MaxStrokePoints = 1_000_000;

    /// <summary>Largest number of magic-wand steps per selection, and of selections per background step, read from a project file.</summary>
    private const int MaxWandSteps = 10_000;

    /// <summary>Widest soft edge of a magic-wand selection read from a project file, in pixels.</summary>
    private const double MaxWandFeather = 1000;

    /// <summary>A step from the project file.</summary>
    /// <exception cref="ProjectFileException">Unknown kind, values missing or not finite.</exception>
    internal static SavedStep FromProject(ProjectStep p)
    {
        static ProjectFileException Damaged() => new(Tr.T("Die Projektdatei ist beschädigt: {0}", "steps"));
        static double V(double v) => double.IsFinite(v) ? v : throw Damaged();
        if (string.IsNullOrWhiteSpace(p.Model)) throw Damaged();
        StepSpec spec;
        switch (p.Kind)
        {
            case ImageStepKind.Ai:
            {
                var b = p.Blend ?? new ProjectBlend();
                var blend = new AiBlend(Math.Clamp(V(b.Strength), 0, 1), Math.Clamp(V(b.Texture), 0, 4), Math.Clamp(V(b.Folds), 0, 4),
                    Math.Clamp(V(b.Grain), 0, 4), Math.Clamp(V(b.GrainSize), 0.1, 10));
                spec = new AiStepSpec(p.Model, blend, p.Details, Math.Clamp(V(p.Fidelity), 0, 1), ((p.Turns % 4) + 4) % 4, p.Flip,
                    p.Baked is { } look ? FromProject(look) : null, Math.Max(1, p.ShownWidth), FromProject(p.Geometry), p.Stages & GeometryStages.All);
                break;
            }
            case ImageStepKind.Retouch:
                spec = new RetouchStepSpec(p.Model, Strokes(p.Strokes));
                break;
            case ImageStepKind.Background:
                if (p.Region is not [var x, var y, var w, var h] || w <= 0 || h <= 0 || !Enum.IsDefined(p.Mode)) throw Damaged();
                spec = new BackgroundStepSpec(p.Model, new SourceRect(x, y, w, h), Strokes(p.Strokes), p.Mode, Math.Clamp(V(p.Blur), 0, 1),
                    Wand(p.Wand), Feather(p.WandFeather), Passes(p.WandBefore));
                break;
            default:
                throw Damaged();
        }
        return new SavedStep(p.Kind, string.IsNullOrWhiteSpace(p.Label) ? p.Kind.ToString() : p.Label, p.Detail, p.SkinDetail, spec);

        static double Feather(double feather) => Math.Clamp(V(feather), 0, MaxWandFeather);

        static double Limit(double tolerance) => Math.Clamp(V(tolerance), 0, 100);

        static List<WandPass>? Passes(List<ProjectWandPass>? passes)
        {
            if (passes is null or { Count: 0 }) return null;
            if (passes.Count > MaxWandSteps) throw Damaged();
            // A selection without clicks selects nothing and is left out
            var kept = passes.Select(p => Wand(p.Steps) is { } steps ? new WandPass(steps, Feather(p.Feather)) : null).OfType<WandPass>().ToList();
            return kept.Count > 0 ? kept : null;
        }

        static List<WandStep>? Wand(List<ProjectWandStep>? steps)
        {
            if (steps is null or { Count: 0 }) return null;
            if (steps.Count > MaxWandSteps) throw Damaged();
            return steps.Select(s => Enum.IsDefined(s.Op)
                    ? new WandStep(s.Op, V(s.X), V(s.Y), new(Limit(s.Tolerance), s.Lightness is { } lightness ? Limit(lightness) : null), s.Contiguous,
                        s.Sample is 1 or 3 or 5 ? s.Sample : 1)
                    : throw Damaged())
                .ToList();
        }

        static List<BrushStroke> Strokes(List<ProjectStroke>? strokes)
        {
            if (strokes is null) return [];
            if (strokes.Count > MaxStrokes) throw Damaged();
            return strokes.Select(s =>
            {
                var values = ProjectFile.Unpack(s.Points);
                if (values.Length % 2 != 0 || values.Length / 2 > MaxStrokePoints || values.Any(v => !float.IsFinite(v))) throw Damaged();
                var points = Enumerable.Range(0, values.Length / 2).Select(i => ((double)values[2 * i], (double)values[2 * i + 1])).ToArray();
                return new BrushStroke(points, Math.Max(0.5, V(s.Radius)), s.Keep, Math.Clamp(V(s.Strength), 0, 1), Math.Clamp(V(s.Hardness), 0, 1),
                    Math.Clamp(s.Layer, 0, 1_000_000));
            }).ToList();
        }
    }

    private static Look FromProject(ProjectLook l)
    {
        static double V(double v) => double.IsFinite(v) ? v : throw new ProjectFileException(Tr.T("Die Projektdatei ist beschädigt: {0}", "look"));
        var a = l.Adjust;
        var adjust = new Adjustments(V(a.Brightness), V(a.Contrast), V(a.Shadows), V(a.Highlights), V(a.Saturation),
            Enum.IsDefined(a.Tint) ? a.Tint : Tint.None, V(a.Vibrance), V(a.TintHue), V(a.Dehaze), V(a.MatchLuminance), V(a.Neutralize), V(a.Warmth),
            Math.Clamp(a.DehazePasses, 1, 10), V(a.DehazeClarity), V(a.DehazeContrast), V(a.DehazeVibrance), V(a.DehazeSharpen), V(a.DehazeEdge),
            V(a.DehazeBrightness), V(a.DehazeDeband), V(a.DehazeCast), FromProject(a.WbNeutral), FromProject(a.WbBlack), FromProject(a.WbWhite),
            V(a.MatchLimit), V(a.MatchTarget), V(a.MatchGlobal), V(a.MaskAmount), V(a.MaskEnd), V(a.MaskCurve));
        return new Look(Math.Max(0, V(l.Noise)), adjust, Math.Max(0, V(l.SharpenAmount)), Math.Max(0, V(l.SharpenRadius)), Math.Max(1, l.TargetWidth),
            Math.Max(0, V(l.ColorNoise)));
    }
}
