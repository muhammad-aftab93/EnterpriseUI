using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

/// <summary>Distance against elevation along a route (a pipeline, road or cross-section line), coloured by grade, with station markers and a pointer that can highlight the matching spot on a map view.</summary>
public class EnterpriseElevationProfileControl : EnterpriseGeoViewBoundControl
{
    private IReadOnlyList<GeoProfileSampler.Sample> _samples = Array.Empty<GeoProfileSampler.Sample>();
    private GeoUnitSystem _units = GeoUnitSystem.Metric;
    private bool _colorByGrade = true;
    private string _elevationUnit = "m";
    private int _hoverIndex = -1;
    private double _min, _max, _length;

    public EnterpriseElevationProfileControl()
    {
        Size = new Size(640, 240);
        AccessibleRole = AccessibleRole.Chart;
        Stations.CollectionChanged += (_, _) => Invalidate();
    }

    /// <summary>Named positions along the route (kilometre posts, valves, crossings) as distance and label.</summary>
    [Browsable(false)]
    public ObservableCollection<(double Distance, string Label)> Stations { get; } = new();

    [Browsable(false)]
    public IReadOnlyList<GeoProfileSampler.Sample> Samples => _samples;

    [DefaultValue(GeoUnitSystem.Metric)]
    public GeoUnitSystem Units
    {
        get => _units;
        set { _units = value; Invalidate(); }
    }

    /// <summary>Colour the line green, amber and red by the steepness of each part.</summary>
    [DefaultValue(true)]
    public bool ColorByGrade
    {
        get => _colorByGrade;
        set { _colorByGrade = value; Invalidate(); }
    }

    [DefaultValue("m")]
    public string ElevationUnit
    {
        get => _elevationUnit;
        set { _elevationUnit = value ?? "m"; Invalidate(); }
    }

    /// <summary>The pointer moved over the profile; the location is where on the route it is.</summary>
    public event EventHandler<GeoPointEventArgs>? LocationHovered;

    public void SetProfile(IReadOnlyList<GeoProfileSampler.Sample> samples)
    {
        _samples = samples ?? Array.Empty<GeoProfileSampler.Sample>();
        var valid = _samples.Where(s => !double.IsNaN(s.Value)).Select(s => s.Value).ToList();
        _min = valid.Count == 0 ? 0 : valid.Min();
        _max = valid.Count == 0 ? 1 : valid.Max();
        if (_max - _min < 1e-6) _max = _min + 1;
        var pad = (_max - _min) * 0.08;
        _min -= pad;
        _max += pad;
        _length = _samples.Count == 0 ? 1 : Math.Max(1, _samples[_samples.Count - 1].Distance);
        _hoverIndex = -1;
        Invalidate();
    }

    public void SetRoute(IReadOnlyList<GeoPoint> route, GeoGrid surface, int sampleCount = 200) => SetProfile(GeoProfileSampler.Along(route, surface, sampleCount));

    private Rectangle Plot()
    {
        var left = S(60);
        var top = BoldFont.Height + S(14);
        return new Rectangle(left, top, Math.Max(S(30), Width - left - S(16)), Math.Max(S(30), Height - top - S(34)));
    }

    private float X(double distance, Rectangle plot) => RightToLeft == RightToLeft.Yes ? plot.Right - (float)(distance / _length * plot.Width) : plot.X + (float)(distance / _length * plot.Width);
    private float Y(double value, Rectangle plot) => plot.Bottom - (float)((value - _min) / (_max - _min) * plot.Height);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_samples.Count == 0) return;
        var plot = Plot();
        if (!plot.Contains(e.Location)) { ClearHover(); return; }
        var t = (e.X - plot.X) / (double)plot.Width;
        if (RightToLeft == RightToLeft.Yes) t = 1 - t;
        var target = t * _length;
        var index = 0;
        var best = double.MaxValue;
        for (var i = 0; i < _samples.Count; i++)
        {
            var d = Math.Abs(_samples[i].Distance - target);
            if (d < best) { best = d; index = i; }
        }

        if (index == _hoverIndex) return;
        _hoverIndex = index;
        Invalidate();
        RaiseHover();
    }

    private void RaiseHover()
    {
        if (_hoverIndex < 0 || _hoverIndex >= _samples.Count) return;
        var location = _samples[_hoverIndex].Location;
        LocationHovered?.Invoke(this, new GeoPointEventArgs(location));
        if (View != null) View.HighlightedLocation = location;
    }

    private void ClearHover()
    {
        if (_hoverIndex < 0) return;
        _hoverIndex = -1;
        if (View != null) View.HighlightedLocation = null;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        ClearHover();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Focused) Focus();
        if (e.Button == MouseButtons.Left && _hoverIndex >= 0 && View != null) View.GoTo(_samples[_hoverIndex].Location);
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_samples.Count == 0) return;
        var step = e.Shift ? 10 : 1;
        var rtl = RightToLeft == RightToLeft.Yes ? -1 : 1;
        switch (e.KeyCode)
        {
            case Keys.Right: _hoverIndex = Math.Clamp((_hoverIndex < 0 ? 0 : _hoverIndex) + step * rtl, 0, _samples.Count - 1); break;
            case Keys.Left: _hoverIndex = Math.Clamp((_hoverIndex < 0 ? 0 : _hoverIndex) - step * rtl, 0, _samples.Count - 1); break;
            case Keys.Home: _hoverIndex = 0; break;
            case Keys.End: _hoverIndex = _samples.Count - 1; break;
            default: return;
        }

        e.Handled = true;
        Invalidate();
        RaiseHover();
    }

    private double GradeAt(int i)
    {
        if (i <= 0 || i >= _samples.Count) return 0;
        var dd = _samples[i].Distance - _samples[i - 1].Distance;
        var dv = _samples[i].Value - _samples[i - 1].Value;
        return dd <= 0 || double.IsNaN(dv) ? 0 : dv / dd * 100;
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ValueAccessibleObject(this, () =>
    {
        if (_samples.Count == 0) return "No profile";
        var (gain, loss, grade) = GeoProfileSampler.Statistics(_samples);
        return $"Length {GeoUnits.FormatLength(_length, _units)}, climb {gain:0} {_elevationUnit}, descent {loss:0} {_elevationUnit}, steepest {grade:0.#} percent";
    }, name: () => "Elevation profile");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g);
        var c = Colors;
        var plot = Plot();
        var state = g.Save();
        using (var clip = Chrome.RoundedRect(new Rectangle(1, 1, Width - 2, Height - 2), Math.Max(0, Chrome.Radius - 1))) g.SetClip(clip);
        if (_samples.Count < 2)
        {
            Chrome.DrawText(g, "No profile", Font, new Rectangle(1, 1, Width - 2, Height - 2), c.Muted, ContentAlignment.MiddleCenter, back: c.Surface);
            g.Restore(state);
            return;
        }

        var (gain, loss, grade) = GeoProfileSampler.Statistics(_samples);
        var summary = $"Length {GeoUnits.FormatLength(_length, _units)}   ·   Climb {gain:0} {_elevationUnit}   ·   Descent {loss:0} {_elevationUnit}   ·   Steepest {grade:0.#} %";
        Chrome.DrawText(g, summary, BoldFont, new Rectangle(S(12), S(6), Width - S(24), BoldFont.Height + S(4)), c.Text, ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: c.Surface);

        var stepY = AxisMath.NiceStep(_max - _min, Math.Max(2, plot.Height / S(48)));
        using (var grid = new Pen(Chrome.Blend(c.Border, c.Surface, 0.55)))
        {
            for (var v = Math.Ceiling(_min / stepY) * stepY; v <= _max; v += stepY)
            {
                var y = Y(v, plot);
                g.DrawLine(grid, plot.X, y, plot.Right, y);
                Chrome.DrawText(g, AxisMath.Format(v, stepY), Font, new Rectangle(1, (int)y - Font.Height / 2, plot.X - S(8), Font.Height), c.Muted, ContentAlignment.MiddleRight, back: c.Surface);
            }

            var stepX = GeoUnits.NiceLength(_length / Math.Max(2, plot.Width / S(110)), _units);
            for (var d = 0.0; d <= _length + 1e-6; d += stepX)
            {
                var x = X(d, plot);
                g.DrawLine(grid, x, plot.Y, x, plot.Bottom);
                var label = GeoUnits.FormatLength(d, _units);
                Chrome.DrawText(g, label, Font, new Rectangle((int)x - S(40), plot.Bottom + S(3), S(80), Font.Height), c.Muted, ContentAlignment.MiddleCenter, back: c.Surface);
            }
        }

        var points = new List<PointF>();
        foreach (var s in _samples) if (!double.IsNaN(s.Value)) points.Add(new PointF(X(s.Distance, plot), Y(s.Value, plot)));
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (points.Count > 1)
        {
            var area = new List<PointF>(points) { new(points[points.Count - 1].X, plot.Bottom), new(points[0].X, plot.Bottom) };
            using (var fill = new LinearGradientBrush(plot, Color.FromArgb(90, c.Primary), Color.FromArgb(10, c.Primary), LinearGradientMode.Vertical)) g.FillPolygon(fill, area.ToArray());
            if (_colorByGrade)
            {
                for (var i = 1; i < _samples.Count; i++)
                {
                    if (double.IsNaN(_samples[i].Value) || double.IsNaN(_samples[i - 1].Value)) continue;
                    var gr = Math.Abs(GradeAt(i));
                    var color = gr < 2 ? Chrome.Blend(c.Success, c.Text, 0.1) : gr < 6 ? c.Warning : c.Danger;
                    using var pen = new Pen(color, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    g.DrawLine(pen, X(_samples[i - 1].Distance, plot), Y(_samples[i - 1].Value, plot), X(_samples[i].Distance, plot), Y(_samples[i].Value, plot));
                }
            }
            else
            {
                using var pen = new Pen(c.Primary, 2.4f) { LineJoin = LineJoin.Round };
                g.DrawLines(pen, points.ToArray());
            }
        }

        g.SmoothingMode = old;
        foreach (var (distance, label) in Stations)
        {
            if (distance < 0 || distance > _length) continue;
            var x = X(distance, plot);
            using (var pen = new Pen(c.Muted, 1f) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, x, plot.Y, x, plot.Bottom);
            var width = Chrome.MeasureText(label, Font) + S(10);
            var rect = new Rectangle(Math.Clamp((int)x - width / 2, plot.X, Math.Max(plot.X, plot.Right - width)), plot.Y + S(2), width, Font.Height + S(2));
            Chrome.FillRounded(g, rect, c.Surface, S(3));
            Chrome.DrawRoundedBorder(g, rect, c.Border, S(3));
            Chrome.DrawText(g, label, Font, rect, c.Text, ContentAlignment.MiddleCenter, back: c.Surface);
        }

        using (var border = new Pen(c.Border)) g.DrawRectangle(border, plot);
        if (_hoverIndex >= 0 && _hoverIndex < _samples.Count) DrawHover(g, c, plot);
        g.Restore(state);
        if (Focused) Chrome.DrawFocusRing(g, new Rectangle(0, 0, Width, Height), c);
    }

    private void DrawHover(Graphics g, ControlColors c, Rectangle plot)
    {
        var s = _samples[_hoverIndex];
        var x = X(s.Distance, plot);
        using (var pen = new Pen(c.Text, 1f)) g.DrawLine(pen, x, plot.Y, x, plot.Bottom);
        if (double.IsNaN(s.Value)) return;
        var y = Y(s.Value, plot);
        using (var dot = new SolidBrush(c.Surface)) using (var ring = new Pen(c.Primary, 2f))
        {
            g.FillEllipse(dot, x - 5, y - 5, 10, 10);
            g.DrawEllipse(ring, x - 5, y - 5, 10, 10);
        }

        var lines = new[]
        {
            GeoUnits.FormatLength(s.Distance, _units),
            s.Value.ToString("0.#", CultureInfo.CurrentCulture) + " " + _elevationUnit,
            "grade " + GradeAt(_hoverIndex).ToString("+0.0;-0.0;0.0", CultureInfo.CurrentCulture) + " %",
            GeoCoordinates.Format(s.Location, GeoCoordinateFormat.DecimalDegrees, 4),
        };
        var width = lines.Max(l => Chrome.MeasureText(l, Font)) + S(14);
        var height = lines.Length * Font.Height + S(8);
        var rect = new Rectangle((int)x + S(10), (int)y - height - S(8), width, height);
        if (rect.Right > plot.Right) rect.X = (int)x - width - S(10);
        if (rect.Top < plot.Top) rect.Y = (int)y + S(10);
        Chrome.FillRounded(g, rect, c.Surface, S(4));
        Chrome.DrawRoundedBorder(g, rect, c.Border, S(4));
        for (var i = 0; i < lines.Length; i++) Chrome.DrawText(g, lines[i], i == 0 ? BoldFont : Font, new Rectangle(rect.X + S(7), rect.Y + S(4) + i * Font.Height, rect.Width - S(14), Font.Height), i < 2 ? c.Text : c.Muted, ContentAlignment.MiddleLeft, back: c.Surface);
    }
}

public enum SeismicDisplayMode { Wiggle, VariableDensity, WiggleOverDensity }

/// <summary>Seismic section with wiggle traces, variable density colour, pickable horizons and a cursor reading trace, time and amplitude. Wheel scrolls in time, Ctrl+wheel zooms.</summary>
public class EnterpriseSeismicSectionControl : EnterpriseControlBase
{
    private SeismicSection? _section;
    private SeismicDisplayMode _mode = SeismicDisplayMode.WiggleOverDensity;
    private GeoColorRampKind _palette = GeoColorRampKind.Diverging;
    private double _gain = 1;
    private double _clip = 0.8;
    private double _top;
    private double _span = 1;
    private Point _hover = new(-1, -1);
    private bool _dragging;
    private int _dragY;
    private Bitmap? _cache;
    private string _cacheKey = string.Empty;

    public EnterpriseSeismicSectionControl()
    {
        Size = new Size(640, 420);
        AccessibleRole = AccessibleRole.Chart;
        Horizons.CollectionChanged += (_, _) => Invalidate();
    }

    [Browsable(false)]
    public SeismicSection? Section
    {
        get => _section;
        set
        {
            _section = value;
            if (value != null) { _top = value.StartValue; _span = Math.Max(1e-6, value.EndValue - value.StartValue); }
            InvalidateCache();
            Invalidate();
        }
    }

    [Browsable(false)]
    public ObservableCollection<SeismicHorizon> Horizons { get; } = new();

    [DefaultValue(SeismicDisplayMode.WiggleOverDensity)]
    public SeismicDisplayMode DisplayMode
    {
        get => _mode;
        set { _mode = value; Invalidate(); }
    }

    [DefaultValue(GeoColorRampKind.Diverging)]
    public GeoColorRampKind Palette
    {
        get => _palette;
        set { _palette = value; InvalidateCache(); Invalidate(); }
    }

    /// <summary>Amplitude multiplier.</summary>
    [DefaultValue(1.0)]
    public double Gain
    {
        get => _gain;
        set { _gain = Math.Clamp(value, 0.05, 50); InvalidateCache(); Invalidate(); }
    }

    /// <summary>Amplitude (as a fraction of the largest value) that reaches full colour or full wiggle deflection.</summary>
    [DefaultValue(0.8)]
    public double ClipLevel
    {
        get => _clip;
        set { _clip = Math.Clamp(value, 0.01, 1); InvalidateCache(); Invalidate(); }
    }

    [Browsable(false)]
    public double TopValue
    {
        get => _top;
        set { _top = value; ClampWindow(); InvalidateCache(); Invalidate(); }
    }

    private void InvalidateCache()
    {
        _cache?.Dispose();
        _cache = null;
        _cacheKey = string.Empty;
    }

    private void ClampWindow()
    {
        if (_section == null) return;
        var total = Math.Max(1e-6, _section.EndValue - _section.StartValue);
        _span = Math.Clamp(_span, total / 50, total);
        _top = Math.Clamp(_top, _section.StartValue, _section.EndValue - _span);
    }

    private Rectangle Plot() => new(S(56), S(26), Math.Max(S(30), Width - S(56) - S(14)), Math.Max(S(30), Height - S(26) - S(30)));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging && _section != null)
        {
            var plot = Plot();
            _top -= (e.Y - _dragY) * _span / Math.Max(1, plot.Height);
            _dragY = e.Y;
            ClampWindow();
            InvalidateCache();
        }

        _hover = e.Location;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = new Point(-1, -1);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Focused) Focus();
        if (e.Button == MouseButtons.Left && Plot().Contains(e.Location)) { _dragging = true; _dragY = e.Y; Capture = true; }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
        Capture = false;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_section == null) return;
        var plot = Plot();
        var notches = e.Delta / 120.0;
        if ((ModifierKeys & Keys.Control) == Keys.Control)
        {
            var anchor = _top + (e.Y - plot.Y) / (double)plot.Height * _span;
            var ratio = (anchor - _top) / _span;
            _span *= Math.Pow(0.8, notches);
            ClampWindow();
            _top = anchor - ratio * _span;
        }
        else _top -= notches * _span * 0.1;

        ClampWindow();
        InvalidateCache();
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_section == null) return;
        switch (e.KeyCode)
        {
            case Keys.Up: _top -= _span * 0.1; break;
            case Keys.Down: _top += _span * 0.1; break;
            case Keys.PageUp: _top -= _span * 0.9; break;
            case Keys.PageDown: _top += _span * 0.9; break;
            case Keys.Add: case Keys.Oemplus: _span *= 0.8; break;
            case Keys.Subtract: case Keys.OemMinus: _span *= 1.25; break;
            case Keys.Home: _top = _section.StartValue; _span = _section.EndValue - _section.StartValue; break;
            default: return;
        }

        e.Handled = true;
        ClampWindow();
        InvalidateCache();
        Invalidate();
    }

    private (int Trace, double Time, double Amplitude)? Readout(Rectangle plot)
    {
        if (_section == null || !plot.Contains(_hover)) return null;
        var trace = Math.Clamp((int)Math.Floor((_hover.X - plot.X) / (double)plot.Width * _section.TraceCount), 0, _section.TraceCount - 1);
        var time = _top + (_hover.Y - plot.Y) / (double)plot.Height * _span;
        var index = (time - _section.StartValue) / _section.SampleInterval;
        var i0 = (int)Math.Floor(index);
        if (i0 < 0 || i0 >= _section.SampleCount - 1) return (trace, time, 0);
        var f = index - i0;
        var t = _section.Traces[trace];
        return (trace, time, t[i0] * (1 - f) + t[i0 + 1] * f);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ValueAccessibleObject(this,
        () => _section == null ? "No section" : $"{_section.TraceCount} traces, {_section.StartValue:0} to {_section.EndValue:0}", name: () => "Seismic section");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g);
        var c = Colors;
        var plot = Plot();
        var state = g.Save();
        using (var clip = Chrome.RoundedRect(new Rectangle(1, 1, Width - 2, Height - 2), Math.Max(0, Chrome.Radius - 1))) g.SetClip(clip);
        if (_section == null || _section.TraceCount == 0)
        {
            Chrome.DrawText(g, "No seismic data", Font, new Rectangle(1, 1, Width - 2, Height - 2), c.Muted, ContentAlignment.MiddleCenter, back: c.Surface);
            g.Restore(state);
            return;
        }

        ClampWindow();
        var section = _section;
        var max = Math.Max(1e-9f, section.MaxAbsolute) * (float)_clip;
        var spacing = plot.Width / (float)section.TraceCount;
        if (_mode is SeismicDisplayMode.VariableDensity or SeismicDisplayMode.WiggleOverDensity || spacing < S(4)) DrawDensity(g, plot, max);
        else using (var back = new SolidBrush(c.Surface)) g.FillRectangle(back, plot);
        var state2 = g.Save();
        g.SetClip(plot, CombineMode.Intersect);
        if (_mode != SeismicDisplayMode.VariableDensity && spacing >= S(4)) DrawWiggles(g, c, plot, max, spacing);
        DrawHorizons(g, c, plot);
        DrawCursor(g, c, plot);
        g.Restore(state2);
        DrawAxes(g, c, plot);
        g.Restore(state);
        if (Focused) Chrome.DrawFocusRing(g, new Rectangle(0, 0, Width, Height), c);
    }

    private void DrawDensity(Graphics g, Rectangle plot, float max)
    {
        var section = _section!;
        var step = _dragging ? 3 : 1;
        var w = Math.Max(1, plot.Width / step);
        var h = Math.Max(1, plot.Height / step);
        var key = $"{w}x{h}|{_top:R}|{_span:R}|{_gain:R}|{_clip:R}|{_palette}|{section.GetHashCode()}";
        if (_cache == null || _cacheKey != key)
        {
            _cache?.Dispose();
            var ramp = GeoColorRamps.Create(_palette, 0, 1);
            var lut = new int[256];
            for (var i = 0; i < lut.Length; i++) lut[i] = ramp.ColorAt(i / 255.0);
            var pixels = new int[w * h];
            for (var y = 0; y < h; y++)
            {
                var time = _top + (y + 0.5) / h * _span;
                var index = (time - section.StartValue) / section.SampleInterval;
                var i0 = (int)Math.Floor(index);
                if (i0 < 0 || i0 >= section.SampleCount - 1) continue;
                var f = (float)(index - i0);
                for (var x = 0; x < w; x++)
                {
                    var pos = (x + 0.5) / w * section.TraceCount - 0.5;
                    var t0 = Math.Clamp((int)Math.Floor(pos), 0, section.TraceCount - 1);
                    var t1 = Math.Min(section.TraceCount - 1, t0 + 1);
                    var tf = (float)Math.Clamp(pos - t0, 0, 1);
                    var a0 = section.Traces[t0][i0] * (1 - f) + section.Traces[t0][i0 + 1] * f;
                    var a1 = section.Traces[t1][i0] * (1 - f) + section.Traces[t1][i0 + 1] * f;
                    var v = (a0 * (1 - tf) + a1 * tf) * (float)_gain / max;
                    var t = Math.Clamp(0.5f + 0.5f * v, 0f, 1f);
                    pixels[y * w + x] = lut[(int)(t * 255)];
                }
            }

            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
            finally { bmp.UnlockBits(data); }
            _cache = bmp;
            _cacheKey = key;
        }

        var old = g.InterpolationMode;
        var oldOffset = g.PixelOffsetMode;
        g.InterpolationMode = step == 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(_cache!, plot, 0, 0, _cache!.Width, _cache.Height, GraphicsUnit.Pixel);
        g.InterpolationMode = old;
        g.PixelOffsetMode = oldOffset;
    }

    private void DrawWiggles(Graphics g, ControlColors c, Rectangle plot, float max, float spacing)
    {
        var section = _section!;
        var oldSmoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var firstIndex = Math.Max(0, (int)Math.Floor((_top - section.StartValue) / section.SampleInterval) - 1);
        var lastIndex = Math.Min(section.SampleCount - 1, (int)Math.Ceiling((_top + _span - section.StartValue) / section.SampleInterval) + 1);
        var stride = Math.Max(1, (int)Math.Floor((lastIndex - firstIndex) / (double)Math.Max(1, plot.Height * 2)));
        var overDensity = _mode == SeismicDisplayMode.WiggleOverDensity;
        using var line = new Pen(Color.FromArgb(overDensity ? 70 : 255, c.HighContrast ? c.Text : Chrome.Blend(c.Text, c.Surface, 0.1)), overDensity ? 0.8f : 1f) { LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(Color.FromArgb(overDensity ? 150 : 255, c.Text));
        for (var t = 0; t < section.TraceCount; t++)
        {
            var cx = plot.X + spacing * (t + 0.5f);
            var pts = new List<PointF>();
            for (var i = firstIndex; i <= lastIndex; i += stride)
            {
                var y = plot.Y + (float)((section.StartValue + i * section.SampleInterval - _top) / _span * plot.Height);
                var a = Math.Clamp(section.Traces[t][i] * (float)_gain / max, -1.6f, 1.6f);
                pts.Add(new PointF(cx + a * spacing * 0.9f, y));
            }

            if (pts.Count < 2) continue;
            var inner = g.Save();
            g.SetClip(new RectangleF(cx, plot.Y, spacing * 2, plot.Height), CombineMode.Intersect);
            var poly = new List<PointF>(pts) { new(cx, pts[pts.Count - 1].Y), new(cx, pts[0].Y) };
            g.FillPolygon(fill, poly.ToArray());
            g.Restore(inner);
            g.DrawLines(line, pts.ToArray());
        }

        g.SmoothingMode = oldSmoothing;
    }

    private void DrawHorizons(Graphics g, ControlColors c, Rectangle plot)
    {
        var section = _section!;
        var spacing = plot.Width / (float)section.TraceCount;
        foreach (var h in Horizons)
        {
            var color = Color.FromArgb(h.ColorArgb);
            using var pen = new Pen(color, 2.4f) { LineJoin = LineJoin.Round };
            var pts = new List<PointF>();
            void Flush()
            {
                if (pts.Count > 1) g.DrawLines(pen, pts.ToArray());
                pts.Clear();
            }

            for (var t = 0; t < Math.Min(h.Values.Length, section.TraceCount); t++)
            {
                if (double.IsNaN(h.Values[t])) { Flush(); continue; }
                pts.Add(new PointF(plot.X + spacing * (t + 0.5f), plot.Y + (float)((h.Values[t] - _top) / _span * plot.Height)));
            }

            Flush();
            var first = h.Values.Select((v, i) => (v, i)).FirstOrDefault(p => !double.IsNaN(p.v));
            if (!double.IsNaN(first.v))
            {
                var y = plot.Y + (float)((first.v - _top) / _span * plot.Height);
                if (y > plot.Y && y < plot.Bottom)
                {
                    var width = Chrome.MeasureText(h.Name, BoldFont) + S(10);
                    var rect = new Rectangle(plot.X + S(4), (int)y - BoldFont.Height - S(2), width, BoldFont.Height + S(2));
                    Chrome.FillRounded(g, rect, c.Surface, S(3));
                    Chrome.DrawRoundedBorder(g, rect, color, S(3));
                    Chrome.DrawText(g, h.Name, BoldFont, rect, c.Text, ContentAlignment.MiddleCenter, back: c.Surface);
                }
            }
        }
    }

    private void DrawCursor(Graphics g, ControlColors c, Rectangle plot)
    {
        var info = Readout(plot);
        if (info == null) return;
        using (var pen = new Pen(Color.FromArgb(200, c.Warning), 1f) { DashStyle = DashStyle.Dash })
        {
            g.DrawLine(pen, plot.X, _hover.Y, plot.Right, _hover.Y);
            g.DrawLine(pen, _hover.X, plot.Y, _hover.X, plot.Bottom);
        }

        var text = $"Trace {info.Value.Trace + 1}   {info.Value.Time:0.#}   amp {info.Value.Amplitude:0.###}";
        var width = Chrome.MeasureText(text, Font) + S(12);
        var rect = new Rectangle(Math.Min(plot.Right - width - S(4), _hover.X + S(10)), Math.Max(plot.Y + S(4), _hover.Y - Font.Height - S(10)), width, Font.Height + S(6));
        Chrome.FillRounded(g, rect, c.Surface, S(3));
        Chrome.DrawRoundedBorder(g, rect, c.Border, S(3));
        Chrome.DrawText(g, text, Font, rect, c.Text, ContentAlignment.MiddleCenter, back: c.Surface);
    }

    private void DrawAxes(Graphics g, ControlColors c, Rectangle plot)
    {
        var section = _section!;
        using var border = new Pen(c.Border);
        g.DrawRectangle(border, plot);
        var stepT = AxisMath.NiceStep(_span, Math.Max(2, plot.Height / S(48)));
        using var tick = new Pen(c.Muted);
        for (var t = Math.Ceiling(_top / stepT) * stepT; t <= _top + _span; t += stepT)
        {
            var y = plot.Y + (float)((t - _top) / _span * plot.Height);
            g.DrawLine(tick, plot.X - S(5), y, plot.X, y);
            Chrome.DrawText(g, AxisMath.Format(t, stepT), Font, new Rectangle(1, (int)y - Font.Height / 2, plot.X - S(8), Font.Height), c.Muted, ContentAlignment.MiddleRight, back: c.Surface);
        }

        var stepTrace = Math.Max(1, (int)AxisMath.NiceStep(section.TraceCount, Math.Max(2, plot.Width / S(70))));
        for (var t = 0; t < section.TraceCount; t += stepTrace)
        {
            var x = plot.X + plot.Width * (t + 0.5f) / section.TraceCount;
            g.DrawLine(tick, x, plot.Y - S(5), x, plot.Y);
            Chrome.DrawText(g, (t + 1).ToString(CultureInfo.CurrentCulture), Font, new Rectangle((int)x - S(24), plot.Y - Font.Height - S(6), S(48), Font.Height), c.Muted, ContentAlignment.MiddleCenter, back: c.Surface);
        }

        Chrome.DrawText(g, "Time / depth", Font, new Rectangle(plot.X, plot.Bottom + S(4), plot.Width, Font.Height), c.Muted, ContentAlignment.MiddleCenter, back: c.Surface);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) InvalidateCache();
        base.Dispose(disposing);
    }
}

/// <summary>Rose diagram of directional measurements (fracture strikes, flow directions, wind) with petals per sector and the mean direction.</summary>
public class EnterpriseRoseDiagramControl : EnterpriseControlBase
{
    private readonly ThemedToolTip _tip;
    private List<double> _values = new();
    private int[] _bins = new int[18];
    private int _binCount = 18;
    private bool _bidirectional;
    private bool _areaScale = true;
    private Color _petal = Color.Empty;
    private string _title = string.Empty;
    private int _hotBin = -1;

    public EnterpriseRoseDiagramControl()
    {
        Size = new Size(320, 320);
        AccessibleRole = AccessibleRole.Chart;
        _tip = new ThemedToolTip(() => Colors, () => Font);
    }

    [DefaultValue(18)]
    public int BinCount
    {
        get => _binCount;
        set { _binCount = Math.Clamp(value, 4, 72); Recount(); }
    }

    /// <summary>Count every direction also at its opposite, as is usual for strikes.</summary>
    [DefaultValue(false)]
    public bool Bidirectional
    {
        get => _bidirectional;
        set { _bidirectional = value; Recount(); }
    }

    /// <summary>Petal length grows with the square root of the count so that petal area stays proportional.</summary>
    [DefaultValue(true)]
    public bool AreaProportional
    {
        get => _areaScale;
        set { _areaScale = value; Invalidate(); }
    }

    public Color PetalColor
    {
        get => _petal;
        set { _petal = value; Invalidate(); }
    }

    private bool ShouldSerializePetalColor() => !_petal.IsEmpty;
    private void ResetPetalColor() => PetalColor = Color.Empty;

    [DefaultValue("")]
    [Localizable(true)]
    public string Title
    {
        get => _title;
        set { _title = value ?? string.Empty; Invalidate(); }
    }

    [Browsable(false)]
    public IReadOnlyList<int> Bins => _bins;

    public void SetValues(IEnumerable<double> degrees)
    {
        _values = degrees.Where(v => !double.IsNaN(v)).ToList();
        Recount();
    }

    private void Recount()
    {
        _bins = GeoOrientationStats.Bin(_values, _binCount, _bidirectional);
        Invalidate();
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
    }

    private (PointF Center, float Radius) Geometry()
    {
        var top = _title.Length > 0 ? BoldFont.Height + S(10) : S(6);
        var size = Math.Min(Width - S(56), Height - top - S(30));
        var radius = Math.Max(S(20), size / 2f);
        return (new PointF(Width / 2f, top + S(16) + radius), radius);
    }

    private int BinAt(Point p)
    {
        var (center, radius) = Geometry();
        var dx = p.X - center.X;
        var dy = p.Y - center.Y;
        if (Math.Sqrt(dx * dx + dy * dy) > radius + S(4)) return -1;
        var angle = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
        var width = 360.0 / _binCount;
        return (int)Math.Floor((angle + width / 2) % 360 / width);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var bin = BinAt(e.Location);
        if (bin == _hotBin) return;
        _hotBin = bin;
        if (bin >= 0 && _bins[bin] > 0)
        {
            var width = 360.0 / _binCount;
            var from = (bin * width - width / 2 + 360) % 360;
            _tip.Show(this, $"{from:0}°–{(from + width) % 360:0}°: {_bins[bin]}", new Point(e.X + S(12), e.Y + S(12)));
        }
        else _tip.Hide();

        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hotBin = -1;
        _tip.Hide();
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ValueAccessibleObject(this, () =>
    {
        if (_values.Count == 0) return "No data";
        var (mean, r) = GeoOrientationStats.Mean(_values);
        return $"{_values.Count} measurements, mean direction {mean:0} degrees, concentration {r:0.00}";
    }, name: () => _title.Length > 0 ? _title : "Rose diagram");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g, drawFocus: false);
        var c = Colors;
        var (center, radius) = Geometry();
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_title.Length > 0) Chrome.DrawText(g, _title, BoldFont, new Rectangle(S(10), S(6), Width - S(20), BoldFont.Height + S(2)), c.Text, ContentAlignment.MiddleLeft, back: c.Surface);
        using (var rings = new Pen(Chrome.Blend(c.Border, c.Surface, 0.4)))
        {
            for (var i = 1; i <= 4; i++) g.DrawEllipse(rings, center.X - radius * i / 4, center.Y - radius * i / 4, radius * i / 2, radius * i / 2);
            for (var a = 0; a < 360; a += 30)
            {
                var rad = a * Math.PI / 180;
                g.DrawLine(rings, center.X, center.Y, center.X + (float)Math.Sin(rad) * radius, center.Y - (float)Math.Cos(rad) * radius);
            }
        }

        var max = Math.Max(1, _bins.Max());
        var petal = _petal.IsEmpty ? c.Primary : _petal;
        var width = 360f / _binCount;
        for (var i = 0; i < _binCount; i++)
        {
            if (_bins[i] == 0) continue;
            var t = _bins[i] / (double)max;
            var r = (float)(radius * (_areaScale ? Math.Sqrt(t) : t));
            var rect = new RectangleF(center.X - r, center.Y - r, r * 2, r * 2);
            var start = i * width - width / 2 - 90;
            using var fill = new SolidBrush(Color.FromArgb(i == _hotBin ? 230 : 170, petal));
            using var edge = new Pen(Chrome.Blend(petal, c.Text, 0.35), 1.2f);
            g.FillPie(fill, rect.X, rect.Y, rect.Width, rect.Height, start, width);
            g.DrawPie(edge, rect.X, rect.Y, rect.Width, rect.Height, start, width);
        }

        if (_values.Count > 0)
        {
            var (mean, concentration) = GeoOrientationStats.Mean(_values);
            var rad = mean * Math.PI / 180;
            using var arrow = new Pen(c.Danger, 2.4f) { EndCap = LineCap.ArrowAnchor };
            var len = radius * (float)Math.Max(0.35, concentration);
            g.DrawLine(arrow, center.X, center.Y, center.X + (float)Math.Sin(rad) * len, center.Y - (float)Math.Cos(rad) * len);
            var stats = $"n = {_values.Count}   mean {mean:0}°   R {concentration:0.00}";
            Chrome.DrawText(g, stats, Font, new Rectangle(S(10), Height - Font.Height - S(8), Width - S(20), Font.Height), c.Muted, ContentAlignment.MiddleCenter, back: c.Surface);
        }
        else
        {
            Chrome.DrawText(g, "No data", Font, new Rectangle(S(10), Height - Font.Height - S(8), Width - S(20), Font.Height), c.Muted, ContentAlignment.MiddleCenter, back: c.Surface);
        }

        g.SmoothingMode = old;
        foreach (var (label, angle) in new[] { ("N", 0), ("E", 90), ("S", 180), ("W", 270) })
        {
            var rad = angle * Math.PI / 180;
            var p = new PointF(center.X + (float)Math.Sin(rad) * (radius + S(12)), center.Y - (float)Math.Cos(rad) * (radius + S(12)));
            Chrome.DrawText(g, label, BoldFont, new Rectangle((int)p.X - S(10), (int)p.Y - BoldFont.Height / 2, S(20), BoldFont.Height), c.Text, ContentAlignment.MiddleCenter, back: c.Surface);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }
}
