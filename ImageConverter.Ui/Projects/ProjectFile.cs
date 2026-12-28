using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ImageConverter.Core.Ai;
using ImageConverter.Core.Ai.Upscale;
using ImageConverter.Core.Imaging;
using ImageConverter.ViewModels;

namespace ImageConverter.Projects;

/// <summary>
/// Project file (<c>.icproj</c>): the open images with all their settings, their geometry, their frames and their AI steps,
/// as readable JSON with a format name and a version number. Images are not embedded; each is referenced by its full path
/// and by its path relative to the project file, so that a folder moved together with its project file still opens. AI
/// steps are described (model, values, strokes) and computed again when the image is needed.
/// </summary>
/// <remarks>
/// Reading is defensive, because a project file can come from anywhere: limited size, no comments or trailing commas
/// beyond what JSON allows, a limited nesting depth, and a clear message for damaged files or files of a newer version.
/// Fields a later version adds are ignored by this one; fields missing in an older file keep their defaults.
/// </remarks>
internal static class ProjectFile
{
    /// <summary>File extension including the dot.</summary>
    public const string Extension = ".icproj";

    /// <summary>Value of <see cref="ProjectDocument.Format"/>; anything else is not a project file of this program.</summary>
    public const string FormatName = "ImageConverter-Projekt";

    /// <summary>Version written by this program; files of a higher version are refused.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Largest project file read (bytes); an AI straightening grid takes a few hundred kilobytes per image.</summary>
    public const long MaxBytes = 256L << 20;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        MaxDepth = 32,
    };

    /// <summary>Writes a project file; first into a temporary file next to it, so that a failed write leaves the old one intact.</summary>
    /// <param name="path">Target path.</param>
    /// <param name="document">Contents.</param>
    /// <exception cref="IOException">The file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">No permission to write there.</exception>
    public static void Write(string path, ProjectDocument document)
    {
        var part = path + ".part";
        try
        {
            using (var stream = File.Create(part))
                JsonSerializer.Serialize(stream, document, Options);
            File.Move(part, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(part)) File.Delete(part);
        }
    }

    /// <summary>Reads a project file.</summary>
    /// <param name="path">Path of the file.</param>
    /// <returns>The contents.</returns>
    /// <exception cref="ProjectFileException">Not a project file, damaged, too large or of a newer version.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static ProjectDocument Read(string path)
    {
        if (new FileInfo(path).Length > MaxBytes)
            throw new ProjectFileException(Tr.T("Die Projektdatei ist zu groß."));
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    /// <summary>Reads a project file from a stream.</summary>
    /// <param name="stream">Stream with the JSON.</param>
    /// <returns>The contents.</returns>
    /// <exception cref="ProjectFileException">Not a project file, damaged or of a newer version.</exception>
    internal static ProjectDocument Read(Stream stream)
    {
        ProjectDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<ProjectDocument>(stream, Options);
        }
        catch (JsonException e)
        {
            throw new ProjectFileException(Tr.T("Die Projektdatei ist beschädigt: {0}", e.Message));
        }
        if (document is null || document.Format != FormatName)
            throw new ProjectFileException(Tr.T("Das ist keine Projektdatei von ImageConverter."));
        if (document.Version > CurrentVersion)
            throw new ProjectFileException(Tr.T("Die Projektdatei stammt von einer neueren Fassung von ImageConverter (Format {0}).", document.Version));
        return document;
    }

    /// <summary>
    /// The image of a project entry on this computer: first relative to the project file (the folder was moved along),
    /// then the full path; null if neither exists.
    /// </summary>
    /// <param name="image">Entry of the project file.</param>
    /// <param name="projectFolder">Folder of the project file.</param>
    /// <returns>The full path of the image, or null.</returns>
    public static string? Resolve(ProjectImage image, string projectFolder)
    {
        if (!string.IsNullOrWhiteSpace(image.RelativePath))
        {
            var relative = Path.GetFullPath(Path.Combine(projectFolder, image.RelativePath));
            if (File.Exists(relative)) return relative;
        }
        return !string.IsNullOrWhiteSpace(image.Path) && File.Exists(image.Path) ? image.Path : null;
    }

    /// <summary>Float values as Base64 (little-endian), compact for the grids of the AI straightening.</summary>
    internal static string Pack(float[] values)
    {
        var bytes = new byte[values.Length * 4];
        Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
        if (!BitConverter.IsLittleEndian)
            for (var i = 0; i < bytes.Length; i += 4) Array.Reverse(bytes, i, 4);
        return Convert.ToBase64String(bytes);
    }

    /// <summary>Reverses <see cref="Pack"/> for any number of values (brush strokes).</summary>
    /// <exception cref="ProjectFileException">Not valid Base64 or not a whole number of values.</exception>
    internal static float[] Unpack(string? packed)
    {
        var bytes = Decode(packed, "points");
        return bytes.Length % 4 == 0 ? ToFloats(bytes) : throw Damaged("points");
    }

    /// <summary>Reverses <see cref="Pack"/>.</summary>
    /// <exception cref="ProjectFileException">Not valid Base64 or not the expected number of values.</exception>
    internal static float[] Unpack(string? packed, int expectedCount)
    {
        var bytes = Decode(packed, "grid");
        return bytes.Length == expectedCount * 4L ? ToFloats(bytes) : throw Damaged("grid");
    }

    private static byte[] Decode(string? packed, string what)
    {
        try { return Convert.FromBase64String(packed ?? ""); }
        catch (FormatException) { throw Damaged(what); }
    }

    private static float[] ToFloats(byte[] bytes)
    {
        if (!BitConverter.IsLittleEndian)
            for (var i = 0; i < bytes.Length; i += 4) Array.Reverse(bytes, i, 4);
        var values = new float[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
        return values;
    }

    private static ProjectFileException Damaged(string what) => new(Tr.T("Die Projektdatei ist beschädigt: {0}", what));
}

/// <summary>A project file could not be read; the message is meant for the user.</summary>
internal sealed class ProjectFileException(string message) : Exception(message);

/// <summary>Contents of a project file.</summary>
internal sealed class ProjectDocument
{
    /// <summary>Gets the format name (<see cref="ProjectFile.FormatName"/>).</summary>
    public string Format { get; init; } = ProjectFile.FormatName;

    /// <summary>Gets the format version.</summary>
    public int Version { get; init; } = ProjectFile.CurrentVersion;

    /// <summary>Gets whether "Same settings for all images" was ticked.</summary>
    public bool SameSettingsForAll { get; init; }

    /// <summary>Gets the index of the image that was shown.</summary>
    public int Current { get; init; }

    /// <summary>Gets the images in their order.</summary>
    public List<ProjectImage> Images { get; init; } = [];
}

/// <summary>One image of a project file.</summary>
internal sealed class ProjectImage
{
    /// <summary>Gets the full path of the image when it was saved.</summary>
    public string Path { get; init; } = "";

    /// <summary>Gets the path relative to the folder of the project file; null if on another drive.</summary>
    public string? RelativePath { get; init; }

    /// <summary>Gets the settings of the image.</summary>
    public ProjectSettings Settings { get; init; } = new();

    /// <summary>Gets the frame; null if there is none.</summary>
    public ProjectFrame? Frame { get; init; }

    /// <summary>Gets rotation, mirroring, crop, perspective and curved page; null if none.</summary>
    public ProjectGeometry? Geometry { get; init; }

    /// <summary>
    /// Gets the image steps that change the pixels (AI, removal, background), oldest first, each computed from the result
    /// of the one before, starting from the image file; null if none.
    /// </summary>
    public List<ProjectStep>? Steps { get; init; }
}

/// <summary>An image step that changes the pixels; computed again from this description when the image is needed.</summary>
internal sealed class ProjectStep
{
    /// <summary>Gets the kind: <c>Ai</c>, <c>Retouch</c> (removal) or <c>Background</c>.</summary>
    public ImageStepKind Kind { get; init; }

    /// <summary>Gets the identifier of the model.</summary>
    public string Model { get; init; } = "";

    /// <summary>Gets the name in the "Edits" list.</summary>
    public string Label { get; init; } = "";
    public string? Detail { get; init; }
    public string? SkinDetail { get; init; }

    // AI enhancement and faces
    public ProjectBlend? Blend { get; init; }
    public bool Details { get; init; }
    public double Fidelity { get; init; }
    public int Turns { get; init; }
    public bool Flip { get; init; }

    /// <summary>Gets the look rendered into the image before the model; null for none.</summary>
    public ProjectLook? Baked { get; init; }
    public int ShownWidth { get; init; }

    /// <summary>Gets the geometry the image was displayed with (only faces visible in it are restored).</summary>
    public ProjectGeometry? Geometry { get; init; }
    public GeometryStages Stages { get; init; } = GeometryStages.All;

    // Removal and background
    /// <summary>Gets the brush strokes in pixels of the image (before geometry).</summary>
    public List<ProjectStroke>? Strokes { get; init; }

    /// <summary>Gets the area the subject was detected in: x, y, width, height in pixels.</summary>
    public int[]? Region { get; init; }
    public BackgroundMode Mode { get; init; }
    public double Blur { get; init; }

    /// <summary>Gets the magic-wand steps of a background step (what they select is background); null for none.</summary>
    public List<ProjectWandStep>? Wand { get; init; }

    /// <summary>Gets the width of the soft edge of the magic-wand selection in pixels of the image (0 = hard edge).</summary>
    public double WandFeather { get; init; }

    /// <summary>Gets the magic-wand selections removed earlier in the same background step, oldest first; null for none.</summary>
    public List<ProjectWandPass>? WandBefore { get; init; }
}

/// <summary>A magic-wand selection removed earlier in a background step (see <see cref="WandPass"/>).</summary>
internal sealed class ProjectWandPass
{
    public List<ProjectWandStep>? Steps { get; init; }

    /// <summary>Gets the width of its soft edge in pixels of the image (0 = hard edge).</summary>
    public double Feather { get; init; }
}

/// <summary>A magic-wand step: a click with its settings, or "invert" (see <see cref="WandStep"/>).</summary>
internal sealed class ProjectWandStep
{
    public WandOp Op { get; init; }

    /// <summary>Gets the click position in pixels of the image (before geometry).</summary>
    public double X { get; init; }
    public double Y { get; init; }

    /// <summary>Gets the tolerance of the colour, or without <see cref="Lightness"/> the one for colour and lightness together.</summary>
    public double Tolerance { get; init; } = WandTolerance.Default.Colour;

    /// <summary>Gets the tolerance of the lightness; null in files that have one tolerance for both (<see cref="WandTolerance"/>).</summary>
    public double? Lightness { get; init; }
    public bool Contiguous { get; init; } = true;
    public int Sample { get; init; } = 1;
}

/// <summary>Strength, skin, folds and grain of an AI step (see <see cref="AiBlend"/>).</summary>
internal sealed class ProjectBlend
{
    public double Strength { get; init; } = 1;
    public double Texture { get; init; }
    public double Folds { get; init; }
    public double Grain { get; init; }
    public double GrainSize { get; init; } = 1;
}

/// <summary>A brush stroke; the points packed as x, y pairs (<see cref="ProjectFile.Pack"/>).</summary>
internal sealed class ProjectStroke
{
    public string Points { get; init; } = "";
    public double Radius { get; init; }
    public bool Keep { get; init; }
    public double Strength { get; init; } = 1;
    public double Hardness { get; init; } = 1;
    public int Layer { get; init; }
}

/// <summary>A look rendered into an image before an AI step.</summary>
internal sealed class ProjectLook
{
    public double Noise { get; init; }
    public double ColorNoise { get; init; }
    public double SharpenAmount { get; init; }
    public double SharpenRadius { get; init; } = 1;
    public int TargetWidth { get; init; }
    public ProjectAdjustments Adjust { get; init; } = new();
}

/// <summary>Tonal and colour adjustments (see <see cref="Adjustments"/>).</summary>
internal sealed class ProjectAdjustments
{
    private static readonly Adjustments Defaults = new();

    public double Brightness { get; init; }
    public double Contrast { get; init; }
    public double Shadows { get; init; }
    public double Highlights { get; init; }
    public double Saturation { get; init; }
    public Tint Tint { get; init; }
    public double Vibrance { get; init; }
    public double TintHue { get; init; } = Adjustments.SepiaHue;
    public double Dehaze { get; init; }
    public double MatchLuminance { get; init; }
    public double Neutralize { get; init; }
    public double Warmth { get; init; }
    public int DehazePasses { get; init; } = Defaults.DehazePasses;
    public double DehazeClarity { get; init; } = Defaults.DehazeClarity;
    public double DehazeContrast { get; init; } = Defaults.DehazeContrast;
    public double DehazeVibrance { get; init; } = Defaults.DehazeVibrance;
    public double DehazeSharpen { get; init; } = Defaults.DehazeSharpen;
    public double DehazeEdge { get; init; }
    public double DehazeBrightness { get; init; } = Defaults.DehazeBrightness;
    public double DehazeDeband { get; init; } = Defaults.DehazeDeband;
    public double DehazeCast { get; init; } = Defaults.DehazeCast;
    public ProjectWhiteBalance? WbNeutral { get; init; }
    public ProjectWhiteBalance? WbBlack { get; init; }
    public ProjectWhiteBalance? WbWhite { get; init; }
    public double MatchLimit { get; init; } = 100;
    public double MatchTarget { get; init; }
    public double MatchGlobal { get; init; }
    public double MaskAmount { get; init; }
    public double MaskEnd { get; init; } = 75;
    public double MaskCurve { get; init; } = 30;
}

/// <summary>The frame as fractions of the finished image (see <c>ImageFrame</c>).</summary>
internal sealed class ProjectFrame
{
    public double X { get; init; }
    public double Y { get; init; }
    public double W { get; init; }
    public double H { get; init; }
    public double Radius { get; init; }
}

/// <summary>A white balance measurement.</summary>
internal sealed class ProjectWhiteBalance
{
    public double R { get; init; }
    public double G { get; init; }
    public double B { get; init; }
    public int Count { get; init; } = 1;
}

/// <summary>All settings of an image, by the names used in the program.</summary>
internal sealed class ProjectSettings
{
    // Output
    public string Format { get; init; } = "WebP";
    public double Quality { get; init; } = 82;
    public bool Lossless { get; init; }
    public bool HighBitDepth { get; init; }
    public string Metadata { get; init; } = "Alles behalten";
    public string Colour { get; init; } = "Nach sRGB wandeln";
    public string OutputFolder { get; init; } = "";
    public string NamePattern { get; init; } = "";

    // Size
    public string SizeUnit { get; init; } = "Pixel";
    public bool KeepAspectRatio { get; init; } = true;
    public bool WidthIsLeading { get; init; } = true;
    public int SourceWidth { get; init; }
    public int SourceHeight { get; init; }
    public int TargetWidth { get; init; }
    public int TargetHeight { get; init; }
    public double PrintWidthIn { get; init; }
    public double PrintHeightIn { get; init; }
    public int RatioWidth { get; init; }
    public int RatioHeight { get; init; }
    public string Filter { get; init; } = "Lanczos3";
    public bool GammaCorrect { get; init; } = true;
    public int Dpi { get; init; } = 72;
    public UpscaleMethod Upscaler { get; init; } = UpscaleMethod.Filter;
    public double UpscaleFidelity { get; init; } = 1;
    public double UpscaleDetails { get; init; } = 1;
    public bool UpscaleTwice { get; init; } = true;

    // Crop
    public string AspectPreset { get; init; } = "Frei";
    public double FrameRatio { get; init; }

    // Look
    public double SharpenAmount { get; init; }
    public double SharpenRadius { get; init; } = 1;
    public double NoiseReduction { get; init; }
    public double ColorNoiseReduction { get; init; }
    public double Dehaze { get; init; }
    public double DehazePasses { get; init; }
    public double DehazeClarity { get; init; }
    public double DehazeContrast { get; init; }
    public double DehazeVibrance { get; init; }
    public double DehazeSharpen { get; init; }
    public double DehazeEdge { get; init; }
    public double DehazeBrightness { get; init; }
    public double DehazeDeband { get; init; }
    public double DehazeCast { get; init; }
    public ProjectWhiteBalance? WbNeutral { get; init; }
    public ProjectWhiteBalance? WbBlack { get; init; }
    public ProjectWhiteBalance? WbWhite { get; init; }
    public double MatchGlobal { get; init; }
    public double MatchLuminance { get; init; }
    public double MatchTarget { get; init; }
    public double MatchLimit { get; init; } = 100;
    public double Neutralize { get; init; }
    public double Warmth { get; init; }
    public double MaskAmount { get; init; }
    public double MaskEnd { get; init; } = 75;
    public double MaskCurve { get; init; } = 30;
    public double Brightness { get; init; }
    public double Contrast { get; init; }
    public double Shadows { get; init; }
    public double Highlights { get; init; }
    public double Vibrance { get; init; }
    public double Saturation { get; init; }
    public string Tint { get; init; } = "Aus";
    public double TintHue { get; init; }
    public double GrainAmount { get; init; }
    public double GrainSize { get; init; } = 40;
    public double GrainRoughness { get; init; } = 30;
    public double GrainColor { get; init; }
    public double GrainHardness { get; init; }

    /// <summary>Gets the functions switched off in the "Edits" list.</summary>
    public EditSteps Hidden { get; init; }

    /// <summary>Gets the canvas around the finished image; null = none (also in files without it).</summary>
    public ProjectCanvas? Canvas { get; init; }
}

/// <summary>Canvas around the finished image (see <see cref="CanvasSettings"/>), in output pixels.</summary>
internal sealed class ProjectCanvas
{
    /// <summary>Gets "Frei" for a fixed size or a ratio such as "1:1", as offered in the program.</summary>
    public string Ratio { get; init; } = "Frei";
    public int Width { get; init; }
    public int Height { get; init; }
    public CanvasAnchor Anchor { get; init; } = CanvasAnchor.Center;
    public int OffsetX { get; init; }
    public int OffsetY { get; init; }

    /// <summary>Gets "transparent" or "#RRGGBB".</summary>
    public string Color { get; init; } = "#FFFFFF";
}

/// <summary>Geometry of an image (see <see cref="GeometryRecipe"/>); coordinates relative, as in the recipe.</summary>
internal sealed class ProjectGeometry
{
    /// <summary>Gets the perspective quadrilateral: eight values x0, y0 … x3, y3; null = none.</summary>
    public double[]? Quad { get; init; }
    public double Angle { get; init; }

    /// <summary>Gets the crop: x, y, width, height; null = none.</summary>
    public double[]? Crop { get; init; }
    public double CornerRadius { get; init; }
    public int Turns { get; init; }
    public bool Flip { get; init; }
    public ProjectDewarp? Dewarp { get; init; }
}

/// <summary>Curved page: the lines, or the grid of the AI straightening.</summary>
internal sealed class ProjectDewarp
{
    public List<ProjectWarpLine> Lines { get; init; } = [];
    public double Focal35 { get; init; } = DewarpSpec.DefaultFocal35;
    public bool GridOnly { get; init; }
    public ProjectGrid? Grid { get; init; }
}

/// <summary>A traced line: its kind and its points as pairs [x, y].</summary>
internal sealed class ProjectWarpLine
{
    public WarpLineKind Kind { get; init; }
    public List<double[]> Points { get; init; } = [];
}

/// <summary>Grid of the AI straightening, the values packed (<see cref="ProjectFile.Pack"/>).</summary>
internal sealed class ProjectGrid
{
    public int Nx { get; init; }
    public int Ny { get; init; }
    public string Sx { get; init; } = "";
    public string Sy { get; init; } = "";
    public double RelWidth { get; init; }
    public double RelHeight { get; init; }
    public double? PageAspect { get; init; }
    public bool Din { get; init; }
    public ProjectShading? Shading { get; init; }
}

/// <summary>Shading map of the AI straightening.</summary>
internal sealed class ProjectShading
{
    public int Width { get; init; }
    public int Height { get; init; }
    public string Rgb { get; init; } = "";
    public double Strength { get; init; }
    public bool On { get; init; } = true;
}
