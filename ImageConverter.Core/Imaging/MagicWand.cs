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

/// <summary>The colours of an image prepared for the magic wand: Oklab per pixel.</summary>
/// <remarks>
/// Oklab is perceptually uniform: one tolerance selects about as much in dark areas as in light ones and in grey as in
/// saturated colours. Differences per RGB channel select far more in the shadows than one sees, and more in some hues than
/// in others.
/// </remarks>
public sealed class WandImage
{
    private readonly float[] _lab;

    /// <summary>Converts an image to Oklab.</summary>
    /// <param name="rgb">Pixels as interleaved R, G, B, sRGB 0 … 1, row by row.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <exception cref="ArgumentException"><paramref name="rgb"/> does not hold width × height × 3 values.</exception>
    public WandImage(float[] rgb, int width, int height)
    {
        if (width <= 0 || height <= 0 || rgb.Length != (long)width * height * 3)
            throw new ArgumentException($"{rgb.Length} values for {width} × {height}", nameof(rgb));
        (Width, Height) = (width, height);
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
}

/// <summary>
/// Magic wand: selects the pixels whose colour is close to the clicked one, either the area connected to the click or
/// every such pixel; clicks add to or take away from the selection. See docs/KI-HINTERGRUND.md, „Zauberstab“.
/// </summary>
/// <remarks>
/// A selection is a value 0 … 1 per pixel (1 = selected); in between only at a smoothed edge. Every pixel is compared with
/// the colour at the click (mean of the sample square), not with its neighbours: comparing neighbours would creep through
/// slow gradients into the whole image.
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
    /// <param name="smooth">Smooths the jagged edge: pixels at the edge get the share of selected pixels around them (3 × 3).</param>
    /// <returns>0 … 1 per pixel, row by row (a new array).</returns>
    public static float[] Area(WandImage image, int x, int y, double tolerance, bool contiguous, int sample, bool smooth)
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
        return smooth ? Smooth(result, w, h) : result;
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
    /// <param name="smooth">Smooth edges (<see cref="Area"/>).</param>
    /// <returns>0 … 1 per pixel (a new array).</returns>
    public static float[] Select(WandImage image, IReadOnlyList<WandStep> steps, Func<double, double, (int X, int Y)> toGrid, bool smooth)
    {
        var selection = new float[image.Width * image.Height];
        foreach (var step in steps) selection = Apply(image, selection, step, toGrid, smooth);
        return selection;
    }

    internal static float[] Apply(WandImage image, float[] selection, WandStep step, Func<double, double, (int X, int Y)> toGrid, bool smooth)
    {
        if (step.Op == WandOp.Invert) return Combine(selection, null, WandOp.Invert);
        if (!double.IsFinite(step.X) || !double.IsFinite(step.Y)) return step.Op == WandOp.New ? new float[selection.Length] : selection;
        var (x, y) = toGrid(step.X, step.Y);
        return Combine(selection, Area(image, x, y, step.Tolerance, step.Contiguous, step.Sample, smooth), step.Op);
    }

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

    /// <summary>Share of selected pixels in the 3 × 3 square, for the pixels where it is mixed (the edge).</summary>
    private static float[] Smooth(float[] binary, int w, int h)
    {
        var result = (float[])binary.Clone();
        Parallel.For(0, h, y =>
        {
            int y0 = Math.Max(0, y - 1), y1 = Math.Min(h - 1, y + 1);
            for (var x = 0; x < w; x++)
            {
                int x0 = Math.Max(0, x - 1), x1 = Math.Min(w - 1, x + 1);
                float sum = 0;
                var n = 0;
                for (var yy = y0; yy <= y1; yy++)
                for (var xx = x0; xx <= x1; xx++, n++)
                    sum += binary[yy * w + xx];
                if (sum > 0 && sum < n) result[y * w + x] = sum / n;
            }
        });
        return result;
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
    private (WandStep[] Steps, bool Smooth, float[] Selection)? _last, _beforeLast;

    /// <summary>Gets the colours the selections are computed on.</summary>
    public WandImage Image => image;

    /// <summary>The selection of a list of steps (as <see cref="MagicWand.Select"/>).</summary>
    /// <param name="steps">The steps, oldest first.</param>
    /// <param name="smooth">Smooth edges.</param>
    /// <returns>0 … 1 per pixel; must not be modified (it is kept for the next call).</returns>
    public float[] Select(IReadOnlyList<WandStep> steps, bool smooth)
    {
        lock (_lock)
        {
            var wanted = steps.ToArray();
            if (Matches(_last, wanted, wanted.Length, smooth)) return _last!.Value.Selection;
            float[] start;
            int from;
            if (wanted.Length > 0 && Matches(_last, wanted, wanted.Length - 1, smooth)) (start, from) = (_last!.Value.Selection, wanted.Length - 1);
            else if (wanted.Length > 0 && Matches(_beforeLast, wanted, wanted.Length - 1, smooth)) (start, from) = (_beforeLast!.Value.Selection, wanted.Length - 1);
            else
            {
                // From the beginning; keep the state before the last step, so that changing it again is quick
                (start, from) = (new float[image.Width * image.Height], 0);
                for (; from < wanted.Length - 1; from++) start = MagicWand.Apply(image, start, wanted[from], toGrid, smooth);
                _beforeLast = (wanted[..from], smooth, start);
            }
            var selection = start;
            for (var i = from; i < wanted.Length; i++) selection = MagicWand.Apply(image, selection, wanted[i], toGrid, smooth);
            if (from == wanted.Length - 1 && !ReferenceEquals(start, _beforeLast?.Selection)) _beforeLast = (wanted[..from], smooth, start);
            _last = (wanted, smooth, selection);
            return selection;
        }
    }

    private static bool Matches((WandStep[] Steps, bool Smooth, float[] Selection)? cached, WandStep[] wanted, int count, bool smooth) =>
        cached is { } c && c.Smooth == smooth && c.Steps.Length == count && c.Steps.AsSpan().SequenceEqual(wanted.AsSpan(0, count));
}
