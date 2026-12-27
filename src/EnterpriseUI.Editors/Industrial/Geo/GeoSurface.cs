namespace EnterpriseUI.Editors.Industrial;

/// <summary>A regular lattice of values over a geographic extent; row 0 is the southern edge, column 0 the western edge.</summary>
public sealed class GeoGrid
{
    private readonly double[] _values;

    public GeoGrid(GeoBounds extent, int columns, int rows)
    {
        if (extent.IsEmpty) throw new ArgumentException("The extent must not be empty.", nameof(extent));
        if (columns < 2 || rows < 2) throw new ArgumentOutOfRangeException(nameof(columns), "A grid needs at least two columns and two rows.");
        Extent = extent;
        Columns = columns;
        Rows = rows;
        _values = new double[columns * rows];
        for (var i = 0; i < _values.Length; i++) _values[i] = double.NaN;
    }

    public GeoBounds Extent { get; }
    public int Columns { get; }
    public int Rows { get; }

    /// <summary>Spacing between nodes in degrees.</summary>
    public double LongitudeStep => Extent.LongitudeSpan / (Columns - 1);

    public double LatitudeStep => Extent.LatitudeSpan / (Rows - 1);

    /// <summary>Value at a node; NaN marks missing data.</summary>
    public double this[int column, int row]
    {
        get => _values[row * Columns + column];
        set => _values[row * Columns + column] = value;
    }

    public GeoPoint NodeAt(int column, int row) => new(Extent.MinLatitude + row * LatitudeStep, Extent.MinLongitude + column * LongitudeStep);

    public bool TryGetRange(out double minimum, out double maximum)
    {
        minimum = double.MaxValue;
        maximum = double.MinValue;
        foreach (var v in _values)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) continue;
            if (v < minimum) minimum = v;
            if (v > maximum) maximum = v;
        }

        return minimum <= maximum;
    }

    /// <summary>Bilinear value at a position, or null outside the grid or next to missing data.</summary>
    public double? Sample(GeoPoint p)
    {
        if (!Extent.Contains(p)) return null;
        var fx = (p.Longitude - Extent.MinLongitude) / LongitudeStep;
        var fy = (p.Latitude - Extent.MinLatitude) / LatitudeStep;
        var c = Math.Min(Columns - 2, (int)Math.Floor(fx));
        var r = Math.Min(Rows - 2, (int)Math.Floor(fy));
        var tx = fx - c;
        var ty = fy - r;
        var v00 = this[c, r];
        var v10 = this[c + 1, r];
        var v01 = this[c, r + 1];
        var v11 = this[c + 1, r + 1];
        if (double.IsNaN(v00) || double.IsNaN(v10) || double.IsNaN(v01) || double.IsNaN(v11)) return null;
        return v00 * (1 - tx) * (1 - ty) + v10 * tx * (1 - ty) + v01 * (1 - tx) * ty + v11 * tx * ty;
    }

    /// <summary>Builds a grid by evaluating a function at every node.</summary>
    public static GeoGrid FromFunction(GeoBounds extent, int columns, int rows, Func<GeoPoint, double> function)
    {
        var grid = new GeoGrid(extent, columns, rows);
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < columns; c++)
                grid[c, r] = function(grid.NodeAt(c, r));
        return grid;
    }

    /// <summary>Interpolates scattered measurements (for example well tops) with inverse distance weighting.</summary>
    public static GeoGrid FromSamples(IEnumerable<(GeoPoint Location, double Value)> samples, GeoBounds extent, int columns, int rows, double power = 2)
    {
        var list = samples.Where(s => !double.IsNaN(s.Value)).ToList();
        var grid = new GeoGrid(extent, columns, rows);
        if (list.Count == 0) return grid;
        var cosLat = Math.Cos(extent.Center.Latitude * Math.PI / 180);
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < columns; c++)
            {
                var node = grid.NodeAt(c, r);
                double sum = 0, weights = 0;
                var exact = double.NaN;
                foreach (var (loc, value) in list)
                {
                    var dx = (loc.Longitude - node.Longitude) * cosLat;
                    var dy = loc.Latitude - node.Latitude;
                    var d2 = dx * dx + dy * dy;
                    if (d2 < 1e-18) { exact = value; break; }
                    var w = 1 / Math.Pow(d2, power / 2);
                    sum += w * value;
                    weights += w;
                }

                grid[c, r] = double.IsNaN(exact) ? sum / weights : exact;
            }
        }

        return grid;
    }
}

public sealed record GeoContourLine(double Level, IReadOnlyList<GeoPoint> Points, bool IsClosed);

/// <summary>Traces isolines through a <see cref="GeoGrid"/> with marching squares.</summary>
public static class GeoContourGenerator
{
    /// <summary>Round contour levels: multiples of a 1, 2, 2.5 or 5 step so that at most about <paramref name="maxCount"/> levels fall inside the range.</summary>
    public static IReadOnlyList<double> NiceLevels(double minimum, double maximum, int maxCount = 10)
    {
        var levels = new List<double>();
        if (!(maximum > minimum) || maxCount < 1) return levels;
        var raw = (maximum - minimum) / maxCount;
        var pow = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var m = raw / pow;
        var step = (m <= 1 ? 1 : m <= 2 ? 2 : m <= 2.5 ? 2.5 : m <= 5 ? 5 : 10) * pow;
        var first = Math.Ceiling(minimum / step) * step;
        for (var v = first; v < maximum + step * 1e-9; v += step) levels.Add(Math.Round(v / step) * step);
        return levels;
    }

    public static IReadOnlyList<GeoContourLine> Generate(GeoGrid grid, IEnumerable<double> levels)
    {
        var result = new List<GeoContourLine>();
        foreach (var level in levels) result.AddRange(Trace(grid, level));
        return result;
    }

    private readonly record struct Segment(int EdgeA, int EdgeB, GeoPoint A, GeoPoint B);

    private static IEnumerable<GeoContourLine> Trace(GeoGrid g, double level)
    {
        var cols = g.Columns;
        var segments = new List<Segment>();

        GeoPoint Lerp(int c0, int r0, int c1, int r1)
        {
            var v0 = g[c0, r0];
            var v1 = g[c1, r1];
            var t = Math.Abs(v1 - v0) < 1e-12 ? 0.5 : (level - v0) / (v1 - v0);
            var a = g.NodeAt(c0, r0);
            var b = g.NodeAt(c1, r1);
            return new GeoPoint(a.Latitude + (b.Latitude - a.Latitude) * t, a.Longitude + (b.Longitude - a.Longitude) * t);
        }

        for (var r = 0; r < g.Rows - 1; r++)
        {
            for (var c = 0; c < cols - 1; c++)
            {
                double bl = g[c, r], br = g[c + 1, r], tr = g[c + 1, r + 1], tl = g[c, r + 1];
                if (double.IsNaN(bl) || double.IsNaN(br) || double.IsNaN(tr) || double.IsNaN(tl)) continue;
                var index = (bl >= level ? 1 : 0) | (br >= level ? 2 : 0) | (tr >= level ? 4 : 0) | (tl >= level ? 8 : 0);
                if (index == 0 || index == 15) continue;
                int B = (r * cols + c) * 2, T = ((r + 1) * cols + c) * 2, L = (r * cols + c) * 2 + 1, R = (r * cols + c + 1) * 2 + 1;
                GeoPoint pB() => Lerp(c, r, c + 1, r);
                GeoPoint pT() => Lerp(c, r + 1, c + 1, r + 1);
                GeoPoint pL() => Lerp(c, r, c, r + 1);
                GeoPoint pR() => Lerp(c + 1, r, c + 1, r + 1);
                void Add(int ea, GeoPoint a, int eb, GeoPoint b) => segments.Add(new Segment(ea, eb, a, b));
                var centerAbove = (bl + br + tr + tl) / 4 >= level;
                switch (index)
                {
                    case 1: case 14: Add(L, pL(), B, pB()); break;
                    case 2: case 13: Add(B, pB(), R, pR()); break;
                    case 3: case 12: Add(L, pL(), R, pR()); break;
                    case 4: case 11: Add(R, pR(), T, pT()); break;
                    case 6: case 9: Add(B, pB(), T, pT()); break;
                    case 7: case 8: Add(L, pL(), T, pT()); break;
                    case 5:
                        if (centerAbove) { Add(L, pL(), T, pT()); Add(B, pB(), R, pR()); }
                        else { Add(L, pL(), B, pB()); Add(R, pR(), T, pT()); }
                        break;
                    case 10:
                        if (centerAbove) { Add(L, pL(), B, pB()); Add(T, pT(), R, pR()); }
                        else { Add(B, pB(), R, pR()); Add(L, pL(), T, pT()); }
                        break;
                }
            }
        }

        if (segments.Count == 0) yield break;
        var byEdge = new Dictionary<int, List<int>>();
        for (var i = 0; i < segments.Count; i++)
        {
            foreach (var e in new[] { segments[i].EdgeA, segments[i].EdgeB })
            {
                if (!byEdge.TryGetValue(e, out var list)) byEdge[e] = list = new List<int>(2);
                list.Add(i);
            }
        }

        var used = new bool[segments.Count];
        int Next(int edge, int exceptSegment)
        {
            if (!byEdge.TryGetValue(edge, out var list)) return -1;
            foreach (var s in list) if (s != exceptSegment && !used[s]) return s;
            return -1;
        }

        for (var start = 0; start < segments.Count; start++)
        {
            if (used[start]) continue;
            used[start] = true;
            var points = new LinkedList<GeoPoint>();
            points.AddLast(segments[start].A);
            points.AddLast(segments[start].B);
            var tailEdge = segments[start].EdgeB;
            var headEdge = segments[start].EdgeA;
            var closed = false;
            var current = start;
            while (true)
            {
                var n = Next(tailEdge, current);
                if (n < 0) break;
                used[n] = true;
                var seg = segments[n];
                if (seg.EdgeA == tailEdge) { points.AddLast(seg.B); tailEdge = seg.EdgeB; }
                else { points.AddLast(seg.A); tailEdge = seg.EdgeA; }
                current = n;
                if (tailEdge == headEdge) { closed = true; break; }
            }

            if (!closed)
            {
                current = start;
                while (true)
                {
                    var n = Next(headEdge, current);
                    if (n < 0) break;
                    used[n] = true;
                    var seg = segments[n];
                    if (seg.EdgeA == headEdge) { points.AddFirst(seg.B); headEdge = seg.EdgeB; }
                    else { points.AddFirst(seg.A); headEdge = seg.EdgeA; }
                    current = n;
                }
            }

            yield return new GeoContourLine(level, points.ToArray(), closed);
        }
    }
}

public enum GeoColorRampKind { Spectrum, Elevation, Heat, Depth, Gray, Diverging }

/// <summary>Colour ramps used for surfaces, graduated layers and legends. Colours are ARGB integers.</summary>
public static class GeoColorRamps
{
    public static ThermalPalette Create(GeoColorRampKind kind, double minimum, double maximum)
    {
        if (!(maximum > minimum)) maximum = minimum + 1;
        var stops = kind switch
        {
            GeoColorRampKind.Elevation => new[] { (0.0, 0xFF2E7D5B), (0.25, 0xFF8DB36A), (0.5, 0xFFE3D28A), (0.75, 0xFFB07A4A), (1.0, 0xFFF5F5F5) },
            GeoColorRampKind.Heat => new[] { (0.0, 0xFFFFF3B0), (0.4, 0xFFFDB45A), (0.7, 0xFFE8563A), (1.0, 0xFF7A1020) },
            GeoColorRampKind.Depth => new[] { (0.0, 0xFFD6EEFB), (0.5, 0xFF4A9BD6), (1.0, 0xFF0B2A66) },
            GeoColorRampKind.Gray => new[] { (0.0, 0xFFF4F4F4), (1.0, 0xFF303030) },
            GeoColorRampKind.Diverging => new[] { (0.0, 0xFF2B5FB8), (0.5, 0xFFF2F2F2), (1.0, 0xFFC8372D) },
            _ => new[] { (0.0, 0xFF3B2FB8), (0.25, 0xFF1B9AE0), (0.5, 0xFF37C46A), (0.75, 0xFFF2D530), (1.0, 0xFFD42B1E) },
        };
        return new ThermalPalette(stops.Select(s => (minimum + (maximum - minimum) * s.Item1, unchecked((int)s.Item2))));
    }
}

/// <summary>Splits a numeric range into classes for graduated symbology.</summary>
public static class GeoClassifier
{
    /// <summary>Upper bounds of <paramref name="classes"/> equal-width classes; the first bound is the minimum.</summary>
    public static double[] EqualInterval(double minimum, double maximum, int classes)
    {
        classes = Math.Max(1, classes);
        var breaks = new double[classes + 1];
        for (var i = 0; i <= classes; i++) breaks[i] = minimum + (maximum - minimum) * i / classes;
        return breaks;
    }

    /// <summary>Class breaks with about the same number of values in every class.</summary>
    public static double[] Quantile(IEnumerable<double> values, int classes)
    {
        var sorted = values.Where(v => !double.IsNaN(v)).OrderBy(v => v).ToArray();
        classes = Math.Max(1, classes);
        if (sorted.Length == 0) return new double[classes + 1];
        var breaks = new double[classes + 1];
        for (var i = 0; i <= classes; i++)
        {
            var pos = (sorted.Length - 1) * (double)i / classes;
            var lo = (int)Math.Floor(pos);
            var hi = Math.Min(sorted.Length - 1, lo + 1);
            breaks[i] = sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
        }

        return breaks;
    }

    /// <summary>Index of the class a value falls in (values at an upper bound belong to the lower class except the first).</summary>
    public static int ClassOf(double value, IReadOnlyList<double> breaks)
    {
        var last = breaks.Count - 2;
        for (var i = 0; i <= last; i++)
        {
            if (value <= breaks[i + 1] || i == last) return i;
        }

        return Math.Max(0, last);
    }
}
