using System.Globalization;

namespace EnterpriseUI.Editors.Industrial;

/// <summary>One point of a <see cref="ProfileCurve"/> in axis units.</summary>
public readonly record struct ProfilePoint(double X, double Y);

/// <summary>Scale of one profile axis: range, title, unit and the steps of the help grid.</summary>
public sealed class ProfileAxis
{
    public double Minimum { get; set; }
    public double Maximum { get; set; } = 100;
    public string Title { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;

    /// <summary>Distance between labelled grid lines; 0 hides labels and lines.</summary>
    public double LabelStep { get; set; } = 10;

    /// <summary>Distance between unlabelled tick marks; 0 hides them.</summary>
    public double MinorStep { get; set; } = 5;

    public double Range => Math.Max(1e-9, Maximum - Minimum);

    public double ToFraction(double value) => Math.Clamp((value - Minimum) / Range, 0, 1);

    public double FromFraction(double fraction) => Minimum + Math.Clamp(fraction, 0, 1) * Range;

    /// <summary>Values of the labelled grid lines from minimum to maximum.</summary>
    public IReadOnlyList<double> LabelValues() => Steps(LabelStep);

    /// <summary>Values of the minor ticks, excluding the labelled values.</summary>
    public IReadOnlyList<double> MinorValues()
    {
        var labelled = new HashSet<long>(Steps(LabelStep).Select(Key));
        return Steps(MinorStep).Where(v => !labelled.Contains(Key(v))).ToList();
    }

    public string Format(double value) => value.ToString("0.##", CultureInfo.CurrentCulture) + (Unit.Length > 0 ? " " + Unit : string.Empty);

    private static long Key(double v) => (long)Math.Round(v * 1000);

    private List<double> Steps(double step)
    {
        var list = new List<double>();
        if (step <= 0 || Maximum <= Minimum) return list;
        var count = (int)Math.Floor(Range / step + 1e-9);
        if (count > 2000) return list;
        for (var i = 0; i <= count; i++) list.Add(Math.Round(Minimum + i * step, 6));
        return list;
    }
}

/// <summary>
/// An editable curve (a profile over time, width or position). Continuous curves keep their points ordered and apart;
/// discrete curves have one value per slot. The model enforces the point-count limits, the value range and the pinned end points.
/// </summary>
public sealed class ProfileCurve
{
    private readonly List<ProfilePoint> _points = new();

    public ProfileCurve(string name = "")
    {
        Name = name;
    }

    public string Name { get; set; }
    public double MinX { get; set; }
    public double MaxX { get; set; } = 100;
    public double MinY { get; set; }
    public double MaxY { get; set; } = 100;
    public int MinPoints { get; set; } = 2;
    public int MaxPoints { get; set; } = 20;

    /// <summary>One value per slot: X is the slot index and cannot be moved; adding appends a slot.</summary>
    public bool Discrete { get; set; }

    /// <summary>The first and last point keep their X at the axis limits (continuous curves only).</summary>
    public bool PinEnds { get; set; } = true;

    /// <summary>Smallest X distance between neighbouring points.</summary>
    public double MinSpacing { get; set; } = 1;

    /// <summary>Points snap to multiples of this X step; 0 keeps the raw value.</summary>
    public double SnapX { get; set; }

    /// <summary>Points snap to multiples of this Y step; 0 keeps the raw value.</summary>
    public double SnapY { get; set; }

    public IReadOnlyList<ProfilePoint> Points => _points;
    public int Count => _points.Count;
    public bool CanAdd => _points.Count < MaxPoints;
    public bool CanRemove => _points.Count > MinPoints;

    public event EventHandler? Changed;

    public void SetPoints(IEnumerable<ProfilePoint> points)
    {
        _points.Clear();
        foreach (var p in points) _points.Add(new ProfilePoint(ClampX(p.X), ClampY(p.Y)));
        if (!Discrete) _points.Sort((a, b) => a.X.CompareTo(b.X));
        else for (var i = 0; i < _points.Count; i++) _points[i] = new ProfilePoint(i, _points[i].Y);
        Raise();
    }

    /// <summary>Replaces the values of a discrete curve; the slot index becomes the X coordinate.</summary>
    public void SetValues(IEnumerable<double> values)
    {
        Discrete = true;
        var list = values.ToList();
        MinX = 0;
        MaxX = Math.Max(1, list.Count - 1);
        _points.Clear();
        for (var i = 0; i < list.Count; i++) _points.Add(new ProfilePoint(i, ClampY(list[i])));
        Raise();
    }

    public IReadOnlyList<double> Values() => _points.Select(p => p.Y).ToList();

    /// <summary>Adds a point at <paramref name="x"/> on the current curve; false when the limit is reached or the spot is too close to a neighbour.</summary>
    public bool TryAdd(double x, out int index)
    {
        index = -1;
        if (!CanAdd) return false;
        if (Discrete)
        {
            var last = _points.Count == 0 ? 0 : _points[^1].Y;
            _points.Add(new ProfilePoint(_points.Count, last));
            MaxX = Math.Max(1, _points.Count - 1);
            index = _points.Count - 1;
            Raise();
            return true;
        }

        x = SnapValue(ClampX(x), SnapX);
        for (var i = 0; i < _points.Count; i++)
            if (Math.Abs(_points[i].X - x) < MinSpacing - 1e-9) return false;
        var y = ValueAt(x);
        index = _points.FindIndex(p => p.X > x);
        if (index < 0) index = _points.Count;
        _points.Insert(index, new ProfilePoint(x, SnapValue(ClampY(y), SnapY)));
        Raise();
        return true;
    }

    /// <summary>Adds a point in the middle of the widest gap.</summary>
    public bool TryAdd(out int index)
    {
        if (Discrete || _points.Count < 2) return TryAdd(_points.Count == 0 ? MinX : (MinX + MaxX) / 2, out index);
        var best = 0;
        var gap = -1.0;
        for (var i = 0; i < _points.Count - 1; i++)
        {
            var g = _points[i + 1].X - _points[i].X;
            if (g > gap) { gap = g; best = i; }
        }

        return TryAdd((_points[best].X + _points[best + 1].X) / 2, out index);
    }

    public bool TryRemove(int index)
    {
        if (!CanRemove || index < 0 || index >= _points.Count) return false;
        if (!Discrete && PinEnds && (index == 0 || index == _points.Count - 1)) return false;
        _points.RemoveAt(index);
        if (Discrete)
        {
            for (var i = 0; i < _points.Count; i++) _points[i] = new ProfilePoint(i, _points[i].Y);
            MaxX = Math.Max(1, _points.Count - 1);
        }

        Raise();
        return true;
    }

    /// <summary>Moves a point; X stays between the neighbours and pinned or discrete points keep their X. Returns false when nothing changed.</summary>
    public bool TryMove(int index, double x, double y)
    {
        if (index < 0 || index >= _points.Count) return false;
        var current = _points[index];
        var newY = SnapValue(ClampY(y), SnapY);
        var newX = current.X;
        if (!Discrete && !(PinEnds && (index == 0 || index == _points.Count - 1)))
        {
            var low = index > 0 ? _points[index - 1].X + MinSpacing : MinX;
            var high = index < _points.Count - 1 ? _points[index + 1].X - MinSpacing : MaxX;
            if (high < low) high = low;
            newX = Math.Clamp(SnapValue(x, SnapX), low, high);
        }

        if (Math.Abs(newX - current.X) < 1e-9 && Math.Abs(newY - current.Y) < 1e-9) return false;
        _points[index] = new ProfilePoint(newX, newY);
        Raise();
        return true;
    }

    /// <summary>Adds <paramref name="delta"/> to every value, keeping the values in range.</summary>
    public void Shift(double delta)
    {
        for (var i = 0; i < _points.Count; i++) _points[i] = new ProfilePoint(_points[i].X, ClampY(_points[i].Y + delta));
        Raise();
    }

    /// <summary>Linear interpolation between the neighbouring points; discrete curves return the value of the nearest slot.</summary>
    public double ValueAt(double x)
    {
        if (_points.Count == 0) return MinY;
        if (Discrete) return _points[Math.Clamp((int)Math.Round(x), 0, _points.Count - 1)].Y;
        if (x <= _points[0].X) return _points[0].Y;
        if (x >= _points[^1].X) return _points[^1].Y;
        for (var i = 0; i < _points.Count - 1; i++)
        {
            var a = _points[i];
            var b = _points[i + 1];
            if (x > b.X) continue;
            var span = b.X - a.X;
            return span <= 0 ? b.Y : a.Y + (b.Y - a.Y) * (x - a.X) / span;
        }

        return _points[^1].Y;
    }

    /// <summary>Problems that make the curve unusable; empty when valid.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (_points.Count < MinPoints) errors.Add($"At least {MinPoints} points are required.");
        if (_points.Count > MaxPoints) errors.Add($"At most {MaxPoints} points are allowed.");
        for (var i = 0; i < _points.Count; i++)
        {
            var p = _points[i];
            if (p.Y < MinY - 1e-9 || p.Y > MaxY + 1e-9) errors.Add($"Point {i + 1} is outside {MinY.ToString("0.##", CultureInfo.CurrentCulture)}..{MaxY.ToString("0.##", CultureInfo.CurrentCulture)}.");
            if (!Discrete && i > 0 && p.X <= _points[i - 1].X) errors.Add($"Point {i + 1} must be to the right of point {i}.");
        }

        return errors;
    }

    public bool IsValid => Validate().Count == 0;

    public ProfileCurve Clone()
    {
        var copy = new ProfileCurve(Name)
        {
            MinX = MinX, MaxX = MaxX, MinY = MinY, MaxY = MaxY, MinPoints = MinPoints, MaxPoints = MaxPoints,
            Discrete = Discrete, PinEnds = PinEnds, MinSpacing = MinSpacing, SnapX = SnapX, SnapY = SnapY
        };
        copy._points.AddRange(_points);
        return copy;
    }

    private double ClampX(double x) => Math.Clamp(x, MinX, Math.Max(MinX, MaxX));
    private double ClampY(double y) => Math.Clamp(y, MinY, Math.Max(MinY, MaxY));
    private static double SnapValue(double value, double step) => step <= 0 ? value : Math.Round(value / step) * step;
    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>Several curves that share the axes (for example top and bottom) with one active curve.</summary>
public sealed class ProfileSet
{
    private readonly List<ProfileCurve> _curves = new();
    private int _active;

    public IReadOnlyList<ProfileCurve> Curves => _curves;
    public ProfileAxis XAxis { get; } = new();
    public ProfileAxis YAxis { get; } = new();

    public int ActiveIndex
    {
        get => _active;
        set
        {
            var v = _curves.Count == 0 ? 0 : Math.Clamp(value, 0, _curves.Count - 1);
            if (v == _active) return;
            _active = v;
            ActiveChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ProfileCurve? Active => _active >= 0 && _active < _curves.Count ? _curves[_active] : null;

    public event EventHandler? ActiveChanged;
    public event EventHandler? Changed;

    public ProfileCurve Add(ProfileCurve curve)
    {
        curve.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        _curves.Add(curve);
        Changed?.Invoke(this, EventArgs.Empty);
        return curve;
    }

    public void Clear()
    {
        _curves.Clear();
        _active = 0;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool IsValid => _curves.All(c => c.IsValid);
}
