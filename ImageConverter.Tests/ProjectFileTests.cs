using System.Text;
using ImageConverter.Core.Imaging;
using ImageConverter.Projects;
using ImageConverter.ViewModels;

namespace ImageConverter.Tests;

/// <summary>Project file: settings and geometry survive saving and reading; damaged or foreign files give a message.</summary>
public class ProjectFileTests
{
    private static ProjectDocument RoundTrip(ProjectDocument d)
    {
        var path = Path.Combine(Path.GetTempPath(), $"ic-projekt-{Guid.NewGuid():N}{ProjectFile.Extension}");
        try
        {
            ProjectFile.Write(path, d);
            return ProjectFile.Read(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Settings_SurviveSavingAndReading()
    {
        var vm = new MainViewModel();
        vm.Dehaze = 42; vm.DehazePasses = 8; vm.Contrast = 9.6; vm.Saturation = -12; vm.MatchTarget = 48.25; vm.MaskAmount = 19.3;
        vm.SharpenAmount = 0.6; vm.GrainAmount = 14; vm.SelectedFormat = "PNG"; vm.Dpi = 300; vm.SelectedSizeUnit = "mm";
        vm.FieldHeight = 60m; vm.SelectedAspectPreset = "3:2"; vm.HiddenSteps = EditSteps.Sharpen | EditSteps.Grain;
        var before = vm.CaptureSettings();

        var read = RoundTrip(new ProjectDocument { Images = [new ProjectImage { Path = "/x.jpg", Settings = MainViewModel.ToProject(before) }] });
        var after = vm.FromProject(read.Images[0].Settings);

        // Equal apart from what is restored separately (the frame) and the calculator object (compared by its ratio)
        Assert.Equal(before with { Calc = after.Calc, CropSelection = null, CornerRadius = 0 }, after);
        Assert.Equal(before.Calc.SourceWidth, after.Calc.SourceWidth);
        Assert.Equal(before.Calc.SourceHeight, after.Calc.SourceHeight);
        Assert.Equal(EditSteps.Sharpen | EditSteps.Grain, after.Hidden);
    }

    [Fact]
    public void Geometry_WithAiGrid_SurvivesSavingAndReading()
    {
        var grid = new DewarpGrid(3, 2, [0f, 0.5f, 1f, 0f, 0.5f, 1f], [0f, 0f, 0f, 1f, 1f, 1f], 1.0, 1.41, 1.414, true,
            new DewarpShading(2, 2, Enumerable.Range(0, 12).Select(i => i / 12f).ToArray(), 0.8));
        var recipe = new GeometryRecipe(new RelQuad(0.1, 0.1, 0.9, 0.12, 0.88, 0.9, 0.12, 0.92), 1.5, new RelRect(0.05, 0.1, 0.8, 0.7),
            0.1, 3, true, new DewarpSpec([new WarpLine(WarpLineKind.Horizontal, [(0.1, 0.2), (0.5, 0.25), (0.9, 0.2)])], 26, false, grid));

        var read = RoundTrip(new ProjectDocument { Images = [new ProjectImage { Path = "/x.jpg", Geometry = MainViewModel.ToProject(recipe) }] });

        Assert.Equal(recipe, MainViewModel.FromProject(read.Images[0].Geometry));
    }

    [Fact]
    public void Paths_RelativeToTheProjectFileComeFirst()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ic-projekt-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "fotos"));
        try
        {
            var image = Path.Combine(root, "fotos", "a.jpg");
            File.WriteAllText(image, "x");
            var entry = new ProjectImage { Path = "/nicht/mehr/da/a.jpg", RelativePath = Path.Combine("fotos", "a.jpg") };
            Assert.Equal(image, ProjectFile.Resolve(entry, root));                                         // the folder was moved along
            Assert.Null(ProjectFile.Resolve(new ProjectImage { Path = "/nicht/da.jpg" }, root));
            Assert.Equal(image, ProjectFile.Resolve(new ProjectImage { Path = image, RelativePath = "falsch.jpg" }, root));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Damaged_Foreign_OrNewer_Files_GiveAMessage()
    {
        static void Refused(string json) =>
            Assert.Throws<ProjectFileException>(() => ProjectFile.Read(new MemoryStream(Encoding.UTF8.GetBytes(json))));

        Refused("not json");
        Refused("""{"format":"Etwas anderes","version":1,"images":[]}""");
        Refused("""{"format":"ImageConverter-Projekt","version":99,"images":[]}""");
        Refused("""{"format":"ImageConverter-Projekt","version":1,"images":[{"path":"/a.jpg","settings":{"dpi":"viel"}}]}""");
        // A grid whose packed values do not match its size
        var bad = new ProjectGeometry { Dewarp = new ProjectDewarp { Grid = new ProjectGrid { Nx = 3, Ny = 3, Sx = ProjectFile.Pack([1f]), Sy = "" } } };
        Assert.Throws<ProjectFileException>(() => MainViewModel.FromProject(bad));
        // Not finite numbers in the geometry
        Assert.Throws<ProjectFileException>(() => MainViewModel.FromProject(new ProjectGeometry { Angle = double.NaN }));
    }

    [Fact]
    public void UnknownLabels_FallBackToTheStartState()
    {
        var vm = new MainViewModel();
        var start = vm.CaptureSettings();
        var s = vm.FromProject(new ProjectSettings { Format = "GIBTSNICHT", Filter = "unbekannt", AspectPreset = "7:5", Tint = "Lila", Dpi = 99999 });
        Assert.Equal(start.SelectedFormat, s.SelectedFormat);
        Assert.Equal(start.SelectedTint, s.SelectedTint);
        Assert.Equal("Lanczos3", s.SelectedFilter.Name);
        Assert.Equal("Frei", s.SelectedAspectPreset);
        Assert.Equal(2400, s.Dpi);
    }
}
