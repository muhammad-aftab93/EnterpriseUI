namespace EnterpriseUI.Editors.Industrial;

/// <summary>Maps a temperature to a colour with linear blending between colour stops. Colours are ARGB integers.</summary>
public sealed class ThermalPalette
{
    private readonly (double Value, int Argb)[] _stops;

    public ThermalPalette(IEnumerable<(double Value, int Argb)> stops)
    {
        _stops = stops.OrderBy(s => s.Value).ToArray();
        if (_stops.Length < 2) throw new ArgumentException("A palette needs at least two colour stops.", nameof(stops));
    }

    public double Minimum => _stops[0].Value;
    public double Maximum => _stops[^1].Value;
    public IReadOnlyList<(double Value, int Argb)> Stops => _stops;

    /// <summary>Blue through cyan, green and yellow to red over 580..680 degrees: a typical process range.</summary>
    public static ThermalPalette Normal { get; } = new(new[]
    {
        (580.0, unchecked((int)0xFF1B2BD8)), (610.0, unchecked((int)0xFF1BB5E8)), (635.0, unchecked((int)0xFF2CC96B)),
        (655.0, unchecked((int)0xFFF2D530)), (680.0, unchecked((int)0xFFE02020))
    });

    /// <summary>A wider scale (blue, red and yellow) for scans that vary a lot.</summary>
    public static ThermalPalette HighDynamic { get; } = new(new[]
    {
        (450.0, unchecked((int)0xFF0A1BA8)), (550.0, unchecked((int)0xFF2B7BEA)), (620.0, unchecked((int)0xFFD8D8D8)),
        (680.0, unchecked((int)0xFFF2D530)), (750.0, unchecked((int)0xFFD01818))
    });

    public int ColorAt(double value)
    {
        if (value <= _stops[0].Value) return _stops[0].Argb;
        if (value >= _stops[^1].Value) return _stops[^1].Argb;
        for (var i = 0; i < _stops.Length - 1; i++)
        {
            var a = _stops[i];
            var b = _stops[i + 1];
            if (value > b.Value) continue;
            var t = (value - a.Value) / Math.Max(1e-9, b.Value - a.Value);
            return Blend(a.Argb, b.Argb, t);
        }

        return _stops[^1].Argb;
    }

    private static int Blend(int a, int b, double t)
    {
        static int Channel(int x, int y, int shift, double t) => (int)Math.Round(((x >> shift) & 0xFF) * (1 - t) + ((y >> shift) & 0xFF) * t);
        return unchecked((int)0xFF000000) | (Channel(a, b, 16, t) << 16) | (Channel(a, b, 8, t) << 8) | Channel(a, b, 0, t);
    }
}

/// <summary>
/// Turns a matrix of scanner temperatures into an image and into statistics. The matrix is indexed [row, column];
/// zero marks background. Dimensions are millimetres; coverage is reported in square metres.
/// </summary>
public sealed class ThermalImageProcessor
{
    private short[,] _temperatures = new short[0, 0];

    public double WidthMm { get; private set; } = 2400;
    public double LengthMm { get; private set; } = 4800;

    /// <summary>Palette used by <see cref="RenderPixels"/>.</summary>
    public ThermalPalette Palette { get; set; } = ThermalPalette.Normal;

    /// <summary>Opening angle of the line scanner in degrees; 90 means no geometric correction is needed at the centre line.</summary>
    public double ScanAngleDegrees { get; set; } = 90;

    /// <summary>Apply the correction for the line scanner's viewing angle when rendering.</summary>
    public bool GeometricCorrection { get; set; } = true;

    /// <summary>Cells next to the background whose temperature differs from the neighbour by more than <see cref="EdgeDelta"/> are treated as background.</summary>
    public bool EdgeFilter { get; set; } = true;

    public double EdgeDelta { get; set; } = 10;

    /// <summary>Temperatures above this are ignored when rendering (reflections); 0 disables.</summary>
    public double RejectAbove { get; set; }

    /// <summary>Statistics only use values within this range.</summary>
    public double ValidMinimum { get; set; } = 100;

    public double ValidMaximum { get; set; } = 2000;

    public int Rows => _temperatures.GetLength(0);
    public int Columns => _temperatures.GetLength(1);
    public bool HasData => Rows > 0 && Columns > 0;

    public double Minimum { get; private set; }
    public double Maximum { get; private set; }
    public double Average { get; private set; }

    /// <summary>The spread that contains 75 percent of the valid readings around the average.</summary>
    public double Deviation75 { get; private set; }

    /// <summary>Share of the table covered by load, in percent.</summary>
    public double CoveragePercent { get; private set; }

    /// <summary>Area covered by load in square metres.</summary>
    public double CoverageAreaSquareMetres { get; private set; }

    public void SetDimensions(double widthMm, double lengthMm)
    {
        WidthMm = Math.Max(1, widthMm);
        LengthMm = Math.Max(1, lengthMm);
        Recalculate();
    }

    public void SetMeasurement(short[,] temperatures)
    {
        _temperatures = temperatures ?? new short[0, 0];
        Recalculate();
    }

    public short TemperatureAtCell(int row, int column) => row >= 0 && column >= 0 && row < Rows && column < Columns ? _temperatures[row, column] : (short)0;

    /// <summary>Temperature at a position in millimetres (x across the table, y along it); zero outside the image.</summary>
    public double TemperatureAt(double xMm, double yMm)
    {
        if (!HasData || xMm < 0 || yMm < 0 || xMm > WidthMm || yMm > LengthMm) return 0;
        var c = Math.Min(Columns - 1, (int)(xMm / WidthMm * Columns));
        var r = Math.Min(Rows - 1, (int)(yMm / LengthMm * Rows));
        return _temperatures[r, c];
    }

    /// <summary>Average of the valid readings inside a rectangle in millimetres; zero when there are none.</summary>
    public double FilteredAverage(double xMm, double yMm, double widthMm, double heightMm)
    {
        if (!HasData) return 0;
        var c0 = Math.Clamp((int)(xMm / WidthMm * Columns), 0, Columns - 1);
        var c1 = Math.Clamp((int)Math.Ceiling((xMm + widthMm) / WidthMm * Columns), c0 + 1, Columns);
        var r0 = Math.Clamp((int)(yMm / LengthMm * Rows), 0, Rows - 1);
        var r1 = Math.Clamp((int)Math.Ceiling((yMm + heightMm) / LengthMm * Rows), r0 + 1, Rows);
        double sum = 0;
        var count = 0;
        for (var r = r0; r < r1; r++)
            for (var c = c0; c < c1; c++)
            {
                var v = _temperatures[r, c];
                if (!IsValid(v)) continue;
                sum += v;
                count++;
            }

        return count == 0 ? 0 : sum / count;
    }

    /// <summary>Maps each output column to the source sample for a line scanner with the given opening angle.</summary>
    public static int[] BuildCorrectionTable(int samples, double scanAngleDegrees)
    {
        var table = new int[Math.Max(1, samples)];
        var half = Math.Clamp(scanAngleDegrees, 1, 170) * Math.PI / 360;
        var tanHalf = Math.Tan(half);
        for (var i = 0; i < table.Length; i++)
        {
            var u = table.Length == 1 ? 0 : i / (double)(table.Length - 1) * 2 - 1;
            var angle = Math.Atan(u * tanHalf);
            var source = (angle / half + 1) / 2 * (table.Length - 1);
            table[i] = Math.Clamp((int)Math.Round(source), 0, table.Length - 1);
        }

        return table;
    }

    /// <summary>Renders an ARGB bitmap of the given size: bilinear scaling, geometric correction, edge filter and palette; background is transparent.</summary>
    public int[] RenderPixels(int width, int height)
    {
        var pixels = new int[Math.Max(0, width) * Math.Max(0, height)];
        if (!HasData || width <= 0 || height <= 0) return pixels;
        var correction = GeometricCorrection ? BuildCorrectionTable(Columns, ScanAngleDegrees) : null;
        for (var y = 0; y < height; y++)
        {
            var fy = height == 1 ? 0 : y / (double)(height - 1) * (Rows - 1);
            var r0 = (int)Math.Floor(fy);
            var r1 = Math.Min(Rows - 1, r0 + 1);
            var ty = fy - r0;
            for (var x = 0; x < width; x++)
            {
                var fx = width == 1 ? 0 : x / (double)(width - 1) * (Columns - 1);
                var c0 = (int)Math.Floor(fx);
                var c1 = Math.Min(Columns - 1, c0 + 1);
                var tx = fx - c0;
                if (correction != null)
                {
                    c0 = correction[c0];
                    c1 = correction[c1];
                }

                var v00 = _temperatures[r0, c0];
                var v01 = _temperatures[r0, c1];
                var v10 = _temperatures[r1, c0];
                var v11 = _temperatures[r1, c1];
                var corners = new[] { (v00, (1 - tx) * (1 - ty)), (v01, tx * (1 - ty)), (v10, (1 - tx) * ty), (v11, tx * ty) };
                double sum = 0, weight = 0, low = double.MaxValue, high = double.MinValue;
                var touchesBackground = false;
                foreach (var (v, w) in corners)
                {
                    if (v == 0 || (RejectAbove > 0 && v > RejectAbove)) { touchesBackground = true; continue; }
                    sum += v * w;
                    weight += w;
                    low = Math.Min(low, v);
                    high = Math.Max(high, v);
                }

                if (weight <= 0) continue;
                if (touchesBackground && EdgeFilter && high - low > EdgeDelta) continue;
                pixels[y * width + x] = Palette.ColorAt(sum / weight);
            }
        }

        return pixels;
    }

    private bool IsValid(double v) => v != 0 && v >= ValidMinimum && v <= ValidMaximum;

    private void Recalculate()
    {
        Minimum = Maximum = Average = Deviation75 = CoveragePercent = CoverageAreaSquareMetres = 0;
        if (!HasData) return;
        var values = new List<double>(Rows * Columns / 2);
        var covered = 0;
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < Columns; c++)
            {
                var v = _temperatures[r, c];
                if (v == 0) continue;
                covered++;
                if (IsValid(v)) values.Add(v);
            }

        var cells = (double)Rows * Columns;
        CoveragePercent = covered / cells * 100;
        CoverageAreaSquareMetres = covered / cells * WidthMm * LengthMm / 1_000_000.0;
        if (values.Count == 0) return;
        Minimum = values.Min();
        Maximum = values.Max();
        Average = values.Average();
        var deviations = values.Select(v => Math.Abs(v - Average)).OrderBy(d => d).ToList();
        Deviation75 = deviations[Math.Min(deviations.Count - 1, (int)Math.Floor(deviations.Count * 0.75))];
    }
}
