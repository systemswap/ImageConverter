using ImageConverter.Ai;
using ImageConverter.Core.Ai;
using ImageConverter.Core.Ai.Upscale;
using ImageConverter.Core.Imaging;
using ImageConverter.Projects;
using ImageConverter.ViewModels;

namespace ImageConverter.Tests;

/// <summary>
/// Project file, image steps that change the pixels (AI, removal, background): their descriptions survive saving and
/// reading, and the chain resolves "Apply selection" the way the image was computed.
/// </summary>
public class ProjectStepsTests
{
    private static readonly BrushStroke Stroke = new([(10.5, 20.25), (30, 40.75), (55.5, 60)], 12.5, Keep: true, Strength: 0.4, Hardness: 0.7, Layer: 3);

    private static ProjectDocument RoundTrip(IEnumerable<SavedStep> steps)
    {
        var document = new ProjectDocument { Images = [new ProjectImage { Path = "/x.jpg", Steps = steps.Select(MainViewModel.ToProject).ToList() }] };
        var path = Path.Combine(Path.GetTempPath(), $"ic-schritte-{Guid.NewGuid():N}{ProjectFile.Extension}");
        try
        {
            ProjectFile.Write(path, document);
            return ProjectFile.Read(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void AssertSameStroke(BrushStroke expected, BrushStroke actual)
    {
        Assert.Equal(expected.Points, actual.Points);
        Assert.Equal((expected.Radius, expected.Keep, expected.Strength, expected.Hardness, expected.Layer),
            (actual.Radius, actual.Keep, actual.Strength, actual.Hardness, actual.Layer));
    }

    [Fact]
    public void AiStep_WithRenderedLookAndGeometry_SurvivesSavingAndReading()
    {
        var look = new MainViewModel.Look(0.3, new Adjustments(Brightness: 12, Contrast: -8, Tint: Tint.Color, TintHue: 200, Dehaze: 35,
            DehazePasses: 6, WbNeutral: new WbSample(0.4, 0.5, 0.6, 3), MatchLimit: 80, MaskAmount: 20), 0.8, 1.6, 4000, 0.2);
        var recipe = new GeometryRecipe(Angle: 2.5, Crop: new RelRect(0.1, 0.2, 0.5, 0.6), Turns: 1, Flip: true);
        var spec = new AiStepSpec("codeformer", new AiBlend(0.8, 0.3, 0.2, 0.1, 1.5), true, 0.6, 1, true, look, 1800, recipe,
            GeometryStages.All & ~GeometryStages.Crop);
        var saved = new SavedStep(ImageStepKind.Ai, "KI: CodeFormer", "Stärke 80 %", "Haut 30 %", spec);

        var read = MainViewModel.FromProject(RoundTrip([saved]).Images[0].Steps![0]);

        Assert.Equal((saved.Kind, saved.Label, saved.Detail, saved.SkinDetail), (read.Kind, read.Label, read.Detail, read.SkinDetail));
        var back = Assert.IsType<AiStepSpec>(read.Spec);
        Assert.Equal(spec, back);   // records: blend, look with adjustments, recipe and stages compared by value
    }

    [Fact]
    public void RemovalAndBackground_SurviveSavingAndReading()
    {
        var retouch = new SavedStep(ImageStepKind.Retouch, "Entfernt", "MI-GAN", null, new RetouchStepSpec("migan", [Stroke]));
        var background = new SavedStep(ImageStepKind.Background, "Hintergrund unscharf", "BiRefNet · 40 %", null,
            new BackgroundStepSpec("birefnet-lite", new SourceRect(5, 6, 700, 500), [Stroke, Stroke with { Keep = false, Layer = 0 }],
                BackgroundMode.Blur, 0.4));

        var read = RoundTrip([retouch, background]).Images[0].Steps!.Select(MainViewModel.FromProject).ToList();

        var r = Assert.IsType<RetouchStepSpec>(read[0].Spec);
        Assert.Equal("migan", r.ModelId);
        AssertSameStroke(Stroke, Assert.Single(r.Strokes));
        var b = Assert.IsType<BackgroundStepSpec>(read[1].Spec);
        var expected = (BackgroundStepSpec)background.Spec;
        Assert.Equal((expected.ModelId, expected.Region, expected.Mode, expected.Blur), (b.ModelId, b.Region, b.Mode, b.Blur));
        Assert.Equal(2, b.Strokes.Count);
        AssertSameStroke(expected.Strokes[1], b.Strokes[1]);
        Assert.Equal(("Hintergrund unscharf", "BiRefNet · 40 %"), (read[1].Label, read[1].Detail));
        Assert.Null(b.Wand);
    }

    [Fact]
    public void MagicWand_SurvivesSavingAndReading_WithAndWithoutModel()
    {
        WandStep[] wand = [new(WandOp.New, 12.5, 40.25, new(30, 41.5), true, 3), new(WandOp.Add, 500, 7, new(12, 0), false, 1), WandStep.Inverted,
            new(WandOp.Subtract, 3, 4, new(26, null), true, 5)];
        var only = new SavedStep(ImageStepKind.Background, "Hintergrund entfernt", "Zauberstab", null,
            new BackgroundStepSpec(BackgroundViewModel.WandOnlyId, new SourceRect(0, 0, 640, 480), [], BackgroundMode.Transparent, 0.5, wand, WandFeather: 12.5));
        var withModel = new SavedStep(ImageStepKind.Background, "Hintergrund unscharf", "BiRefNet + Zauberstab", null,
            new BackgroundStepSpec("birefnet-lite", new SourceRect(0, 0, 640, 480), [Stroke], BackgroundMode.Blur, 0.3, wand[..1]));

        var read = RoundTrip([only, withModel]).Images[0].Steps!.Select(MainViewModel.FromProject).ToList();

        var a = Assert.IsType<BackgroundStepSpec>(read[0].Spec);
        Assert.Equal(BackgroundViewModel.WandOnlyId, a.ModelId);
        Assert.Equal(wand, a.Wand);
        Assert.Equal(12.5, a.WandFeather);
        var b = Assert.IsType<BackgroundStepSpec>(read[1].Spec);
        Assert.Equal(wand[..1], b.Wand);
        Assert.Equal(0, b.WandFeather);
        Assert.Null(b.WandBefore);

        // Files with one tolerance for colour and lightness together keep it
        var older = new ProjectStep { Kind = ImageStepKind.Background, Model = "wand-only", Region = [0, 0, 10, 10],
            Wand = [new ProjectWandStep { X = 1, Y = 2, Tolerance = 26 }] };
        Assert.Equal(new WandTolerance(26, null), ((BackgroundStepSpec)MainViewModel.FromProject(older).Spec!).Wand![0].Tolerance);
    }

    [Fact]
    public void EarlierMagicWandSelections_SurviveSavingAndReading_WithTheirSoftEdges()
    {
        WandStep Click(double x) => new(WandOp.New, x, 20, WandTolerance.Default, true, 1);
        var step = new SavedStep(ImageStepKind.Background, "Hintergrund entfernt", "Zauberstab", null,
            new BackgroundStepSpec(BackgroundViewModel.WandOnlyId, new SourceRect(0, 0, 640, 480), [], BackgroundMode.Transparent, 0.5, [Click(3)], 7,
                [new WandPass([Click(1), WandStep.Inverted], 0), new WandPass([], 5), new WandPass([Click(2)], 40)]));

        var read = Assert.IsType<BackgroundStepSpec>(MainViewModel.FromProject(RoundTrip([step]).Images[0].Steps![0]).Spec);

        Assert.Equal(2, read.WandBefore!.Count);                       // the one without clicks selects nothing
        Assert.Equal([Click(1), WandStep.Inverted], read.WandBefore[0].Steps);
        Assert.Equal([Click(2)], read.WandBefore[1].Steps);
        Assert.Equal([0, 40, 7], read.WandPasses.Select(p => p.Feather));   // oldest first, the last selection at the end

        var damaged = new ProjectStep { Kind = ImageStepKind.Background, Model = "wand-only", Region = [0, 0, 10, 10],
            WandBefore = [new ProjectWandPass { Steps = [new ProjectWandStep { X = double.NaN }] }] };
        Assert.Throws<ProjectFileException>(() => MainViewModel.FromProject(damaged));
    }

    [Fact]
    public void LiveSteps_NewAttemptReplacesTheOneBefore_HoweverManyThereWere()
    {
        object photo = "photo", first = "first", second = "second", third = "third", ai = "ai", retouched = "retouched";

        // Selections removed one after the other: each computed from the photo, each its own undo step (No. 138)
        Assert.Equal([0], StepChain.Live([(photo, photo, 0)]));
        Assert.Equal([1], StepChain.Live([(photo, photo, 0), (first, photo, 0)]));
        Assert.Equal([2], StepChain.Live([(photo, photo, 0), (first, photo, 0), (second, photo, 0)]));
        Assert.Equal([3], StepChain.Live([(photo, photo, 0), (first, photo, 0), (second, photo, 0), (third, photo, 0)]));

        // Background, AI on it, background anew (without the AI), AI, background anew
        Assert.Equal([4], StepChain.Live([(photo, photo, 0), (first, first, 0), (ai, photo, 1), (second, second, 0), (third, photo, 1)]));

        // A removal before the background stays; steps one on top of the other all stay
        Assert.Equal([0, 3], StepChain.Live([(photo, photo, 0), (retouched, retouched, 0), (first, retouched, 0), (second, retouched, 0)]));
        Assert.Equal([0, 1, 2], StepChain.Live([(photo, null, 0), (retouched, null, 0), (ai, ai, 0)]));
    }

    [Fact]
    public void Chain_ResolvesApplySelection_AsTheImageWasComputed()
    {
        var ai = new AiStepSpec("codeformer", new AiBlend(1, 0.3, 0.2, 0.1), true, 0.6, 0, false, null, 1000, GeometryRecipe.None, GeometryStages.All);
        var r1 = new RetouchStepSpec("migan", [Stroke]);
        var r2 = new RetouchStepSpec("lama", [Stroke]);
        var bg = new BackgroundStepSpec("birefnet-lite", new SourceRect(0, 0, 10, 10), [], BackgroundMode.Transparent, 0);
        (ImageStepKind, string, string?, string?, StepSpec?) Step(ImageStepKind kind, StepSpec spec) => (kind, kind.ToString(), null, kind == ImageStepKind.Ai ? "Haut" : null, spec);

        // AI, removal, background; then "Apply selection" with removal and Skin & details switched off; then another removal,
        // taken out again by a second "Apply selection" (steps before the first one are part of the image for good)
        var chain = StepChain.Flatten(
        [
            Step(ImageStepKind.Ai, ai), Step(ImageStepKind.Retouch, r1), Step(ImageStepKind.Background, bg),
            (ImageStepKind.Applied, "Auswahl angewendet", null, null, new AppliedStepSpec([ImageStepKind.Retouch], Plain: true)),
            Step(ImageStepKind.Retouch, r2),
            (ImageStepKind.Applied, "Auswahl angewendet", null, null, new AppliedStepSpec([ImageStepKind.Retouch, ImageStepKind.Background], Plain: false)),
        ]);

        Assert.NotNull(chain);
        Assert.Equal([ImageStepKind.Ai, ImageStepKind.Background], chain!.Select(s => s.Kind));
        Assert.Equal(ai.WithoutDetails(), chain[0].Spec);   // AI stayed, without Skin & details
        Assert.Null(chain[0].SkinDetail);
        Assert.Same(bg, chain[1].Spec);                       // made permanent by the first "Apply selection"
    }

    [Fact]
    public void Chain_WithAStepWithoutDescription_CannotBeSaved() =>
        Assert.Null(StepChain.Flatten([(ImageStepKind.Ai, "KI", null, null, null)]));

    [Fact]
    public void DamagedSteps_GiveAMessage()
    {
        Assert.Throws<ProjectFileException>(() => MainViewModel.FromProject(new ProjectStep { Kind = ImageStepKind.Crop, Model = "x" }));
        Assert.Throws<ProjectFileException>(() => MainViewModel.FromProject(new ProjectStep { Kind = ImageStepKind.Ai, Model = "" }));
        Assert.Throws<ProjectFileException>(() => MainViewModel.FromProject(new ProjectStep
        {
            Kind = ImageStepKind.Ai, Model = "allround", Blend = new ProjectBlend { Strength = double.NaN },
        }));
        Assert.Throws<ProjectFileException>(() => MainViewModel.FromProject(new ProjectStep
        {
            Kind = ImageStepKind.Retouch, Model = "migan", Strokes = [new ProjectStroke { Points = "kein base64!", Radius = 3 }],
        }));
        Assert.Throws<ProjectFileException>(() => MainViewModel.FromProject(new ProjectStep
        {
            Kind = ImageStepKind.Retouch, Model = "migan", Strokes = [new ProjectStroke { Points = ProjectFile.Pack([1f, 2f, 3f]), Radius = 3 }],
        }));
        Assert.Throws<ProjectFileException>(() => MainViewModel.FromProject(new ProjectStep { Kind = ImageStepKind.Background, Model = "birefnet-lite" }));
    }

    [Fact]
    public void UnknownModel_IsReadAndReportedLaterAsMissing()
    {
        // A model of a later version is not damage: the step is kept, and the program names it as missing
        var read = MainViewModel.FromProject(new ProjectStep { Kind = ImageStepKind.Retouch, Model = "kommt-noch", Strokes = [] });
        Assert.Equal("kommt-noch", Assert.IsType<RetouchStepSpec>(read.Spec).ModelId);
    }
}
