using System.Globalization;
using System.Text.RegularExpressions;

namespace EnterpriseUI.Editors.Industrial;

/// <summary>One measured quantity against depth, for example gamma ray or resistivity.</summary>
public sealed class WellLogCurve
{
    public WellLogCurve(string mnemonic, string unit, double[] values, string description = "")
    {
        Mnemonic = mnemonic;
        Unit = unit;
        Values = values;
        Description = description;
    }

    public string Mnemonic { get; }
    public string Unit { get; }
    public string Description { get; }
    public double[] Values { get; }

    public bool TryGetRange(out double minimum, out double maximum)
    {
        minimum = double.MaxValue;
        maximum = double.MinValue;
        foreach (var v in Values)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) continue;
            if (v < minimum) minimum = v;
            if (v > maximum) maximum = v;
        }

        return minimum <= maximum;
    }
}

/// <summary>A set of curves sharing one depth column (the data behind a well log display).</summary>
public sealed class WellLogData
{
    public string WellName { get; set; } = string.Empty;
    public string Field { get; set; } = string.Empty;
    public string DepthUnit { get; set; } = "m";
    public double NullValue { get; set; } = -999.25;
    public double[] Depths { get; set; } = Array.Empty<double>();
    public List<WellLogCurve> Curves { get; } = new();

    public double StartDepth => Depths.Length == 0 ? 0 : Depths[0];
    public double StopDepth => Depths.Length == 0 ? 0 : Depths[Depths.Length - 1];

    public WellLogCurve? Find(string mnemonic) => Curves.FirstOrDefault(c => string.Equals(c.Mnemonic, mnemonic, StringComparison.OrdinalIgnoreCase));

    public WellLogCurve AddCurve(string mnemonic, string unit, double[] values, string description = "")
    {
        if (values.Length != Depths.Length) throw new ArgumentException("A curve needs one value per depth sample.", nameof(values));
        var curve = new WellLogCurve(mnemonic, unit, values, description);
        Curves.Add(curve);
        return curve;
    }

    /// <summary>Linear interpolation of a curve at a depth; NaN when outside the logged interval or in a gap.</summary>
    public double ValueAt(WellLogCurve curve, double depth)
    {
        var n = Depths.Length;
        if (n == 0 || depth < Depths[0] || depth > Depths[n - 1]) return double.NaN;
        var lo = 0;
        var hi = n - 1;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) / 2;
            if (Depths[mid] <= depth) lo = mid; else hi = mid;
        }

        var a = curve.Values[lo];
        var b = curve.Values[hi];
        if (double.IsNaN(a) || double.IsNaN(b)) return double.NaN;
        var span = Depths[hi] - Depths[lo];
        return span <= 0 ? a : a + (b - a) * (depth - Depths[lo]) / span;
    }
}

/// <summary>Reads the common text exchange format for well logs (version 2 style: sections ~V ~W ~C ~P ~A, unwrapped data).</summary>
public static class LasReader
{
    private static readonly Regex Line = new(@"^\s*([^\s.:]+)\s*\.([^\s:]*)\s+(.*?)\s*:\s*(.*)$", RegexOptions.Compiled);

    public static WellLogData Parse(string text)
    {
        var data = new WellLogData();
        var curveInfo = new List<(string Mnemonic, string Unit, string Description)>();
        var rows = new List<double[]>();
        var section = '\0';
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (line[0] == '~')
            {
                section = line.Length > 1 ? char.ToUpperInvariant(line[1]) : '\0';
                continue;
            }

            if (section == 'A')
            {
                var parts = line.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                var row = new double[parts.Length];
                for (var i = 0; i < parts.Length; i++)
                {
                    row[i] = double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
                }

                rows.Add(row);
                continue;
            }

            var m = Line.Match(line);
            if (!m.Success) continue;
            var mnemonic = m.Groups[1].Value.Trim();
            var unit = m.Groups[2].Value.Trim();
            var value = m.Groups[3].Value.Trim();
            var description = m.Groups[4].Value.Trim();
            switch (section)
            {
                case 'W':
                    if (mnemonic.Equals("NULL", StringComparison.OrdinalIgnoreCase) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var nul)) data.NullValue = nul;
                    else if (mnemonic.Equals("WELL", StringComparison.OrdinalIgnoreCase)) data.WellName = value;
                    else if (mnemonic.Equals("FLD", StringComparison.OrdinalIgnoreCase)) data.Field = value;
                    break;
                case 'C':
                    curveInfo.Add((mnemonic, unit, description));
                    break;
            }
        }

        if (curveInfo.Count == 0 || rows.Count == 0) return data;
        var count = rows.Count;
        data.DepthUnit = string.IsNullOrEmpty(curveInfo[0].Unit) ? "m" : curveInfo[0].Unit;
        data.Depths = rows.Select(r => r[0]).ToArray();
        for (var c = 1; c < curveInfo.Count; c++)
        {
            var values = new double[count];
            for (var i = 0; i < count; i++)
            {
                var v = c < rows[i].Length ? rows[i][c] : double.NaN;
                values[i] = Math.Abs(v - data.NullValue) < 1e-6 ? double.NaN : v;
            }

            data.AddCurve(curveInfo[c].Mnemonic, curveInfo[c].Unit, values, curveInfo[c].Description);
        }

        return data;
    }
}

public enum WellLogFill { None, ToLeftEdge, ToRightEdge, ToBaseline, BetweenCurves }

/// <summary>How one curve is drawn inside a track. Colours are ARGB integers.</summary>
public sealed class WellLogCurveStyle
{
    public WellLogCurveStyle(string mnemonic, int colorArgb, double minimum, double maximum, bool logarithmic = false)
    {
        Mnemonic = mnemonic;
        ColorArgb = colorArgb;
        Minimum = minimum;
        Maximum = maximum;
        IsLogarithmic = logarithmic;
    }

    public string Mnemonic { get; }
    public int ColorArgb { get; set; }
    public double Minimum { get; set; }
    public double Maximum { get; set; }
    public bool IsLogarithmic { get; set; }
    public float LineWidth { get; set; } = 1.5f;
    public bool Dashed { get; set; }
    public WellLogFill Fill { get; set; }
    public int FillColorArgb { get; set; }

    /// <summary>For <see cref="WellLogFill.BetweenCurves"/>: the curve to fill against.</summary>
    public string? FillAgainst { get; set; }

    /// <summary>For <see cref="WellLogFill.BetweenCurves"/>: colour used where this curve is below the other one.</summary>
    public int FillColorBelowArgb { get; set; }

    public double Baseline { get; set; }

    /// <summary>Position of a value across the track from 0 (left) to 1 (right); values outside the scale are not clamped.</summary>
    public double Normalize(double value)
    {
        if (IsLogarithmic)
        {
            if (value <= 0 || Minimum <= 0 || Maximum <= Minimum) return double.NaN;
            return (Math.Log10(value) - Math.Log10(Minimum)) / (Math.Log10(Maximum) - Math.Log10(Minimum));
        }

        return Maximum == Minimum ? 0 : (value - Minimum) / (Maximum - Minimum);
    }
}

public enum WellLogTrackKind { Curves, Lithology, Depth, Text }

/// <summary>One column of a well log display.</summary>
public sealed class WellLogTrackSpec
{
    public WellLogTrackSpec(string title, WellLogTrackKind kind = WellLogTrackKind.Curves) { Title = title; Kind = kind; }

    public string Title { get; set; }
    public WellLogTrackKind Kind { get; set; }
    public double Width { get; set; } = 1;
    public bool ShowGrid { get; set; } = true;
    public List<WellLogCurveStyle> Curves { get; } = new();
}

public sealed record WellFormationTop(string Name, double Depth, int ColorArgb = unchecked((int)0xFF8B5E3C));

public sealed record WellLithologyInterval(double TopDepth, double BaseDepth, string Name, int ColorArgb);

public sealed record DeviationStation(double MeasuredDepth, double InclinationDegrees, double AzimuthDegrees);

public sealed record WellTrajectoryPoint(double MeasuredDepth, double InclinationDegrees, double AzimuthDegrees, double TrueVerticalDepth, double North, double East, double DoglegSeverity)
{
    /// <summary>Horizontal distance from the wellhead.</summary>
    public double Displacement => Math.Sqrt(North * North + East * East);

    /// <summary>Projection onto a vertical plane with the given azimuth.</summary>
    public double VerticalSection(double planeAzimuthDegrees)
    {
        var a = planeAzimuthDegrees * Math.PI / 180;
        return North * Math.Cos(a) + East * Math.Sin(a);
    }
}

/// <summary>Turns a deviation survey into a three dimensional path using the minimum curvature method.</summary>
public sealed class WellTrajectory
{
    private readonly List<WellTrajectoryPoint> _points = new();

    public WellTrajectory(IEnumerable<DeviationStation> survey, GeoPoint? surfaceLocation = null)
    {
        SurfaceLocation = surfaceLocation;
        var stations = survey.OrderBy(s => s.MeasuredDepth).ToList();
        if (stations.Count == 0) return;
        var first = stations[0];
        double tvd = first.MeasuredDepth > 0 ? first.MeasuredDepth : 0, north = 0, east = 0;
        _points.Add(new WellTrajectoryPoint(first.MeasuredDepth, first.InclinationDegrees, first.AzimuthDegrees, tvd, north, east, 0));
        for (var i = 1; i < stations.Count; i++)
        {
            var s1 = stations[i - 1];
            var s2 = stations[i];
            var dMd = s2.MeasuredDepth - s1.MeasuredDepth;
            if (dMd <= 0) continue;
            double i1 = Rad(s1.InclinationDegrees), i2 = Rad(s2.InclinationDegrees), a1 = Rad(s1.AzimuthDegrees), a2 = Rad(s2.AzimuthDegrees);
            var cosDl = Math.Cos(i2 - i1) - Math.Sin(i1) * Math.Sin(i2) * (1 - Math.Cos(a2 - a1));
            var dl = Math.Acos(Math.Clamp(cosDl, -1, 1));
            var rf = dl < 1e-9 ? 1 : 2 / dl * Math.Tan(dl / 2);
            north += dMd / 2 * (Math.Sin(i1) * Math.Cos(a1) + Math.Sin(i2) * Math.Cos(a2)) * rf;
            east += dMd / 2 * (Math.Sin(i1) * Math.Sin(a1) + Math.Sin(i2) * Math.Sin(a2)) * rf;
            tvd += dMd / 2 * (Math.Cos(i1) + Math.Cos(i2)) * rf;
            var dls = dl * 180 / Math.PI / dMd * 30;
            _points.Add(new WellTrajectoryPoint(s2.MeasuredDepth, s2.InclinationDegrees, s2.AzimuthDegrees, tvd, north, east, dls));
        }
    }

    private static double Rad(double deg) => deg * Math.PI / 180;

    public GeoPoint? SurfaceLocation { get; }
    public IReadOnlyList<WellTrajectoryPoint> Points => _points;
    public double TotalMeasuredDepth => _points.Count == 0 ? 0 : _points[_points.Count - 1].MeasuredDepth;
    public double TotalVerticalDepth => _points.Count == 0 ? 0 : _points[_points.Count - 1].TrueVerticalDepth;
    public double MaxDoglegSeverity => _points.Count == 0 ? 0 : _points.Max(p => p.DoglegSeverity);
    public double MaxDisplacement => _points.Count == 0 ? 0 : _points.Max(p => p.Displacement);

    /// <summary>Position at a measured depth, interpolated between survey stations.</summary>
    public WellTrajectoryPoint? At(double measuredDepth)
    {
        if (_points.Count == 0) return null;
        if (measuredDepth <= _points[0].MeasuredDepth) return _points[0];
        if (measuredDepth >= _points[_points.Count - 1].MeasuredDepth) return _points[_points.Count - 1];
        for (var i = 1; i < _points.Count; i++)
        {
            var b = _points[i];
            if (measuredDepth > b.MeasuredDepth) continue;
            var a = _points[i - 1];
            var t = (measuredDepth - a.MeasuredDepth) / (b.MeasuredDepth - a.MeasuredDepth);
            double L(double x, double y) => x + (y - x) * t;
            return new WellTrajectoryPoint(measuredDepth, L(a.InclinationDegrees, b.InclinationDegrees), L(a.AzimuthDegrees, b.AzimuthDegrees), L(a.TrueVerticalDepth, b.TrueVerticalDepth), L(a.North, b.North), L(a.East, b.East), b.DoglegSeverity);
        }

        return _points[_points.Count - 1];
    }

    /// <summary>Surface positions along the path (north and east offsets converted to coordinates).</summary>
    public IReadOnlyList<GeoPoint> ToGeoPath()
    {
        if (SurfaceLocation is not { } origin) return Array.Empty<GeoPoint>();
        return _points.Select(p =>
        {
            var distance = p.Displacement;
            if (distance < 1e-6) return origin;
            var bearing = (Math.Atan2(p.East, p.North) * 180 / Math.PI + 360) % 360;
            return Geodesy.Destination(origin, bearing, distance);
        }).ToList();
    }
}

public enum WellboreComponentKind { OpenHole, Casing, Liner, Tubing, Packer, Perforations, CementPlug, BridgePlug }

public sealed record WellboreComponent(WellboreComponentKind Kind, double TopDepth, double BaseDepth, double OuterDiameter, string Label = "");

/// <summary>The completion of a well: strings of pipe, seals and perforated intervals along depth.</summary>
public sealed class WellboreSchematicModel
{
    public string WellName { get; set; } = string.Empty;
    public double GroundLevel { get; set; }
    public double TotalDepth { get; set; }
    public List<WellboreComponent> Components { get; } = new();
    public List<WellFormationTop> Formations { get; } = new();

    public IEnumerable<WellboreComponent> Strings => Components.Where(c => c.Kind is WellboreComponentKind.Casing or WellboreComponentKind.Liner or WellboreComponentKind.Tubing or WellboreComponentKind.OpenHole);

    /// <summary>Reports components that extend below total depth or strings that do not fit inside the one around them.</summary>
    public IReadOnlyList<string> Validate()
    {
        var issues = new List<string>();
        foreach (var c in Components)
        {
            if (c.BaseDepth < c.TopDepth) issues.Add($"{Describe(c)}: base is above top.");
            if (TotalDepth > 0 && c.BaseDepth > TotalDepth + 1e-6) issues.Add($"{Describe(c)}: extends below total depth.");
        }

        var casings = Strings.Where(c => c.Kind != WellboreComponentKind.OpenHole).OrderByDescending(c => c.OuterDiameter).ToList();
        for (var i = 1; i < casings.Count; i++)
        {
            if (casings[i].OuterDiameter >= casings[i - 1].OuterDiameter && casings[i].Kind == casings[i - 1].Kind && casings[i].Kind == WellboreComponentKind.Casing)
            {
                issues.Add($"{Describe(casings[i])}: same diameter as {Describe(casings[i - 1])}.");
            }
        }

        return issues;
    }

    private static string Describe(WellboreComponent c) => string.IsNullOrEmpty(c.Label) ? c.Kind.ToString() : c.Label;
}

/// <summary>Samples a surface along a route to build an elevation (or any value) profile.</summary>
public static class GeoProfileSampler
{
    public sealed record Sample(double Distance, GeoPoint Location, double Value);

    public static IReadOnlyList<Sample> Along(IReadOnlyList<GeoPoint> route, GeoGrid grid, int count)
    {
        var result = new List<Sample>();
        if (route.Count < 2 || count < 2) return result;
        var total = Geodesy.PathLength(route);
        var points = GeoGeometryOps.Resample(route, total / (count - 1));
        double walked = 0;
        for (var i = 0; i < points.Count; i++)
        {
            if (i > 0) walked += Geodesy.Distance(points[i - 1], points[i]);
            var v = grid.Sample(points[i]);
            result.Add(new Sample(walked, points[i], v ?? double.NaN));
        }

        return result;
    }

    /// <summary>Total climb, total descent and steepest grade (percent) over a profile.</summary>
    public static (double Gain, double Loss, double MaxGradePercent) Statistics(IReadOnlyList<Sample> samples)
    {
        double gain = 0, loss = 0, maxGrade = 0;
        for (var i = 1; i < samples.Count; i++)
        {
            var dv = samples[i].Value - samples[i - 1].Value;
            var dd = samples[i].Distance - samples[i - 1].Distance;
            if (double.IsNaN(dv) || dd <= 0) continue;
            if (dv > 0) gain += dv; else loss -= dv;
            maxGrade = Math.Max(maxGrade, Math.Abs(dv / dd) * 100);
        }

        return (gain, loss, maxGrade);
    }
}

/// <summary>Counts directional measurements (strikes, flow directions, wind) into bins for a rose diagram.</summary>
public static class GeoOrientationStats
{
    /// <summary>Counts per bin; with <paramref name="bidirectional"/> every angle also counts at its opposite direction, as is usual for fracture strikes.</summary>
    public static int[] Bin(IEnumerable<double> degrees, int binCount, bool bidirectional)
    {
        binCount = Math.Max(1, binCount);
        var bins = new int[binCount];
        var width = 360.0 / binCount;
        foreach (var d in degrees)
        {
            if (double.IsNaN(d)) continue;
            var a = ((d % 360) + 360) % 360;
            bins[Math.Min(binCount - 1, (int)Math.Floor((a + width / 2) % 360 / width))]++;
            if (bidirectional) bins[Math.Min(binCount - 1, (int)Math.Floor((a + 180 + width / 2) % 360 / width))]++;
        }

        return bins;
    }

    /// <summary>Circular mean direction in degrees (0..360) and the concentration R between 0 (uniform) and 1 (all equal).</summary>
    public static (double MeanDegrees, double Concentration) Mean(IEnumerable<double> degrees)
    {
        double sx = 0, sy = 0;
        var n = 0;
        foreach (var d in degrees)
        {
            if (double.IsNaN(d)) continue;
            sx += Math.Cos(d * Math.PI / 180);
            sy += Math.Sin(d * Math.PI / 180);
            n++;
        }

        if (n == 0) return (0, 0);
        return ((Math.Atan2(sy, sx) * 180 / Math.PI + 360) % 360, Math.Sqrt(sx * sx + sy * sy) / n);
    }
}

/// <summary>A two dimensional seismic section: traces side by side, samples down in time or depth.</summary>
public sealed class SeismicSection
{
    public SeismicSection(float[][] traces, double sampleInterval, double startValue = 0)
    {
        Traces = traces;
        SampleInterval = sampleInterval;
        StartValue = startValue;
    }

    public float[][] Traces { get; }
    public int TraceCount => Traces.Length;
    public int SampleCount => Traces.Length == 0 ? 0 : Traces[0].Length;

    /// <summary>Spacing of samples in milliseconds (or depth units).</summary>
    public double SampleInterval { get; }

    public double StartValue { get; }
    public double EndValue => StartValue + SampleInterval * Math.Max(0, SampleCount - 1);

    public float MaxAbsolute
    {
        get
        {
            float max = 0;
            foreach (var t in Traces) foreach (var v in t) max = Math.Max(max, Math.Abs(v));
            return max;
        }
    }

    /// <summary>Builds a section from reflectors by convolving their reflectivity with a Ricker wavelet; useful for demonstrations and tests.</summary>
    public static SeismicSection Synthetic(int traceCount, int sampleCount, double sampleIntervalMs, IEnumerable<(double TimeMs, double Dip, double Strength)> reflectors, double peakFrequencyHz = 28, double noise = 0.03, int seed = 7)
    {
        var rng = new Random(seed);
        var list = reflectors.ToList();
        var traces = new float[traceCount][];
        var half = (int)Math.Ceiling(80 / sampleIntervalMs);
        var wavelet = new double[2 * half + 1];
        for (var i = -half; i <= half; i++)
        {
            var t = i * sampleIntervalMs / 1000.0;
            var x = Math.PI * peakFrequencyHz * t;
            wavelet[i + half] = (1 - 2 * x * x) * Math.Exp(-x * x);
        }

        for (var tr = 0; tr < traceCount; tr++)
        {
            var reflectivity = new double[sampleCount];
            foreach (var (time, dip, strength) in list)
            {
                var index = (int)Math.Round((time + dip * tr) / sampleIntervalMs);
                if (index >= 0 && index < sampleCount) reflectivity[index] += strength;
            }

            var trace = new float[sampleCount];
            for (var s = 0; s < sampleCount; s++)
            {
                double sum = 0;
                for (var k = -half; k <= half; k++)
                {
                    var r = s - k;
                    if (r >= 0 && r < sampleCount) sum += reflectivity[r] * wavelet[k + half];
                }

                trace[s] = (float)(sum + (rng.NextDouble() - 0.5) * 2 * noise);
            }

            traces[tr] = trace;
        }

        return new SeismicSection(traces, sampleIntervalMs);
    }
}
