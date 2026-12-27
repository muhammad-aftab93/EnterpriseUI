using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

/// <summary>
/// Multi-track well log display against depth: curves with linear or logarithmic scales, fills (to an edge, a baseline or between two curves),
/// lithology columns, formation tops and a cursor that reads the values at a depth. Wheel scrolls, Ctrl+wheel zooms, drag pans,
/// arrow keys and Page Up or Page Down scroll, + and - zoom.
/// </summary>
public class EnterpriseWellLogViewControl : EnterpriseControlBase
{
    private static readonly double[] DepthSteps = { 0.1, 0.2, 0.5, 1, 2, 5, 10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000, 5000, 10000 };
    private WellLogData? _data;
    private double _top;
    private double _span = 100;
    private double? _cursor;
    private bool _dragging;
    private int _dragLastY;
    private bool _showCursor = true;
    private int _headerHeight;

    public EnterpriseWellLogViewControl()
    {
        Size = new Size(640, 460);
        AccessibleRole = AccessibleRole.Diagram;
        Tracks.CollectionChanged += OnCollectionChanged;
        Formations.CollectionChanged += OnCollectionChanged;
        Lithology.CollectionChanged += OnCollectionChanged;
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Invalidate();

    /// <summary>Curves and depths to display.</summary>
    [Browsable(false)]
    public WellLogData? Data
    {
        get => _data;
        set
        {
            _data = value;
            if (value != null && value.Depths.Length > 0)
            {
                _span = Math.Max(10, Math.Min(value.StopDepth - value.StartDepth, 200));
                _top = value.StartDepth;
                if (Tracks.Count == 0) foreach (var t in WellLogLayouts.Standard(value)) Tracks.Add(t);
            }

            Invalidate();
        }
    }

    [Browsable(false)]
    public ObservableCollection<WellLogTrackSpec> Tracks { get; } = new();

    [Browsable(false)]
    public ObservableCollection<WellFormationTop> Formations { get; } = new();

    [Browsable(false)]
    public ObservableCollection<WellLithologyInterval> Lithology { get; } = new();

    [Browsable(false)]
    public double TopDepth
    {
        get => _top;
        set { _top = value; ClampWindow(); Invalidate(); }
    }

    /// <summary>Depth interval shown from top to bottom of the plot.</summary>
    [DefaultValue(100.0)]
    public double VisibleDepthSpan
    {
        get => _span;
        set { _span = Math.Max(1, value); ClampWindow(); Invalidate(); }
    }

    [DefaultValue(true)]
    public bool ShowCursor
    {
        get => _showCursor;
        set { _showCursor = value; Invalidate(); }
    }

    /// <summary>Depth under the cursor line, or null when no cursor is shown.</summary>
    [Browsable(false)]
    public double? CursorDepth
    {
        get => _cursor;
        set
        {
            if (_cursor == value) return;
            _cursor = value;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            CursorDepthChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? CursorDepthChanged;

    private double DataStart => _data?.StartDepth ?? 0;
    private double DataStop => _data == null || _data.Depths.Length == 0 ? 100 : _data.StopDepth;

    private void ClampWindow()
    {
        var start = DataStart;
        var stop = Math.Max(DataStop, start + 1);
        var total = stop - start;
        _span = Math.Clamp(_span, Math.Min(1, total), Math.Max(total * 1.1, 1));
        _top = Math.Clamp(_top, start - _span * 0.05, Math.Max(start, stop - _span * 0.95));
    }

    public void ShowDepthRange(double top, double bottom)
    {
        if (bottom <= top) return;
        _top = top;
        _span = bottom - top;
        ClampWindow();
        Invalidate();
    }

    // ---- layout ---------------------------------------------------------------------------------

    private int RowHeight => Font.Height + S(3);

    private Rectangle[] TrackRects(Rectangle plot)
    {
        var tracks = Tracks;
        var total = tracks.Sum(t => Math.Max(0.1, t.Width));
        var rects = new Rectangle[tracks.Count];
        var x = plot.X;
        for (var i = 0; i < tracks.Count; i++)
        {
            var w = i == tracks.Count - 1 ? plot.Right - x : (int)Math.Round(plot.Width * Math.Max(0.1, tracks[i].Width) / total);
            rects[i] = new Rectangle(x, plot.Y, Math.Max(S(20), w), plot.Height);
            x += w;
        }

        if (RightToLeft == RightToLeft.Yes)
        {
            for (var i = 0; i < rects.Length; i++) rects[i].X = plot.Right - (rects[i].X - plot.X) - rects[i].Width;
        }

        return rects;
    }

    private int ComputeHeaderHeight() =>
        S(8) + BoldFont.Height + Tracks.Select(t => t.Kind == WellLogTrackKind.Curves ? t.Curves.Count : 0).DefaultIfEmpty(0).Max() * RowHeight + S(6);

    private Rectangle PlotArea()
    {
        _headerHeight = ComputeHeaderHeight();
        return new Rectangle(1, 1 + _headerHeight, Math.Max(1, Width - 2), Math.Max(1, Height - 2 - _headerHeight));
    }

    private float DepthToY(double depth, Rectangle plot) => plot.Y + (float)((depth - _top) / _span * plot.Height);
    private double YToDepth(int y, Rectangle plot) => _top + (y - plot.Y) / (double)Math.Max(1, plot.Height) * _span;

    // ---- input ----------------------------------------------------------------------------------

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Focused) Focus();
        var plot = PlotArea();
        if (e.Button == MouseButtons.Left && plot.Contains(e.Location))
        {
            _dragging = true;
            _dragLastY = e.Y;
            Capture = true;
            CursorDepth = YToDepth(e.Y, plot);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var plot = PlotArea();
        if (_dragging)
        {
            var dy = e.Y - _dragLastY;
            _dragLastY = e.Y;
            _top -= dy * _span / Math.Max(1, plot.Height);
            ClampWindow();
            CursorDepth = YToDepth(e.Y, plot);
            Invalidate();
            return;
        }

        if (_showCursor && plot.Contains(e.Location)) CursorDepth = YToDepth(e.Y, plot);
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
        var plot = PlotArea();
        var notches = e.Delta / 120.0;
        if ((ModifierKeys & Keys.Control) == Keys.Control)
        {
            var anchor = YToDepth(e.Y, plot);
            var ratio = (anchor - _top) / _span;
            _span *= Math.Pow(0.8, notches);
            ClampWindow();
            _top = anchor - ratio * _span;
        }
        else
        {
            _top -= notches * _span * ((ModifierKeys & Keys.Shift) == Keys.Shift ? 0.5 : 0.1);
        }

        ClampWindow();
        if (plot.Contains(e.Location)) CursorDepth = YToDepth(e.Y, plot);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Up: _top -= _span * 0.1; break;
            case Keys.Down: _top += _span * 0.1; break;
            case Keys.PageUp: _top -= _span * 0.9; break;
            case Keys.PageDown: _top += _span * 0.9; break;
            case Keys.Home: _top = DataStart; break;
            case Keys.End: _top = DataStop - _span; break;
            case Keys.Add: case Keys.Oemplus: _span *= 0.8; break;
            case Keys.Subtract: case Keys.OemMinus: _span *= 1.25; break;
            default: return;
        }

        e.Handled = true;
        ClampWindow();
        CursorDepth = _top + _span / 2;
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ValueAccessibleObject(this, () =>
    {
        var text = $"Depth {_top:0.#} to {_top + _span:0.#}";
        if (_cursor is { } depth && _data != null)
        {
            text += $", cursor {depth:0.##}: " + string.Join(", ", Tracks.SelectMany(t => t.Curves).Select(s => _data.Find(s.Mnemonic) is { } curve ? $"{s.Mnemonic} {_data.ValueAt(curve, depth):0.###}" : string.Empty).Where(t => t.Length > 0));
        }

        return text;
    }, name: () => _data?.WellName.Length > 0 ? "Well log " + _data.WellName : "Well log");

    // ---- painting -------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g);
        var c = Colors;
        var plot = PlotArea();
        var rects = TrackRects(plot);
        var state = g.Save();
        using (var clip = Chrome.RoundedRect(new Rectangle(1, 1, Width - 2, Height - 2), Math.Max(0, Chrome.Radius - 1))) g.SetClip(clip);
        for (var i = 0; i < Tracks.Count; i++) DrawHeader(g, c, Tracks[i], rects[i]);
        g.SetClip(plot, CombineMode.Intersect);
        for (var i = 0; i < Tracks.Count; i++)
        {
            var track = Tracks[i];
            var r = rects[i];
            using (var back = new SolidBrush(c.Surface)) g.FillRectangle(back, r);
            if (track.Kind == WellLogTrackKind.Depth) continue;
            if (track.ShowGrid) DrawGrid(g, c, track, r);
            if (track.Kind == WellLogTrackKind.Lithology) DrawLithology(g, c, r);
            if (track.Kind == WellLogTrackKind.Curves) DrawCurves(g, c, track, r);
        }

        DrawFormationTops(g, c, plot, rects);
        for (var i = 0; i < Tracks.Count; i++)
        {
            if (Tracks[i].Kind == WellLogTrackKind.Depth) DrawDepthTrack(g, c, rects[i]);
            using var border = new Pen(c.Border);
            g.DrawRectangle(border, rects[i].X, rects[i].Y, rects[i].Width - 1, rects[i].Height - 1);
        }

        if (_showCursor && _cursor is { } cursor && cursor >= _top && cursor <= _top + _span) DrawCursor(g, c, plot, rects, cursor);
        if (_data == null || _data.Depths.Length == 0)
        {
            Chrome.DrawText(g, "No log data", Font, plot, c.Muted, ContentAlignment.MiddleCenter, back: c.Surface);
        }

        g.Restore(state);
        if (Focused) Chrome.DrawFocusRing(g, new Rectangle(0, 0, Width, Height), c);
    }

    private void DrawHeader(Graphics g, ControlColors c, WellLogTrackSpec track, Rectangle r)
    {
        var rect = new Rectangle(r.X, 1, r.Width, _headerHeight);
        Chrome.FillHeader(g, rect, c.Header, c);
        using (var border = new Pen(c.Border)) g.DrawRectangle(border, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
        var y = rect.Y + S(4);
        Chrome.DrawText(g, track.Title, BoldFont, new Rectangle(rect.X + S(4), y, rect.Width - S(8), BoldFont.Height), c.Text, ContentAlignment.MiddleCenter, back: c.Header);
        y += BoldFont.Height + S(2);
        if (track.Kind == WellLogTrackKind.Depth)
        {
            Chrome.DrawText(g, "(" + (_data?.DepthUnit ?? "m") + ")", Font, new Rectangle(rect.X + S(4), y, rect.Width - S(8), Font.Height), c.Muted, ContentAlignment.MiddleCenter, back: c.Header);
            return;
        }
        if (track.Kind != WellLogTrackKind.Curves) return;
        foreach (var style in track.Curves)
        {
            var color = Color.FromArgb(style.ColorArgb);
            var curve = _data?.Find(style.Mnemonic);
            var label = style.Mnemonic + (curve != null && curve.Unit.Length > 0 ? " (" + curve.Unit + ")" : string.Empty);
            var min = style.Minimum.ToString("0.###", CultureInfo.CurrentCulture);
            var max = style.Maximum.ToString("0.###", CultureInfo.CurrentCulture);
            var row = new Rectangle(rect.X + S(4), y, rect.Width - S(8), RowHeight);
            var sideWidth = Math.Max(Chrome.MeasureText(min, Font), Chrome.MeasureText(max, Font)) + S(2);
            using (var pen = new Pen(color, Math.Max(2f, style.LineWidth + 0.5f)) { DashStyle = style.Dashed ? DashStyle.Dash : DashStyle.Solid })
            {
                g.DrawLine(pen, row.X + sideWidth + S(2), row.Y + RowHeight / 2, row.Right - sideWidth - S(2), row.Y + RowHeight / 2);
            }

            Chrome.DrawText(g, min, Font, new Rectangle(row.X, row.Y, sideWidth, row.Height), c.Muted, ContentAlignment.MiddleLeft, back: c.Header);
            Chrome.DrawText(g, max, Font, new Rectangle(row.Right - sideWidth, row.Y, sideWidth, row.Height), c.Muted, ContentAlignment.MiddleRight, back: c.Header);
            var labelWidth = Chrome.MeasureText(label, Font) + S(6);
            var mid = new Rectangle(row.X + row.Width / 2 - labelWidth / 2, row.Y, labelWidth, row.Height);
            if (mid.Width < row.Width - sideWidth * 2)
            {
                using (var plate = new SolidBrush(c.Header)) g.FillRectangle(plate, mid);
                Chrome.DrawText(g, label, Font, mid, color, ContentAlignment.MiddleCenter, back: c.Header);
            }

            y += RowHeight;
        }
    }

    private double DepthStep(Rectangle plot)
    {
        var wanted = _span / Math.Max(1, plot.Height / (double)S(54));
        return DepthSteps.FirstOrDefault(s => s >= wanted) is var step && step > 0 ? step : DepthSteps[DepthSteps.Length - 1];
    }

    private void DrawGrid(Graphics g, ControlColors c, WellLogTrackSpec track, Rectangle r)
    {
        var plot = new Rectangle(r.X, r.Y, r.Width, r.Height);
        var step = DepthStep(plot);
        using var minor = new Pen(Chrome.Blend(c.Border, c.Surface, 0.65), 1f);
        using var major = new Pen(Chrome.Blend(c.Border, c.Surface, 0.3), 1f);
        for (var d = Math.Ceiling(_top / (step / 5)) * (step / 5); d <= _top + _span; d += step / 5)
        {
            var y = DepthToY(d, plot);
            var isMajor = Math.Abs(d / step - Math.Round(d / step)) < 1e-6;
            g.DrawLine(isMajor ? major : minor, r.X, y, r.Right, y);
        }

        var first = track.Curves.FirstOrDefault();
        if (first == null) return;
        if (first.IsLogarithmic && first.Minimum > 0 && first.Maximum > first.Minimum)
        {
            var low = Math.Floor(Math.Log10(first.Minimum));
            var high = Math.Ceiling(Math.Log10(first.Maximum));
            for (var decade = low; decade <= high; decade++)
            {
                for (var m = 1; m <= 9; m++)
                {
                    var v = m * Math.Pow(10, decade);
                    var n = first.Normalize(v);
                    if (double.IsNaN(n) || n < 0 || n > 1) continue;
                    var x = r.X + (float)(n * r.Width);
                    g.DrawLine(m == 1 ? major : minor, x, r.Y, x, r.Bottom);
                }
            }
        }
        else
        {
            for (var i = 1; i < 10; i++)
            {
                var x = r.X + r.Width * i / 10f;
                g.DrawLine(i == 5 ? major : minor, x, r.Y, x, r.Bottom);
            }
        }
    }

    private void DrawLithology(Graphics g, ControlColors c, Rectangle r)
    {
        foreach (var interval in Lithology)
        {
            if (interval.BaseDepth < _top || interval.TopDepth > _top + _span) continue;
            var y1 = DepthToY(Math.Max(interval.TopDepth, _top), r);
            var y2 = DepthToY(Math.Min(interval.BaseDepth, _top + _span), r);
            if (y2 - y1 < 1) continue;
            var color = Color.FromArgb(interval.ColorArgb);
            var rect = new RectangleF(r.X + 1, y1, r.Width - 2, y2 - y1);
            using (var brush = new SolidBrush(Color.FromArgb(200, color))) g.FillRectangle(brush, rect);
            using (var pen = new Pen(Color.FromArgb(220, Chrome.Blend(color, Color.Black, 0.35)))) g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
            if (rect.Height >= Font.Height + S(2))
            {
                var fore = (color.R * 299 + color.G * 587 + color.B * 114) / 1000 > 150 ? Color.Black : Color.White;
                Chrome.DrawText(g, interval.Name, Font, Rectangle.Round(rect), fore, ContentAlignment.MiddleCenter, back: Chrome.Blend(color, c.Surface, 0.22));
            }
        }
    }

    private int FirstIndex(double depth)
    {
        var d = _data!.Depths;
        int lo = 0, hi = d.Length - 1;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (d[mid] < depth) lo = mid + 1; else hi = mid;
        }

        return Math.Max(0, lo - 1);
    }

    private void DrawCurves(Graphics g, ControlColors c, WellLogTrackSpec track, Rectangle r)
    {
        if (_data == null || _data.Depths.Length < 2) return;
        var depths = _data.Depths;
        var i0 = FirstIndex(_top);
        var i1 = Math.Min(depths.Length - 1, FirstIndex(_top + _span) + 2);
        var stride = Math.Max(1, (int)Math.Floor((i1 - i0) / (double)Math.Max(1, r.Height * 2)));
        var oldSmoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var style in track.Curves)
        {
            var curve = _data.Find(style.Mnemonic);
            if (curve == null) continue;
            if (style.Fill != WellLogFill.None) DrawFill(g, track, style, curve, r, i0, i1, stride);
        }

        foreach (var style in track.Curves)
        {
            var curve = _data.Find(style.Mnemonic);
            if (curve == null) continue;
            using var pen = new Pen(Color.FromArgb(style.ColorArgb), style.LineWidth) { LineJoin = LineJoin.Round, DashStyle = style.Dashed ? DashStyle.Dash : DashStyle.Solid };
            foreach (var segment in Segments(curve, style, r, i0, i1, stride))
            {
                if (segment.Count > 1) g.DrawLines(pen, segment.ToArray());
            }
        }

        g.SmoothingMode = oldSmoothing;
    }

    private float X(WellLogCurveStyle style, double value, Rectangle r)
    {
        var n = style.Normalize(value);
        if (double.IsNaN(n) || double.IsInfinity(n)) return float.NaN;
        n = Math.Clamp(n, -0.04, 1.04);
        var x = r.X + (float)(n * r.Width);
        return RightToLeft == RightToLeft.Yes ? r.Right - (x - r.X) : x;
    }

    private IEnumerable<List<PointF>> Segments(WellLogCurve curve, WellLogCurveStyle style, Rectangle r, int i0, int i1, int stride)
    {
        var current = new List<PointF>();
        for (var i = i0; i <= i1; i += stride)
        {
            var x = X(style, curve.Values[i], r);
            if (float.IsNaN(x))
            {
                if (current.Count > 0) { yield return current; current = new List<PointF>(); }
                continue;
            }

            current.Add(new PointF(x, DepthToY(_data!.Depths[i], r)));
        }

        if (current.Count > 0) yield return current;
    }

    private void DrawFill(Graphics g, WellLogTrackSpec track, WellLogCurveStyle style, WellLogCurve curve, Rectangle r, int i0, int i1, int stride)
    {
        var fill = Color.FromArgb(style.FillColorArgb != 0 ? style.FillColorArgb : unchecked((int)0x552B7BEA));
        if (style.Fill is WellLogFill.ToLeftEdge or WellLogFill.ToRightEdge or WellLogFill.ToBaseline)
        {
            var edge = style.Fill == WellLogFill.ToLeftEdge ? r.X : style.Fill == WellLogFill.ToRightEdge ? r.Right : X(style, style.Baseline, r);
            if (RightToLeft == RightToLeft.Yes && style.Fill != WellLogFill.ToBaseline) edge = style.Fill == WellLogFill.ToLeftEdge ? r.Right : r.X;
            using var brush = new SolidBrush(fill);
            foreach (var seg in Segments(curve, style, r, i0, i1, stride))
            {
                if (seg.Count < 2) continue;
                var poly = new List<PointF> { new(edge, seg[0].Y) };
                poly.AddRange(seg);
                poly.Add(new PointF(edge, seg[seg.Count - 1].Y));
                g.FillPolygon(brush, poly.ToArray());
            }

            return;
        }

        var other = style.FillAgainst == null ? null : track.Curves.FirstOrDefault(s => string.Equals(s.Mnemonic, style.FillAgainst, StringComparison.OrdinalIgnoreCase));
        var otherCurve = other == null ? null : _data!.Find(other.Mnemonic);
        if (other == null || otherCurve == null) return;
        var below = Color.FromArgb(style.FillColorBelowArgb != 0 ? style.FillColorBelowArgb : unchecked((int)0x66808080));
        var upper = new List<PointF>();
        var lower = new List<PointF>();
        var runSign = 0;
        void Flush()
        {
            if (upper.Count > 1)
            {
                var poly = new List<PointF>(upper);
                for (var k = lower.Count - 1; k >= 0; k--) poly.Add(lower[k]);
                using var brush = new SolidBrush(runSign >= 0 ? fill : below);
                g.FillPolygon(brush, poly.ToArray());
            }

            upper.Clear();
            lower.Clear();
        }

        for (var i = i0; i <= i1; i += stride)
        {
            var xa = X(style, curve.Values[i], r);
            var xb = X(other, otherCurve.Values[i], r);
            if (float.IsNaN(xa) || float.IsNaN(xb)) { Flush(); runSign = 0; continue; }
            var sign = xa >= xb ? 1 : -1;
            var y = DepthToY(_data!.Depths[i], r);
            if (upper.Count > 0 && sign != runSign)
            {
                var yPrev = upper[upper.Count - 1].Y;
                var dPrev = upper[upper.Count - 1].X - lower[lower.Count - 1].X;
                var dNow = xa - xb;
                var t = Math.Abs(dPrev) / Math.Max(1e-6f, Math.Abs(dPrev) + Math.Abs(dNow));
                var xc = upper[upper.Count - 1].X + (xa - upper[upper.Count - 1].X) * t;
                var yc = yPrev + (y - yPrev) * t;
                upper.Add(new PointF(xc, yc));
                lower.Add(new PointF(xc, yc));
                Flush();
                upper.Add(new PointF(xc, yc));
                lower.Add(new PointF(xc, yc));
            }

            runSign = sign;
            upper.Add(new PointF(xa, y));
            lower.Add(new PointF(xb, y));
        }

        Flush();
    }

    private void DrawFormationTops(Graphics g, ControlColors c, Rectangle plot, Rectangle[] rects)
    {
        if (rects.Length == 0) return;
        var left = rects.Min(r => r.X);
        var right = rects.Max(r => r.Right);
        foreach (var top in Formations)
        {
            if (top.Depth < _top || top.Depth > _top + _span) continue;
            var y = DepthToY(top.Depth, plot);
            var color = Color.FromArgb(top.ColorArgb);
            using (var pen = new Pen(color, 1.6f) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, left, y, right, y);
            var width = Chrome.MeasureText(top.Name, BoldFont) + S(10);
            var rect = new Rectangle(RightToLeft == RightToLeft.Yes ? left + S(4) : right - width - S(4), (int)y - BoldFont.Height - S(2), width, BoldFont.Height + S(2));
            Chrome.FillRounded(g, rect, c.Surface, S(3));
            Chrome.DrawRoundedBorder(g, rect, color, S(3));
            Chrome.DrawText(g, top.Name, BoldFont, rect, c.Text, ContentAlignment.MiddleCenter, back: c.Surface);
        }
    }

    private void DrawDepthTrack(Graphics g, ControlColors c, Rectangle r)
    {
        using var back = new SolidBrush(Chrome.Blend(c.Surface, c.Header, 0.4));
        g.FillRectangle(back, r);
        var step = DepthStep(r);
        using var tick = new Pen(c.Muted);
        for (var d = Math.Ceiling(_top / step) * step; d <= _top + _span; d += step)
        {
            var y = DepthToY(d, r);
            g.DrawLine(tick, r.X, y, r.Right, y);
            var text = d.ToString("0.##", CultureInfo.CurrentCulture);
            var rect = new Rectangle(r.X + S(3), (int)y - Font.Height - 1, r.Width - S(6), Font.Height);
            Chrome.DrawText(g, text, Font, rect, c.Text, ContentAlignment.MiddleCenter, back: Chrome.Blend(c.Surface, c.Header, 0.4));
        }
    }

    private void DrawCursor(Graphics g, ControlColors c, Rectangle plot, Rectangle[] rects, double depth)
    {
        var y = DepthToY(depth, plot);
        using (var pen = new Pen(c.Danger, 1.4f)) g.DrawLine(pen, plot.X, y, plot.Right, y);
        if (_data == null) return;
        for (var i = 0; i < Tracks.Count; i++)
        {
            var track = Tracks[i];
            var r = rects[i];
            var lines = new List<(string Text, Color Color)>();
            if (track.Kind == WellLogTrackKind.Depth) lines.Add((depth.ToString("0.00", CultureInfo.CurrentCulture) + " " + _data.DepthUnit, c.Text));
            else if (track.Kind == WellLogTrackKind.Curves)
            {
                foreach (var style in track.Curves)
                {
                    var curve = _data.Find(style.Mnemonic);
                    if (curve == null) continue;
                    var v = _data.ValueAt(curve, depth);
                    lines.Add((style.Mnemonic + " " + (double.IsNaN(v) ? "—" : v.ToString("0.###", CultureInfo.CurrentCulture)), Color.FromArgb(style.ColorArgb)));
                }
            }
            else
            {
                var interval = Lithology.FirstOrDefault(l => depth >= l.TopDepth && depth <= l.BaseDepth);
                if (interval != null) lines.Add((interval.Name, c.Text));
            }

            if (lines.Count == 0) continue;
            var width = lines.Max(l => Chrome.MeasureText(l.Text, Font)) + S(10);
            var height = lines.Count * Font.Height + S(6);
            var rect = new Rectangle(r.Right - width - S(3), (int)y + S(3), width, height);
            if (rect.Bottom > plot.Bottom) rect.Y = (int)y - height - S(3);
            if (rect.Left < r.Left) rect.X = r.Left + S(2);
            Chrome.FillRounded(g, rect, c.Surface, S(3));
            Chrome.DrawRoundedBorder(g, rect, c.Border, S(3));
            for (var k = 0; k < lines.Count; k++)
            {
                Chrome.DrawText(g, lines[k].Text, Font, new Rectangle(rect.X + S(5), rect.Y + S(3) + k * Font.Height, rect.Width - S(10), Font.Height), lines[k].Color, ContentAlignment.MiddleLeft, back: c.Surface);
            }
        }
    }
}
