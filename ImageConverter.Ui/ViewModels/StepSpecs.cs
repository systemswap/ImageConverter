using System;
using System.Collections.Generic;
using System.Linq;
using ImageConverter.Core.Ai;
using ImageConverter.Core.Ai.Upscale;
using ImageConverter.Core.Imaging;

namespace ImageConverter.ViewModels;

/// <summary>
/// What an image step that changes the pixels computed, in a form that can be saved in a project file and computed again
/// on another session's image (<see cref="MainViewModel.ImageStep.Spec"/>).
/// </summary>
internal abstract record StepSpec;

/// <summary>AI enhancement or face restoration.</summary>
/// <param name="ModelId">Identifier of the model (<see cref="AiModelCatalog"/>).</param>
/// <param name="Blend">Strength, skin, folds and grain as they went into the image.</param>
/// <param name="Details">Whether the result has a "Skin &amp; details" part that can be switched off.</param>
/// <param name="Fidelity">Face models: fidelity, 0…1.</param>
/// <param name="Turns">Quarter turns the model got the image in (faces upright).</param>
/// <param name="Flip">Whether the model got the image flipped.</param>
/// <param name="Baked">Look rendered into the image before the model ("Erst Einstellungen"); null for none.</param>
/// <param name="ShownWidth">Width of the displayed image when the look was rendered in (sharpening radius).</param>
/// <param name="Recipe">Geometry the image was displayed with: only faces visible in it are restored.</param>
/// <param name="Stages">Geometry stages that were switched on.</param>
internal sealed record AiStepSpec(string ModelId, AiBlend Blend, bool Details, double Fidelity, int Turns, bool Flip,
    MainViewModel.Look? Baked, int ShownWidth, GeometryRecipe Recipe, GeometryStages Stages) : StepSpec
{
    /// <summary>The same step without "Skin &amp; details".</summary>
    public AiStepSpec WithoutDetails() => this with { Blend = Blend with { Texture = 0, Folds = 0, Grain = 0 }, Details = false };
}

/// <summary>Removal of marked spots.</summary>
/// <param name="ModelId">Identifier of the inpainting model.</param>
/// <param name="Strokes">The marking in pixels of the pixel image (before geometry).</param>
internal sealed record RetouchStepSpec(string ModelId, IReadOnlyList<BrushStroke> Strokes) : StepSpec;

/// <summary>Background removed or blurred.</summary>
/// <param name="ModelId">Identifier of the model the user chose (resolved again when computing).</param>
/// <param name="Region">Area of the pixel image the subject was detected in (the displayed part).</param>
/// <param name="Strokes">Corrections with the red and green brush, in pixels of the pixel image.</param>
/// <param name="Mode">Transparent or blurred.</param>
/// <param name="Blur">Strength of the blur, 0…1.</param>
/// <param name="Wand">Magic-wand steps, click positions in pixels of the pixel image; what they select is background.
/// null or empty for none.</param>
/// <param name="WandFeather">Width of the soft edge of the wand selection in pixels of the image; 0 = an edge as sharp as the
/// photo (<see cref="ImageConverter.Core.Imaging.MagicWand.Matte"/>); narrower than one pixel of the working grid counts as one.</param>
/// <param name="WandBefore">Selections removed earlier in this step, oldest first, each with its own soft edge; they stay
/// background next to <see cref="Wand"/>. null or empty for none.</param>
/// <remarks><see cref="ModelId"/> is <see cref="ImageConverter.Ai.BackgroundViewModel.WandOnlyId"/> when no model ran and
/// only the wand said what is background.</remarks>
internal sealed record BackgroundStepSpec(string ModelId, SourceRect Region, IReadOnlyList<BrushStroke> Strokes,
    BackgroundMode Mode, double Blur, IReadOnlyList<WandStep>? Wand = null, double WandFeather = 0,
    IReadOnlyList<WandPass>? WandBefore = null) : StepSpec
{
    /// <summary>All selections the step turns into background, oldest first: <see cref="WandBefore"/>, then <see cref="Wand"/>.</summary>
    public IReadOnlyList<WandPass> WandPasses
    {
        get
        {
            var passes = new List<WandPass>(WandBefore ?? []);
            if (Wand is { Count: > 0 } wand) passes.Add(new WandPass(wand, WandFeather));
            return passes;
        }
    }
}

/// <summary>One magic-wand selection of a background step: its clicks and the soft edge it was removed with.</summary>
/// <param name="Steps">Clicks and "invert", oldest first, click positions in pixels of the pixel image.</param>
/// <param name="Feather">Width of the soft edge in pixels of the image (as <see cref="BackgroundStepSpec.WandFeather"/>).</param>
internal sealed record WandPass(IReadOnlyList<WandStep> Steps, double Feather);

/// <summary>"Apply selection" on the pixel image: the image steps switched off at that time were taken out.</summary>
/// <param name="Skip">Kinds of step taken out (AI, removal, background).</param>
/// <param name="Plain">The last AI step stayed without "Skin &amp; details".</param>
internal sealed record AppliedStepSpec(IReadOnlyList<ImageStepKind> Skip, bool Plain) : StepSpec;

/// <summary>A step of a project file: its entry in the "Edits" list and what it computes.</summary>
/// <param name="Kind">Kind of step (AI, removal, background).</param>
/// <param name="Label">Name in the "Edits" list.</param>
/// <param name="Detail">Short info for the list; null for none.</param>
/// <param name="SkinDetail">AI with "Skin &amp; details": short info on it; null for none.</param>
/// <param name="Spec">What it computes.</param>
internal sealed record SavedStep(ImageStepKind Kind, string Label, string? Detail, string? SkinDetail, StepSpec Spec);

/// <summary>Turns the image steps of an image into a chain that can be computed again from the original.</summary>
internal static class StepChain
{
    /// <summary>
    /// The steps that are still part of the image. A step computed from an earlier image (a new attempt, also after later
    /// steps) replaces everything computed from that image on, including the attempt before it.
    /// </summary>
    /// <param name="steps">All image steps, oldest first: the image before the step in the history, the image it was computed
    /// from (null: the one before it) and the number of steps before it that it no longer contains.</param>
    /// <returns>Indexes of the steps the image still contains, oldest first.</returns>
    /// <remarks>
    /// Counting only the steps after it left the attempt before it in, and repeating the chain then put AI on AI (No. 102).
    /// The attempt before is found by the image it was computed <i>from</i>: from the third attempt on, the image before it
    /// in the history is the result of the first one, and a comparison with that image alone left the second attempt in – a
    /// project file then computed the background twice (No. 138).
    /// </remarks>
    public static List<int> Live(IReadOnlyList<(object? Image, object? Base, int Discards)> steps)
    {
        var live = new List<int>();
        for (var i = 0; i < steps.Count; i++)
        {
            var (image, start, discards) = steps[i];
            var from = start is not null && !ReferenceEquals(start, image)
                ? live.FindLastIndex(k => ReferenceEquals(steps[k].Image, start) || ReferenceEquals(steps[k].Base, start))
                : -1;
            if (from < 0) from = live.Count - Math.Min(discards, live.Count);
            live.RemoveRange(from, live.Count - from);
            live.Add(i);
        }
        return live;
    }

    /// <summary>
    /// The steps that, computed one after another from the original, give the current pixel image: "Apply selection" is
    /// resolved (the kinds it took out are dropped since the previous one, the last AI may stay without "Skin &amp;
    /// details"), just as the image was computed then.
    /// </summary>
    /// <param name="live">The steps the image still contains, oldest first (each one computed from the result of the one before).</param>
    /// <returns>The chain; null if a step has no description (it cannot be saved).</returns>
    public static List<SavedStep>? Flatten(IEnumerable<(ImageStepKind Kind, string Label, string? Detail, string? SkinDetail, StepSpec? Spec)> live)
    {
        var chain = new List<SavedStep>();
        var since = 0;   // steps before an "Apply selection" are part of the image for good
        foreach (var (kind, label, detail, skin, spec) in live)
        {
            switch (spec)
            {
                case null:
                    return null;
                case AppliedStepSpec applied:
                {
                    var tail = chain.Skip(since).ToList();
                    chain.RemoveRange(since, chain.Count - since);
                    var plainAt = applied.Plain && !applied.Skip.Contains(ImageStepKind.Ai) ? tail.FindLastIndex(t => t.Kind == ImageStepKind.Ai) : -1;
                    for (var i = 0; i < tail.Count; i++)
                    {
                        if (applied.Skip.Contains(tail[i].Kind)) continue;
                        chain.Add(i == plainAt && tail[i].Spec is AiStepSpec ai
                            ? tail[i] with { Spec = ai.WithoutDetails(), SkinDetail = null }
                            : tail[i]);
                    }
                    since = chain.Count;
                    break;
                }
                default:
                    chain.Add(new SavedStep(kind, label, detail, skin, spec));
                    break;
            }
        }
        return chain;
    }
}
