namespace ImageConverter.Core.Imaging;

/// <summary>
/// How different a colour may be from the clicked one and still be selected by the magic wand: hue with saturation, and
/// lightness, each with its own limit 0 … 100.
/// </summary>
/// <param name="Colour">Tolerance of hue and saturation, whatever the lightness (<see cref="ColourLimit"/>).</param>
/// <param name="Lightness">Tolerance of the lightness, whatever the colour (<see cref="LightnessLimit"/>). null: one
/// tolerance for both together, <paramref name="Colour"/>, as in project files that have only that value.</param>
/// <remarks>
/// Two limits, because the pixels of one thing differ mostly in one of the two: red writing on paper is hardly darker than
/// the paper but of another colour, and thin or thick, in light or shadow it varies in lightness by more than it differs
/// from the paper. With one limit on the distance of both together the paper came along as soon as the limit was wide enough
/// for the writing (No. 140).
/// </remarks>
public readonly record struct WandTolerance(double Colour, double? Lightness)
{
    /// <summary>The preset tolerance: a coloured or white background with noise and soft shadows.</summary>
    public static WandTolerance Default { get; } = new(30, 35);

    // Largest distance in the colour plane of Oklab that tolerance 100 accepts: more than between any two sRGB colours
    // (green and magenta are 0.62 apart)
    private const double ColourRange = 0.64;

    // Greys differ in the colour plane by rounding (below 1e-4); they are the same colour also with tolerance 0
    private const float ColourRounding = 5e-4f;

    /// <summary>
    /// Largest distance in the colour plane of Oklab (a, b) that a tolerance accepts: 0.64 · (tolerance / 100)². Quadratic,
    /// so that low tolerances can be set finely: 18 accepts 0.02, a barely visible difference; 30 accepts 0.058, less than
    /// between white paper and pale red ink; 100 accepts every colour.
    /// </summary>
    /// <param name="tolerance">Tolerance 0 … 100 (clamped).</param>
    /// <returns>The distance.</returns>
    public static float ColourLimit(double tolerance) => (float)(ColourRange * Square(tolerance));

    /// <summary>
    /// Largest difference in Oklab lightness (0 black … 1 white) that a tolerance accepts: (tolerance / 100)². 14 accepts
    /// 0.02, about the smallest visible difference; 35 accepts 0.12; 100 accepts everything from black to white.
    /// </summary>
    /// <param name="tolerance">Tolerance 0 … 100 (clamped).</param>
    /// <returns>The difference.</returns>
    public static float LightnessLimit(double tolerance) => (float)Square(tolerance);

    /// <summary>The same tolerance as two limits.</summary>
    /// <returns>Itself, or both limits as wide as the one tolerance for both together.</returns>
    /// <remarks>
    /// A method, not a property: the text of a record contains its public properties, and one that gives the record itself
    /// made <see cref="object.ToString"/> call itself until the stack overflowed.
    /// </remarks>
    public WandTolerance Separate() => Lightness is null ? new(Math.Min(100, Colour / Math.Sqrt(ColourRange)), Colour) : this;

    /// <summary>The tolerance that accepts what either of two accepts.</summary>
    /// <param name="a">One tolerance.</param>
    /// <param name="b">The other one.</param>
    /// <returns>The larger limit of each kind.</returns>
    public static WandTolerance Larger(WandTolerance a, WandTolerance b)
    {
        if (a.Lightness is null && b.Lightness is null) return new(Math.Max(a.Colour, b.Colour), null);
        var (x, y) = (a.Separate(), b.Separate());
        return new(Math.Max(x.Colour, y.Colour), Math.Max(x.Lightness!.Value, y.Lightness!.Value));
    }

    /// <summary>The tolerance as limits to compare colours with.</summary>
    /// <param name="least">Smallest limit; 0 = as set.</param>
    /// <returns>The limits.</returns>
    internal Limits ToLimits(float least = 0) => Lightness is { } lightness
        ? new(Math.Max(ColourLimit(Colour), Math.Max(least, ColourRounding)), Math.Max(LightnessLimit(lightness), least), false)
        : new(Math.Max(LightnessLimit(Colour), least), 0, true);

    private static double Square(double tolerance)
    {
        var t = Math.Clamp(double.IsFinite(tolerance) ? tolerance : 0, 0, 100) / 100;
        return t * t;
    }

    /// <summary>Limits in Oklab.</summary>
    /// <param name="Colour">Largest distance in the plane (a, b); with <paramref name="Joint"/> in all three dimensions.</param>
    /// <param name="Lightness">Largest difference in L.</param>
    /// <param name="Joint">One limit for the distance in all three dimensions.</param>
    internal readonly record struct Limits(float Colour, float Lightness, bool Joint)
    {
        private readonly float _colour2 = Colour * Colour;

        /// <summary>Whether a colour that differs by these amounts counts as the same.</summary>
        public bool Accept(float l, float a, float b) => Joint
            ? l * l + a * a + b * b <= _colour2
            : Math.Abs(l) <= Lightness && a * a + b * b <= _colour2;

        /// <summary>How many times the limit a colour differs that is this far away: up to 1 it counts as the same.</summary>
        public double Times(double l, double a, double b) => Joint
            ? Math.Sqrt(l * l + a * a + b * b) / Colour
            : Math.Max(Math.Abs(l) / Lightness, Math.Sqrt(a * a + b * b) / Colour);
    }
}
