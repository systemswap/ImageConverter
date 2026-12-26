namespace ImageConverter.Core.Imaging;

/// <summary>How a magic-wand step changes the selection made so far.</summary>
public enum WandOp
{
    /// <summary>The clicked area replaces the selection.</summary>
    New,

    /// <summary>The clicked area is added to the selection.</summary>
    Add,

    /// <summary>The clicked area is taken out of the selection.</summary>
    Subtract,

    /// <summary>Selected and not selected swap (no click position).</summary>
    Invert,
}

/// <summary>One step of a magic-wand selection: a click with its settings, or "invert".</summary>
/// <param name="Op">How the step combines with the selection so far.</param>
/// <param name="X">Click position in the pixel image (before geometry); ignored for <see cref="WandOp.Invert"/>.</param>
/// <param name="Y">Click position in the pixel image.</param>
/// <param name="Tolerance">How different a colour may be and still count as the clicked one, 0 … 100 (see
/// <see cref="MagicWand.Threshold"/>).</param>
/// <param name="Contiguous">Only the area connected to the click; false: every pixel of a similar colour.</param>
/// <param name="Sample">Edge of the square around the click whose mean colour is compared, in pixels of the grid the
/// selection is computed on: 1, 3 or 5.</param>
public sealed record WandStep(WandOp Op, double X, double Y, double Tolerance, bool Contiguous, int Sample)
{
    /// <summary>Gets the step that inverts the selection.</summary>
    public static WandStep Inverted { get; } = new(WandOp.Invert, 0, 0, 0, false, 1);
}

/// <summary>The colours of an image prepared for the magic wand: Oklab per pixel, and the sRGB values it came from.</summary>
/// <remarks>
/// Oklab is perceptually uniform: one tolerance selects about as much in dark areas as in light ones and in grey as in
/// saturated colours. Differences per RGB channel select far more in the shadows than one sees, and more in some hues than
/// in others.
/// </remarks>
public sealed class WandImage
{
    private readonly float[] _lab;

    /// <summary>Converts an image to Oklab.</summary>
    /// <param name="rgb">Pixels as interleaved R, G, B, sRGB 0 … 1, row by row; kept (not copied) for
    /// <see cref="MagicWand.Matte"/> and must not be changed afterwards.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <exception cref="ArgumentException"><paramref name="rgb"/> does not hold width × height × 3 values.</exception>
    public WandImage(float[] rgb, int width, int height)
    {
        if (width <= 0 || height <= 0 || rgb.Length != (long)width * height * 3)
            throw new ArgumentException($"{rgb.Length} values for {width} × {height}", nameof(rgb));
        (Width, Height) = (width, height);
        Rgb = rgb;
        _lab = new float[rgb.Length];
        Parallel.For(0, height, y =>
        {
            for (int x = 0, i = y * width * 3; x < width; x++, i += 3)
                (_lab[i], _lab[i + 1], _lab[i + 2]) = Oklab.FromSrgb(rgb[i], rgb[i + 1], rgb[i + 2]);
        });
    }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets the colours as interleaved L, a, b.</summary>
    internal float[] Lab => _lab;

    /// <summary>Gets the colours as given: interleaved R, G, B, sRGB 0 … 1.</summary>
    internal float[] Rgb { get; }
}

/// <summary>
/// Magic wand: selects the pixels whose colour is close to the clicked one, either the area connected to the click or
/// every such pixel; clicks add to or take away from the selection. See docs/KI-HINTERGRUND.md, „Zauberstab“.
/// </summary>
/// <remarks>
/// A selection is a value 0 … 1 per pixel (1 = selected): the clicks select whole pixels, values in between come from the
/// edge treatment (<see cref="Matte"/>, <see cref="Feather"/>). Every pixel is compared with the colour at the click (mean of
/// the sample square), not with its neighbours: comparing neighbours would creep through slow gradients into the whole image.
/// </remarks>
public static class MagicWand
{
    /// <summary>Tolerance that is preset: about what is still seen as "the same colour" with noise and soft shadows.</summary>
    public const double DefaultTolerance = 30;

    /// <summary>
    /// Largest Oklab distance a tolerance accepts: quadratic, so that low tolerances can be set finely. About 0.02 is the
    /// smallest visible difference (tolerance 14); 30 accepts 0.09, about a tenth of the way from black to white; 100 accepts
    /// 1, the distance from black to white, and so everything.
    /// </summary>
    /// <param name="tolerance">Tolerance 0 … 100 (clamped).</param>
    /// <returns>The distance.</returns>
    public static float Threshold(double tolerance)
    {
        var t = (float)(Math.Clamp(double.IsFinite(tolerance) ? tolerance : 0, 0, 100) / 100);
        return t * t;
    }

    /// <summary>The area one click selects.</summary>
    /// <param name="image">Colours of the image.</param>
    /// <param name="x">Clicked pixel; outside the image the area is empty.</param>
    /// <param name="y">Clicked pixel.</param>
    /// <param name="tolerance">0 … 100 (<see cref="Threshold"/>).</param>
    /// <param name="contiguous">Only pixels connected to the click by a path of accepted pixels (4 neighbours).</param>
    /// <param name="sample">Edge of the sample square (1, 3, 5 …); its mean colour is compared.</param>
    /// <returns>0 or 1 per pixel, row by row (a new array).</returns>
    public static float[] Area(WandImage image, int x, int y, double tolerance, bool contiguous, int sample)
    {
        int w = image.Width, h = image.Height;
        var result = new float[w * h];
        if (x < 0 || y < 0 || x >= w || y >= h) return result;
        var lab = image.Lab;

        // Colour of the click: mean over the sample square, as far as it lies in the image
        var r = Math.Clamp(sample, 1, 15) / 2;
        double sl = 0, sa = 0, sb = 0;
        var n = 0;
        for (var yy = Math.Max(0, y - r); yy <= Math.Min(h - 1, y + r); yy++)
        for (var xx = Math.Max(0, x - r); xx <= Math.Min(w - 1, x + r); xx++, n++)
        {
            var i = (yy * w + xx) * 3;
            (sl, sa, sb) = (sl + lab[i], sa + lab[i + 1], sb + lab[i + 2]);
        }
        float cl = (float)(sl / n), ca = (float)(sa / n), cb = (float)(sb / n);
        var limit = Threshold(tolerance);
        var limit2 = limit * limit;
        bool Accepts(int p)
        {
            float dl = lab[p * 3] - cl, da = lab[p * 3 + 1] - ca, db = lab[p * 3 + 2] - cb;
            return dl * dl + da * da + db * db <= limit2;
        }

        var seed = y * w + x;
        if (contiguous)
        {
            // Fill from the click; the clicked pixel always belongs to it, even if it differs from the mean of its square
            var stack = new Stack<int>();
            var seen = new bool[w * h];
            seen[seed] = true;
            result[seed] = 1;
            stack.Push(seed);
            while (stack.Count > 0)
            {
                var p = stack.Pop();
                int px = p % w, py = p / w;
                if (px > 0) Visit(p - 1);
                if (px < w - 1) Visit(p + 1);
                if (py > 0) Visit(p - w);
                if (py < h - 1) Visit(p + w);
            }

            void Visit(int q)
            {
                if (seen[q]) return;
                seen[q] = true;
                if (!Accepts(q)) return;
                result[q] = 1;
                stack.Push(q);
            }
        }
        else
        {
            Parallel.For(0, h, row =>
            {
                for (int i = row * w, end = i + w; i < end; i++)
                    if (Accepts(i)) result[i] = 1;
            });
            result[seed] = 1;
        }
        return result;
    }

    /// <summary>Combines a step's area with the selection so far.</summary>
    /// <param name="selection">Selection so far (not modified).</param>
    /// <param name="area">Area of the step; ignored for <see cref="WandOp.Invert"/>.</param>
    /// <param name="op">How to combine.</param>
    /// <returns>The new selection (a new array).</returns>
    public static float[] Combine(float[] selection, float[]? area, WandOp op)
    {
        var result = new float[selection.Length];
        switch (op)
        {
            case WandOp.New:
                Array.Copy(area!, result, result.Length);
                break;
            case WandOp.Add:
                for (var i = 0; i < result.Length; i++) result[i] = Math.Max(selection[i], area![i]);
                break;
            case WandOp.Subtract:
                for (var i = 0; i < result.Length; i++) result[i] = Math.Min(selection[i], 1 - area![i]);
                break;
            case WandOp.Invert:
                for (var i = 0; i < result.Length; i++) result[i] = 1 - selection[i];
                break;
        }
        return result;
    }

    /// <summary>The selection that a list of steps makes, starting from nothing selected.</summary>
    /// <param name="image">Colours of the image.</param>
    /// <param name="steps">The steps, oldest first.</param>
    /// <param name="toGrid">Converts a click position of a step to a pixel of <paramref name="image"/>.</param>
    /// <returns>0 or 1 per pixel (a new array).</returns>
    public static float[] Select(WandImage image, IReadOnlyList<WandStep> steps, Func<double, double, (int X, int Y)> toGrid)
    {
        var selection = new float[image.Width * image.Height];
        foreach (var step in steps) selection = Apply(image, selection, step, toGrid);
        return selection;
    }

    internal static float[] Apply(WandImage image, float[] selection, WandStep step, Func<double, double, (int X, int Y)> toGrid)
    {
        if (step.Op == WandOp.Invert) return Combine(selection, null, WandOp.Invert);
        if (!double.IsFinite(step.X) || !double.IsFinite(step.Y)) return step.Op == WandOp.New ? new float[selection.Length] : selection;
        var (x, y) = toGrid(step.X, step.Y);
        return Combine(selection, Area(image, x, y, step.Tolerance, step.Contiguous, step.Sample), step.Op);
    }

    /// <summary>The largest tolerance of the clicks among the steps (<see cref="DefaultTolerance"/> without clicks).</summary>
    /// <param name="steps">The steps of a selection.</param>
    /// <returns>Tolerance 0 … 100.</returns>
    public static double Tolerance(IReadOnlyList<WandStep> steps) =>
        steps.Where(s => s.Op != WandOp.Invert).Select(s => s.Tolerance).DefaultIfEmpty(DefaultTolerance).Max();

    /// <summary>
    /// Softens the edge of a selection over a given width: across a straight border the value falls from 1 to 0 over exactly
    /// that many pixels, half inside and half outside, in a smooth S-curve. The image border is no edge of the selection.
    /// </summary>
    /// <param name="selection">0 … 1 per pixel (not modified).</param>
    /// <param name="width">Image width in pixels.</param>
    /// <param name="height">Image height in pixels.</param>
    /// <param name="edge">Width of the soft edge in pixels; below 1 the selection is returned unchanged.</param>
    /// <returns>The softened selection (a new array), or <paramref name="selection"/> itself.</returns>
    /// <remarks>
    /// The selection is blurred with a triangle kernel of the given total width (two box filters of half the width, along rows
    /// and columns; the image continues with its edge values). A blur weighs areas: a single pixel left out by noise in the
    /// background stays a dent of (2 / width)² instead of growing a soft edge of its own – softening by the distance to the
    /// border did that and turned every such pixel into a half-transparent spot as wide as the edge (No. 136). Corners are rounded and
    /// parts much thinner than the edge fade, as expected of a soft edge. Row and column variances are equal, so the visible
    /// width hardly depends on the direction of the border.
    /// </remarks>
    public static float[] Feather(float[] selection, int width, int height, double edge)
    {
        if (!(edge >= 1)) return selection;
        var box = edge / 2;
        var a = (float[])selection.Clone();
        var b = new float[a.Length];
        BoxRows(a, b, width, height, box);
        BoxRows(b, a, width, height, box);
        Transpose(a, b, width, height);
        BoxRows(b, a, height, width, box);
        BoxRows(a, b, height, width, box);
        Transpose(b, a, height, width);
        for (var i = 0; i < a.Length; i++) a[i] = Math.Clamp(a[i], 0, 1);
        return a;
    }

    /// <summary>
    /// Mean over a box of <paramref name="length"/> pixels (also fractional) around every pixel of each row, with the pixels
    /// as constant over their width and the row continued with its first and last value.
    /// </summary>
    private static void BoxRows(float[] source, float[] target, int width, int height, double length)
    {
        var half = length / 2;
        Parallel.For(0, height, () => new double[width + 1], (y, _, sum) =>
        {
            var row = y * width;
            sum[0] = 0;
            for (var x = 0; x < width; x++) sum[x + 1] = sum[x] + source[row + x];
            // Integral of the row from the left edge of pixel 0 to position u (pixel x covers u = x … x + 1)
            double Integral(double u)
            {
                if (u <= 0) return source[row] * u;
                if (u >= width) return sum[width] + source[row + width - 1] * (u - width);
                var k = (int)u;
                return sum[k] + source[row + k] * (u - k);
            }
            for (var x = 0; x < width; x++)
            {
                var centre = x + 0.5;
                target[row + x] = (float)((Integral(centre + half) - Integral(centre - half)) / length);
            }
            return sum;
        }, _ => { });
    }

    private static void Transpose(float[] source, float[] target, int width, int height)
    {
        const int tile = 32;
        Parallel.For(0, (height + tile - 1) / tile, ty =>
        {
            int y0 = ty * tile, y1 = Math.Min(height, y0 + tile);
            for (var x0 = 0; x0 < width; x0 += tile)
            {
                var x1 = Math.Min(width, x0 + tile);
                for (var y = y0; y < y1; y++)
                for (var x = x0; x < x1; x++)
                    target[x * height + y] = source[y * width + x];
            }
        });
    }

    // Matte: window around an edge pixel in which background and subject colour are looked up, and the contrast between them
    // (in multiples of the tolerance's distance) from which on the edge follows the colours: below MatteTrustFrom the share
    // of selected neighbours, from MatteTrustFull on the colours alone
    private const int MatteRadius = 3;
    private const float MatteTrustFrom = 1.5f, MatteTrustFull = 3f;
    private const float MatteMinLimit = 0.02f;   // about the smallest visible Oklab difference

    /// <summary>
    /// Gives the edge of a selection the share of background that the colours of the image show there, so that the
    /// refinement at the edges of the photo (<see cref="Ai.BackgroundRemover.Compose"/>) cuts as sharply as the photo is.
    /// </summary>
    /// <param name="selection">0 or 1 per pixel of <paramref name="image"/> (from <see cref="Select"/>; not modified).</param>
    /// <param name="image">Colours the selection was computed on.</param>
    /// <param name="tolerance">Tolerance of the clicks (<see cref="Tolerance(IReadOnlyList{WandStep})"/>): what differs from the
    /// background by little more than it counts as noise, not as an edge.</param>
    /// <returns>0 … 1 per pixel (a new array): 0 or 1 away from the edge, in between at it.</returns>
    /// <exception cref="ArgumentException">The selection has another size than the image.</exception>
    /// <remarks>
    /// <para>The pixels on both sides of the border (3 × 3 neighbourhood mixed) are edge pixels. For each, the local background
    /// colour B is the mean of the selected pixels within <see cref="MatteRadius"/>, the subject colour F the mean of the
    /// unselected pixels there that differ most from B (at least three quarters of the largest difference: the core of a
    /// stroke, or its darkest pixels where a stroke is thinner than the edge). The share of background is where the pixel's
    /// colour lies on the line from F to B (sRGB, the space of the refinement): an anti-aliased pixel of text that is 30 %
    /// background gets 0.3.</para>
    /// <para>The refinement fits the selection linearly to the colours of the photo; a selection that is 1 or 0 at the mixed
    /// pixels – or a spatial average there – does not fit, and the refinement spread the error as a bright veil about
    /// 18 pixels wide around dark text on a 24-megapixel photo, also with a soft edge of 0 (No. 137). With shares that match
    /// the colours, the cut follows the photo at full resolution and the veil is gone.</para>
    /// <para>Where F differs from B by little more than the tolerance, the unselected pixels are noise or a gradient, not
    /// an edge: there the share of selected pixels in the 3 × 3 neighbourhood is taken, which keeps single noise pixels that
    /// the wand left out faint. Between <see cref="MatteTrustFrom"/> and <see cref="MatteTrustFull"/> times the tolerance's
    /// distance the two are blended.</para>
    /// </remarks>
    public static float[] Matte(float[] selection, WandImage image, double tolerance)
    {
        int w = image.Width, h = image.Height;
        if (selection.Length != w * h) throw new ArgumentException($"{selection.Length} ≠ {w * h}", nameof(selection));
        var lab = image.Lab;
        var rgb = image.Rgb;
        var limit = Math.Max(Threshold(tolerance), MatteMinLimit);
        var result = new float[w * h];
        Parallel.For(0, h, y =>
        {
            int y0 = Math.Max(0, y - 1), y1 = Math.Min(h - 1, y + 1);
            int wy0 = Math.Max(0, y - MatteRadius), wy1 = Math.Min(h - 1, y + MatteRadius);
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                int x0 = Math.Max(0, x - 1), x1 = Math.Min(w - 1, x + 1);
                int selected = 0, n = 0;
                for (var yy = y0; yy <= y1; yy++)
                for (var xx = x0; xx <= x1; xx++, n++)
                    if (selection[yy * w + xx] >= 0.5f) selected++;
                if (selected == 0 || selected == n)
                {
                    result[i] = selected == 0 ? 0 : 1;
                    continue;
                }
                var share = selected / (float)n;

                // Background: mean of the selected pixels around
                int wx0 = Math.Max(0, x - MatteRadius), wx1 = Math.Min(w - 1, x + MatteRadius);
                double bL = 0, bA = 0, bB = 0, bR = 0, bG = 0, bBl = 0;
                int bn = 0;
                for (var yy = wy0; yy <= wy1; yy++)
                for (var xx = wx0; xx <= wx1; xx++)
                {
                    var j = yy * w + xx;
                    if (selection[j] < 0.5f) continue;
                    var k = j * 3;
                    (bL, bA, bB) = (bL + lab[k], bA + lab[k + 1], bB + lab[k + 2]);
                    (bR, bG, bBl) = (bR + rgb[k], bG + rgb[k + 1], bBl + rgb[k + 2]);
                    bn++;
                }
                (bL, bA, bB, bR, bG, bBl) = (bL / bn, bA / bn, bB / bn, bR / bn, bG / bn, bBl / bn);

                // Subject: the unselected pixels around that differ most from the background
                double most = 0;
                for (var yy = wy0; yy <= wy1; yy++)
                for (var xx = wx0; xx <= wx1; xx++)
                {
                    var j = yy * w + xx;
                    if (selection[j] >= 0.5f) continue;
                    var d = Distance2(lab, j * 3, bL, bA, bB);
                    if (d > most) most = d;
                }
                var cut = most * (0.75 * 0.75);
                double fL = 0, fA = 0, fB = 0, fR = 0, fG = 0, fBl = 0;
                var fn = 0;
                for (var yy = wy0; yy <= wy1; yy++)
                for (var xx = wx0; xx <= wx1; xx++)
                {
                    var j = yy * w + xx;
                    if (selection[j] >= 0.5f || Distance2(lab, j * 3, bL, bA, bB) < cut) continue;
                    var k = j * 3;
                    (fL, fA, fB) = (fL + lab[k], fA + lab[k + 1], fB + lab[k + 2]);
                    (fR, fG, fBl) = (fR + rgb[k], fG + rgb[k + 1], fBl + rgb[k + 2]);
                    fn++;
                }
                (fL, fA, fB, fR, fG, fBl) = (fL / fn, fA / fn, fB / fn, fR / fn, fG / fn, fBl / fn);

                var contrast = Math.Sqrt((fL - bL) * (fL - bL) + (fA - bA) * (fA - bA) + (fB - bB) * (fB - bB)) / limit;
                var trust = (float)Math.Clamp((contrast - MatteTrustFrom) / (MatteTrustFull - MatteTrustFrom), 0, 1);
                double uR = bR - fR, uG = bG - fG, uB = bBl - fBl;
                var length = uR * uR + uG * uG + uB * uB;
                if (trust <= 0 || length < 1e-8)
                {
                    result[i] = share;
                    continue;
                }
                var o = i * 3;
                var background = (float)Math.Clamp(((rgb[o] - fR) * uR + (rgb[o + 1] - fG) * uG + (rgb[o + 2] - fBl) * uB) / length, 0, 1);
                result[i] = trust * background + (1 - trust) * share;
            }
        });
        return result;
    }

    private static double Distance2(float[] lab, int k, double l, double a, double b)
    {
        double dl = lab[k] - l, da = lab[k + 1] - a, db = lab[k + 2] - b;
        return dl * dl + da * da + db * db;
    }

    // A pixel counts as a mix of two background colours when it is no further from the line between them than this (sRGB)
    private const float SeamDistance = 0.02f, SeamShare = 0.15f;

    /// <summary>
    /// Closes the thin seams between selected areas of different colour: pixels that no click selected because their colour is
    /// a mix of the two backgrounds beside them.
    /// </summary>
    /// <param name="selection">0 or 1 per pixel of <paramref name="image"/> (not modified).</param>
    /// <param name="image">Colours the selection was computed on.</param>
    /// <returns>The selection with the seams (a new array).</returns>
    /// <exception cref="ArgumentException">The selection has another size than the image.</exception>
    /// <remarks>
    /// Between a white background and the shadow next to it lies a line of light grey pixels that is too far from both clicks.
    /// Left out, it counts as subject and stays visible as a thin line up to 12 % opaque (No. 138). A pixel is closed when,
    /// along a row, a column or a diagonal, selected pixels lie on both sides within <see cref="MatteRadius"/> and its colour
    /// lies on the line between their colours. A thin dark stroke between two white areas does not, and stays. With a single
    /// click nothing changes in practice: a mix of two colours within its tolerance is within it as well.
    /// </remarks>
    public static float[] CloseSeams(float[] selection, WandImage image)
    {
        int w = image.Width, h = image.Height;
        if (selection.Length != w * h) throw new ArgumentException($"{selection.Length} ≠ {w * h}", nameof(selection));
        var rgb = image.Rgb;
        var result = (float[])selection.Clone();
        Parallel.For(0, h, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                if (selection[i] >= 0.5f) continue;
                if (Between(1, 0) || Between(0, 1) || Between(1, 1) || Between(1, -1)) result[i] = 1;

                bool Between(int dx, int dy) =>
                    Nearest(dx, dy) is >= 0 and var a && Nearest(-dx, -dy) is >= 0 and var b && IsMix(rgb, i * 3, a * 3, b * 3);

                // The nearest selected pixel in a direction, -1 for none within the radius
                int Nearest(int dx, int dy)
                {
                    for (var d = 1; d <= MatteRadius; d++)
                    {
                        int xx = x + d * dx, yy = y + d * dy;
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h) return -1;
                        if (selection[yy * w + xx] >= 0.5f) return yy * w + xx;
                    }
                    return -1;
                }
            }
        });
        return result;
    }

    /// <summary>Whether colour <paramref name="k"/> lies on the line between the colours <paramref name="a"/> and <paramref name="b"/>.</summary>
    private static bool IsMix(float[] rgb, int k, int a, int b)
    {
        double length = 0, along = 0;
        for (var c = 0; c < 3; c++)
        {
            double d = rgb[b + c] - rgb[a + c];
            length += d * d;
            along += (rgb[k + c] - rgb[a + c]) * d;
        }
        var t = length > 0 ? Math.Clamp(along / length, 0, 1) : 0;
        double off = 0;
        for (var c = 0; c < 3; c++)
        {
            var d = rgb[k + c] - (rgb[a + c] + t * (rgb[b + c] - rgb[a + c]));
            off += d * d;
        }
        return Math.Sqrt(off) <= SeamDistance + SeamShare * Math.Sqrt(length);
    }

    private const int InnerWeight = 50;   // a selected pixel surrounded by selected ones, against one at an edge (Merge)

    /// <summary>
    /// The edge of several selections that all become background (removed one after the other in one background step): the
    /// same as if they had been selected at once, but each keeps the width of its soft edge where it meets what stays.
    /// </summary>
    /// <param name="parts">The selections, oldest first: their pixels, 0 or 1 (<see cref="Select"/>), and the width of their
    /// soft edge in pixels of the grid (0 = hard; below 1 counts as 1).</param>
    /// <param name="image">Colours the selections were computed on.</param>
    /// <param name="tolerance">Largest tolerance of the clicks of all selections (<see cref="Tolerance"/>).</param>
    /// <returns>The share of background per pixel, and the soft edges for <see cref="Ai.BackgroundRemover.Compose"/> (null if
    /// every selection has a hard edge). New arrays; the inputs are not modified.</returns>
    /// <exception cref="ArgumentException">No selection, or one has another size than the image.</exception>
    /// <remarks>
    /// <para>The edge is computed once for the whole removed area (<see cref="CloseSeams"/>, <see cref="Matte"/>). Computed
    /// for each selection on its own, pixels between two removed areas would stay half visible, and the edge pixels of the
    /// subject that a later click happens to select would be cut away instead of getting their share.</para>
    /// <para>With different soft edges the whole area is softened with each width, and at each pixel the results are mixed in
    /// proportion to how many selected pixels of each width lie around, within the reach of the widest one. Softening each
    /// selection on its own would run its soft edge out towards the area removed before as well: a shadow removed with a
    /// soft edge would stay half visible as a strip along the former border to the white. Pixels inside a selection count
    /// far more than those at its edge: a click also selects a thin line of mixed pixels along the edge of another object,
    /// and that line must not soften it. Away from the other selections the result is that of the selection alone (No. 138).</para>
    /// </remarks>
    public static (float[] Edge, float[]? Soft) Merge(IReadOnlyList<(float[] Selection, double Feather)> parts, WandImage image, double tolerance)
    {
        int w = image.Width, h = image.Height, n = w * h;
        if (parts.Count == 0 || parts.Any(p => p.Selection.Length != n)) throw new ArgumentException($"{parts.Count} × {n}", nameof(parts));
        static float[] Either(IEnumerable<float[]> selections) => selections.Aggregate((a, b) => a.Zip(b, Math.Max).ToArray());
        var edge = Matte(CloseSeams(Either(parts.Select(p => p.Selection)), image), image, tolerance);

        // One group per width of soft edge: what is selected with it, and the whole area softened with it
        var groups = parts.GroupBy(p => p.Feather > 0 ? Math.Max(1, p.Feather) : 0)
            .Select(g => (Width: g.Key, Selection: Either(g.Select(p => p.Selection)), Edge: g.Key > 0 ? Feather(edge, w, h, g.Key) : edge))
            .ToArray();
        if (groups.Length == 1) return (groups[0].Edge, groups[0].Width > 0 ? groups[0].Edge : null);

        var radius = Math.Max(MatteRadius, (int)Math.Ceiling(groups.Max(g => g.Width) / 2) + 1);
        var weights = groups.Select(g => Weights(g.Selection, w, h)).ToArray();
        var mixed = new float[n];
        var soft = new float[n];
        Parallel.For(0, h, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                double all = 0, softened = 0, sum = 0;
                for (var g = 0; g < groups.Length; g++)
                {
                    double weight = InWindow(weights[g], x, y, radius, w, h);
                    all += weight;
                    sum += weight * groups[g].Edge[i];
                    if (groups[g].Width > 0) softened += weight;
                }
                if (all <= 0)
                {
                    mixed[i] = edge[i];   // nothing selected within reach: no edge here
                    continue;
                }
                mixed[i] = (float)(sum / all);
                soft[i] = Ai.BackgroundRemover.SoftMark(mixed[i], softened / all);
            }
        });
        return (mixed, soft);
    }

    /// <summary>
    /// Summed-area table of the selected pixels, those surrounded by selected ones counting <see cref="InnerWeight"/> times:
    /// [y · (width + 1) + x] = sum above and to the left.
    /// </summary>
    private static int[] Weights(float[] selection, int width, int height)
    {
        var stride = width + 1;
        var table = new int[stride * (height + 1)];
        for (var y = 0; y < height; y++)
        {
            var row = 0;
            for (var x = 0; x < width; x++)
            {
                if (selection[y * width + x] >= 0.5f) row += IsInner(x, y) ? InnerWeight : 1;
                table[(y + 1) * stride + x + 1] = table[y * stride + x + 1] + row;
            }
        }
        return table;

        bool IsInner(int x, int y)
        {
            for (var yy = Math.Max(0, y - 1); yy <= Math.Min(height - 1, y + 1); yy++)
            for (var xx = Math.Max(0, x - 1); xx <= Math.Min(width - 1, x + 1); xx++)
                if (selection[yy * width + xx] < 0.5f) return false;
            return true;
        }
    }

    /// <summary>Sum of a table from <see cref="Weights"/> in the square of the given radius around a pixel (clipped at the image border).</summary>
    private static int InWindow(int[] table, int x, int y, int radius, int width, int height)
    {
        var stride = width + 1;
        int left = Math.Max(0, x - radius), right = Math.Min(width - 1, x + radius) + 1;
        int top = Math.Max(0, y - radius) * stride, bottom = (Math.Min(height - 1, y + radius) + 1) * stride;
        return table[bottom + right] - table[bottom + left] - table[top + right] + table[top + left];
    }
}

/// <summary>
/// Computes the selection of a list of wand steps again and again on the same image, building on the previous result:
/// a new click or a changed setting of the last one computes only that step.
/// </summary>
/// <param name="image">Colours of the image.</param>
/// <param name="toGrid">Converts a click position to a pixel of <paramref name="image"/>.</param>
/// <remarks>Thread-safe: one computation at a time.</remarks>
public sealed class WandSelector(WandImage image, Func<double, double, (int X, int Y)> toGrid)
{
    private readonly Lock _lock = new();
    private (WandStep[] Steps, float[] Selection)? _last, _beforeLast;

    /// <summary>Gets the colours the selections are computed on.</summary>
    public WandImage Image => image;

    /// <summary>The selection of a list of steps (as <see cref="MagicWand.Select"/>).</summary>
    /// <param name="steps">The steps, oldest first.</param>
    /// <returns>0 or 1 per pixel; must not be modified (it is kept for the next call).</returns>
    public float[] Select(IReadOnlyList<WandStep> steps)
    {
        lock (_lock)
        {
            var wanted = steps.ToArray();
            if (Matches(_last, wanted, wanted.Length)) return _last!.Value.Selection;
            float[] start;
            int from;
            if (wanted.Length > 0 && Matches(_last, wanted, wanted.Length - 1)) (start, from) = (_last!.Value.Selection, wanted.Length - 1);
            else if (wanted.Length > 0 && Matches(_beforeLast, wanted, wanted.Length - 1)) (start, from) = (_beforeLast!.Value.Selection, wanted.Length - 1);
            else
            {
                // From the beginning; keep the state before the last step, so that changing it again is quick
                (start, from) = (new float[image.Width * image.Height], 0);
                for (; from < wanted.Length - 1; from++) start = MagicWand.Apply(image, start, wanted[from], toGrid);
                _beforeLast = (wanted[..from], start);
            }
            var selection = start;
            for (var i = from; i < wanted.Length; i++) selection = MagicWand.Apply(image, selection, wanted[i], toGrid);
            if (from == wanted.Length - 1 && !ReferenceEquals(start, _beforeLast?.Selection)) _beforeLast = (wanted[..from], start);
            _last = (wanted, selection);
            return selection;
        }
    }

    private static bool Matches((WandStep[] Steps, float[] Selection)? cached, WandStep[] wanted, int count) =>
        cached is { } c && c.Steps.Length == count && c.Steps.AsSpan().SequenceEqual(wanted.AsSpan(0, count));
}
