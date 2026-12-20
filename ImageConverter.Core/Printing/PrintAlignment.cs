namespace ImageConverter.Core.Printing;

/// <summary>
/// Centres the images of a page relative to each other: images side by side on a common horizontal centre line (an image
/// that is less high sits in the middle of the higher one next to it), images one above the other on a common vertical
/// centre line (a narrow image in the middle below a wide one). Where the group sits on the page is not changed.
/// </summary>
/// <remarks>
/// The group is split along its straight gaps: columns are separated by a gap of at least the image gap running through the
/// whole group from top to bottom, rows by one running from left to right. Columns and rows together form cells; every cell
/// is aligned within itself first (recursively), then centred in the width of its column and the height of its row. A cell
/// never leaves its column and row, so every gap between images stays at least as large as before, and every straight cut
/// of a cut-friendly page remains possible. A group without such a gap (possible with dense packing) stays as packed.
/// </remarks>
internal static class PrintAlignment
{
    private const double Eps = 1e-6;

    /// <summary>Returns the placements of a page centred relative to each other.</summary>
    /// <param name="page">Placements of one page.</param>
    /// <param name="gap">Minimum gap between two images in millimetres; a column or row boundary needs at least this much.</param>
    /// <param name="horizontally">Images one above the other on a common vertical centre line.</param>
    /// <param name="vertically">Images side by side on a common horizontal centre line.</param>
    /// <returns>The placements in the same order, moved where necessary.</returns>
    public static List<Placement> Centre(IReadOnlyList<Placement> page, double gap, bool horizontally, bool vertically)
    {
        var p = page.ToArray();
        if (p.Length > 1 && (horizontally || vertically))
            Align(p, Enumerable.Range(0, p.Length).ToList(), Math.Max(0, gap), horizontally, vertically);
        return p.ToList();
    }

    private static void Align(Placement[] p, List<int> group, double gap, bool horizontally, bool vertically)
    {
        if (group.Count < 2) return;
        var columns = Split(group, gap, i => (p[i].X, p[i].X + p[i].Width));
        var rows = Split(group, gap, i => (p[i].Y, p[i].Y + p[i].Height));
        if (columns.Count < 2 && rows.Count < 2) return;   // no straight gap through the group

        var rowOf = new Dictionary<int, int>();
        for (var r = 0; r < rows.Count; r++)
            foreach (var i in rows[r]) rowOf[i] = r;
        var rowExtents = rows.Select(r => Extent(r, i => (p[i].Y, p[i].Y + p[i].Height))).ToList();

        foreach (var column in columns)
        {
            var (left, right) = Extent(column, i => (p[i].X, p[i].X + p[i].Width));
            foreach (var cell in column.GroupBy(i => rowOf[i]))
            {
                var members = cell.ToList();
                Align(p, members, gap, horizontally, vertically);

                var (top, bottom) = rowExtents[cell.Key];
                var (cl, cr) = Extent(members, i => (p[i].X, p[i].X + p[i].Width));
                var (ct, cb) = Extent(members, i => (p[i].Y, p[i].Y + p[i].Height));
                var dx = horizontally ? left + (right - left - (cr - cl)) / 2 - cl : 0;
                var dy = vertically ? top + (bottom - top - (cb - ct)) / 2 - ct : 0;
                if (Math.Abs(dx) < Eps && Math.Abs(dy) < Eps) continue;
                foreach (var i in members) p[i] = p[i] with { X = p[i].X + dx, Y = p[i].Y + dy };
            }
        }
    }

    /// <summary>Splits a group into runs along one axis that are separated by at least <paramref name="gap"/>.</summary>
    private static List<List<int>> Split(List<int> group, double gap, Func<int, (double Start, double End)> span)
    {
        var runs = new List<List<int>>();
        var end = double.NegativeInfinity;
        foreach (var i in group.OrderBy(i => span(i).Start))
        {
            var (s, e) = span(i);
            if (runs.Count == 0 || s >= end + gap - Eps) { runs.Add([]); end = e; }
            else end = Math.Max(end, e);
            runs[^1].Add(i);
        }
        return runs;
    }

    private static (double Start, double End) Extent(IEnumerable<int> members, Func<int, (double Start, double End)> span)
    {
        var (start, end) = (double.PositiveInfinity, double.NegativeInfinity);
        foreach (var i in members)
        {
            var (s, e) = span(i);
            (start, end) = (Math.Min(start, s), Math.Max(end, e));
        }
        return (start, end);
    }
}
