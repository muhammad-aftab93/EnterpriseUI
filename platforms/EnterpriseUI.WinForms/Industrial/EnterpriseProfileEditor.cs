using System.ComponentModel;
using System.Drawing.Drawing2D;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

/// <summary>Look of one curve in an <see cref="EnterpriseProfileEditorControl"/>.</summary>
public sealed class ProfileCurveStyle
{
    /// <summary>Line colour; empty picks a colour from the theme.</summary>
    public Color LineColor { get; set; } = Color.Empty;

    public float Thickness { get; set; } = 2.5f;
    public DashStyle Dash { get; set; } = DashStyle.Solid;

    /// <summary>Fill the area under the curve with a translucent tint.</summary>
    public bool Fill { get; set; }
}

public sealed class ProfilePointEventArgs : EventArgs
{
    public ProfilePointEventArgs(int curveIndex, int pointIndex)
    {
        CurveIndex = curveIndex;
        PointIndex = pointIndex;
    }

    public int CurveIndex { get; }
    public int PointIndex { get; }
}

/// <summary>
/// Editable profile: one or more curves (continuous with movable points, or discrete with one value per slot) over labelled axes with a help grid.
/// Points can be dragged, added by double-click or Insert, removed by double-click or Delete and moved with the keyboard; the whole curve can be shifted by a level step.
/// The model (<see cref="Profiles"/>) enforces point counts, ranges and the ordering of points. As a preview (no editing) it is a compact thumbnail that raises <see cref="Activated"/> when clicked.
/// </summary>
[DefaultEvent("CurveEdited")]
public class EnterpriseProfileEditorControl : EnterpriseControlBase
{
    private readonly Dictionary<int, ProfileCurveStyle> _styles = new();
    private readonly ThemedToolTip _tip;
    private bool _editable = true;
    private bool _preview;
    private bool _showGrid = true;
    private bool _showTooltips = true;
    private bool _showPoints = true;
    private string _title = string.Empty;
    private double _levelStep = 5;
    private int _selectedPoint = -1;
    private int _hotCurve = -1;
    private int _hotPoint = -1;
    private int _dragPoint = -1;
    private bool _dragged;

    public EnterpriseProfileEditorControl()
    {
        Size = new Size(420, 260);
        AccessibleRole = AccessibleRole.Graphic;
        _tip = new ThemedToolTip(() => Colors, () => Font);
        Profiles = new ProfileSet();
        Profiles.Changed += (_, _) => Invalidate();
        Profiles.ActiveChanged += (_, _) =>
        {
            _selectedPoint = -1;
            Invalidate();
            ActiveCurveChanged?.Invoke(this, EventArgs.Empty);
        };
        Profiles.XAxis.Title = "Time";
        Profiles.XAxis.Unit = "%";
        Profiles.YAxis.Title = "Value";
        Profiles.YAxis.Unit = "%";
    }

    /// <summary>The curves and axes being edited.</summary>
    [Browsable(false)]
    public ProfileSet Profiles { get; }

    [Browsable(false)]
    public ProfileCurve? ActiveCurve => Profiles.Active;

    [DefaultValue(true)]
    public bool Editable
    {
        get => _editable;
        set { _editable = value; Cursor = value && !_preview ? Cursors.Default : Cursors.Hand; Invalidate(); }
    }

    /// <summary>Compact thumbnail without axis labels; clicking it raises <see cref="Activated"/> instead of editing.</summary>
    [DefaultValue(false)]
    public bool Preview
    {
        get => _preview;
        set { _preview = value; Cursor = value ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }

    [DefaultValue(true)]
    public bool ShowGrid
    {
        get => _showGrid;
        set { _showGrid = value; Invalidate(); }
    }

    [DefaultValue(true)]
    public bool ShowTooltips
    {
        get => _showTooltips;
        set => _showTooltips = value;
    }

    [DefaultValue(true)]
    public bool ShowPoints
    {
        get => _showPoints;
        set { _showPoints = value; Invalidate(); }
    }

    [DefaultValue("")]
    [Localizable(true)]
    public string Title
    {
        get => _title;
        set { _title = value ?? string.Empty; Invalidate(); }
    }

    /// <summary>Amount added or removed by <see cref="ShiftActiveCurve"/> and PageUp or PageDown, in value units.</summary>
    [DefaultValue(5.0)]
    public double LevelStep
    {
        get => _levelStep;
        set => _levelStep = Math.Max(0.001, value);
    }

    [Browsable(false)]
    public int SelectedPoint
    {
        get => _selectedPoint;
        set
        {
            var count = Profiles.Active?.Count ?? 0;
            var v = count == 0 ? -1 : Math.Clamp(value, -1, count - 1);
            if (v == _selectedPoint) return;
            _selectedPoint = v;
            Invalidate();
            SelectedPointChanged?.Invoke(this, new ProfilePointEventArgs(Profiles.ActiveIndex, v));
        }
    }

    /// <summary>A point was moved, added or removed, or the curve was shifted by the user.</summary>
    public event EventHandler<ProfilePointEventArgs>? CurveEdited;

    public event EventHandler<ProfilePointEventArgs>? SelectedPointChanged;
    public event EventHandler? ActiveCurveChanged;

    /// <summary>A preview was clicked or activated with Enter or Space.</summary>
    public event EventHandler? Activated;

    public ProfileCurveStyle GetStyle(int curveIndex)
    {
        if (!_styles.TryGetValue(curveIndex, out var style)) _styles[curveIndex] = style = new ProfileCurveStyle();
        return style;
    }

    public void SetStyle(int curveIndex, ProfileCurveStyle style)
    {
        _styles[curveIndex] = style;
        Invalidate();
    }

    /// <summary>Adds a point to the active curve in the widest gap; returns false when the limit is reached.</summary>
    public bool AddPoint()
    {
        var curve = Profiles.Active;
        if (curve == null || !_editable || !curve.TryAdd(out var index)) return false;
        _selectedPoint = index;
        Edited(index);
        return true;
    }

    public bool RemoveSelectedPoint()
    {
        var curve = Profiles.Active;
        if (curve == null || !_editable || _selectedPoint < 0 || !curve.TryRemove(_selectedPoint)) return false;
        var removed = _selectedPoint;
        _selectedPoint = Math.Min(removed, curve.Count - 1);
        Edited(removed);
        return true;
    }

    /// <summary>Raises or lowers the whole active curve by <see cref="LevelStep"/> times <paramref name="steps"/>.</summary>
    public void ShiftActiveCurve(int steps)
    {
        var curve = Profiles.Active;
        if (curve == null || !_editable || steps == 0) return;
        curve.Shift(steps * _levelStep);
        Edited(-1);
    }

    /// <summary>Draws the profile into a bitmap (without the interactive highlights), for thumbnails and reports.</summary>
    public Bitmap GetBitmap(Size size)
    {
        var bitmap = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bitmap);
        Chrome.PrepareOffscreen(g);
        Render(g, new Rectangle(Point.Empty, bitmap.Size), _preview || size.Width < 200, false);
        return bitmap;
    }

    private void Edited(int point)
    {
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        CurveEdited?.Invoke(this, new ProfilePointEventArgs(Profiles.ActiveIndex, point));
    }

    // ---- geometry ----------------------------------------------------------------------------

    private Font SmallFont => Font;

    private Rectangle PlotArea(Rectangle bounds, bool compact)
    {
        if (compact) return Rectangle.Inflate(bounds, -S(4), -S(4));
        var left = S(8) + (_axisLabelWidth > 0 ? _axisLabelWidth : S(36));
        var bottom = SmallFont.Height + S(8) + (Profiles.XAxis.Title.Length > 0 ? SmallFont.Height + S(2) : 0);
        var top = S(8) + (_title.Length > 0 ? BoldFont.Height + S(4) : 0);
        return new Rectangle(bounds.X + left, bounds.Y + top, Math.Max(10, bounds.Width - left - S(14)), Math.Max(10, bounds.Height - top - bottom));
    }

    private int _axisLabelWidth;

    private PointF ToPixel(ProfileCurve curve, ProfilePoint p, Rectangle plot)
    {
        float x;
        if (curve.Discrete)
        {
            var count = Math.Max(1, curve.Count);
            x = plot.X + (float)((p.X + 0.5) * plot.Width / count);
        }
        else
        {
            x = plot.X + (float)(Profiles.XAxis.ToFraction(p.X) * plot.Width);
        }

        if (RightToLeft == RightToLeft.Yes) x = plot.Right - (x - plot.X);
        var y = plot.Bottom - (float)(Profiles.YAxis.ToFraction(p.Y) * plot.Height);
        return new PointF(x, y);
    }

    private (double x, double y) FromPixel(ProfileCurve curve, Point pixel, Rectangle plot)
    {
        var px = RightToLeft == RightToLeft.Yes ? plot.Right - (pixel.X - plot.X) : pixel.X;
        var fy = 1 - (pixel.Y - plot.Y) / (double)Math.Max(1, plot.Height);
        var y = Profiles.YAxis.FromFraction(fy);
        var fx = (px - plot.X) / (double)Math.Max(1, plot.Width);
        var x = curve.Discrete ? Math.Clamp(fx * curve.Count - 0.5, 0, Math.Max(0, curve.Count - 1)) : Profiles.XAxis.FromFraction(fx);
        return (x, y);
    }

    private Color CurveColor(int index)
    {
        var style = GetStyle(index);
        if (!style.LineColor.IsEmpty) return style.LineColor;
        var c = Colors;
        return (index % 4) switch { 0 => c.Primary, 1 => c.Warning, 2 => c.Success, _ => c.Danger };
    }

    private (int curve, int point) HitTest(Point p)
    {
        var plot = PlotArea(ClientRectangle, _preview);
        var radius = S(8);
        for (var pass = 0; pass < 2; pass++)
        {
            for (var ci = Profiles.Curves.Count - 1; ci >= 0; ci--)
            {
                if ((pass == 0) != (ci == Profiles.ActiveIndex)) continue;
                var curve = Profiles.Curves[ci];
                for (var i = 0; i < curve.Count; i++)
                {
                    var px = ToPixel(curve, curve.Points[i], plot);
                    if ((px.X - p.X) * (px.X - p.X) + (px.Y - p.Y) * (px.Y - p.Y) <= radius * radius) return (ci, i);
                }
            }
        }

        return (-1, -1);
    }

    // ---- mouse -------------------------------------------------------------------------------

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Focused) Focus();
        if (e.Button != MouseButtons.Left) return;
        if (_preview)
        {
            Activated?.Invoke(this, EventArgs.Empty);
            return;
        }

        var (ci, pi) = HitTest(e.Location);
        if (ci >= 0)
        {
            if (ci != Profiles.ActiveIndex) Profiles.ActiveIndex = ci;
            SelectedPoint = pi;
            if (_editable)
            {
                _dragPoint = pi;
                _dragged = false;
                Capture = true;
            }
        }
        else
        {
            SelectedPoint = -1;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var curve = Profiles.Active;
        if (_dragPoint >= 0 && curve != null && _editable)
        {
            var plot = PlotArea(ClientRectangle, false);
            var (x, y) = FromPixel(curve, e.Location, plot);
            if (curve.TryMove(_dragPoint, x, y))
            {
                _dragged = true;
                Edited(_dragPoint);
            }

            ShowTip(curve, _dragPoint, e.Location);
            return;
        }

        var (ci, pi) = _preview ? (-1, -1) : HitTest(e.Location);
        if (ci != _hotCurve || pi != _hotPoint)
        {
            _hotCurve = ci;
            _hotPoint = pi;
            Invalidate();
        }

        if (ci >= 0 && pi >= 0) ShowTip(Profiles.Curves[ci], pi, e.Location);
        else _tip.Hide();
        Cursor = ci >= 0 && _editable ? (Profiles.Curves[ci].Discrete ? Cursors.SizeNS : Cursors.SizeAll) : _preview ? Cursors.Hand : Cursors.Default;
    }

    private void ShowTip(ProfileCurve curve, int index, Point at)
    {
        if (!_showTooltips || index < 0 || index >= curve.Count) return;
        var p = curve.Points[index];
        var x = curve.Discrete ? $"{Profiles.XAxis.Title} {index + 1}".Trim() : $"{Profiles.XAxis.Title} {Profiles.XAxis.Format(p.X)}".Trim();
        var name = curve.Name.Length > 0 ? curve.Name + ": " : string.Empty;
        _tip.Show(this, $"{name}{x}, {Profiles.YAxis.Title} {Profiles.YAxis.Format(p.Y)}".Replace("  ", " "), new Point(at.X + S(14), at.Y - S(30)));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragPoint >= 0) Capture = false;
        _dragPoint = -1;
        _ = _dragged;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hotCurve = _hotPoint = -1;
        _tip.Hide();
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        var curve = Profiles.Active;
        if (_preview || !_editable || curve == null) return;
        var (ci, pi) = HitTest(e.Location);
        if (ci == Profiles.ActiveIndex && pi >= 0)
        {
            SelectedPoint = pi;
            RemoveSelectedPoint();
            return;
        }

        var plot = PlotArea(ClientRectangle, false);
        if (!plot.Contains(e.Location)) return;
        var (x, _) = FromPixel(curve, e.Location, plot);
        if (curve.TryAdd(x, out var index))
        {
            _selectedPoint = index;
            Edited(index);
        }
    }

    // ---- keyboard ----------------------------------------------------------------------------

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Insert or Keys.Delete or Keys.Enter or Keys.Add or Keys.Subtract:
                return true;
        }

        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var curve = Profiles.Active;
        if (curve == null) return;
        var rtl = RightToLeft == RightToLeft.Yes;
        var step = e.Shift ? 5 : 1;
        switch (e.KeyCode)
        {
            case Keys.Enter or Keys.Space when _preview:
                Activated?.Invoke(this, EventArgs.Empty);
                break;
            case Keys.Left when !e.Control:
                SelectedPoint = _selectedPoint < 0 ? (rtl ? 0 : curve.Count - 1) : _selectedPoint + (rtl ? 1 : -1);
                break;
            case Keys.Right when !e.Control:
                SelectedPoint = _selectedPoint < 0 ? (rtl ? curve.Count - 1 : 0) : _selectedPoint + (rtl ? -1 : 1);
                break;
            case Keys.Left or Keys.Right when e.Control && _editable && _selectedPoint >= 0 && !curve.Discrete:
            {
                var dx = (curve.SnapX > 0 ? curve.SnapX : 1) * step * (e.KeyCode == Keys.Left ? -1 : 1) * (rtl ? -1 : 1);
                var p = curve.Points[_selectedPoint];
                if (curve.TryMove(_selectedPoint, p.X + dx, p.Y)) Edited(_selectedPoint);
                break;
            }
            case Keys.Up or Keys.Down when _editable && _selectedPoint >= 0:
            {
                var dy = (curve.SnapY > 0 ? curve.SnapY : 1) * step * (e.KeyCode == Keys.Up ? 1 : -1);
                var p = curve.Points[_selectedPoint];
                if (curve.TryMove(_selectedPoint, p.X, p.Y + dy)) Edited(_selectedPoint);
                break;
            }
            case Keys.PageUp:
                ShiftActiveCurve(1);
                break;
            case Keys.PageDown:
                ShiftActiveCurve(-1);
                break;
            case Keys.Insert or Keys.Add:
                AddPoint();
                break;
            case Keys.Delete or Keys.Subtract:
                RemoveSelectedPoint();
                break;
            case Keys.Tab when e.Control && Profiles.Curves.Count > 1:
                Profiles.ActiveIndex = (Profiles.ActiveIndex + 1) % Profiles.Curves.Count;
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () =>
        {
            var curve = Profiles.Active;
            if (curve == null) return "No curve";
            var text = $"{(curve.Name.Length > 0 ? curve.Name + ": " : string.Empty)}{curve.Count} points";
            if (_selectedPoint >= 0 && _selectedPoint < curve.Count)
            {
                var p = curve.Points[_selectedPoint];
                text += $", point {_selectedPoint + 1} at {Profiles.XAxis.Format(p.X)}, {Profiles.YAxis.Format(p.Y)}";
            }

            return curve.IsValid ? text : text + ", invalid";
        }, name: () => _title.Length > 0 ? _title : "Profile");

    // ---- painting ----------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        Render(e.Graphics, ClientRectangle, _preview, true);
    }

    private void Render(Graphics g, Rectangle bounds, bool compact, bool interactive)
    {
        Chrome.Prepare(g);
        var c = Colors;
        var surface = Parent?.BackColor ?? c.Surface;
        if (!interactive) surface = c.Surface;
        g.Clear(surface);
        if (_axisLabelWidth == 0 && !compact) _axisLabelWidth = MeasureAxisLabels();
        var plot = PlotArea(bounds, compact);
        var plotBack = Chrome.Blend(c.Surface, c.Alt, 0.55);
        using (var back = new SolidBrush(plotBack)) g.FillRectangle(back, plot);
        var font = SmallFont;
        var xAxis = Profiles.XAxis;
        var yAxis = Profiles.YAxis;
        var active = Profiles.Active;
        var discrete = active?.Discrete ?? false;

        if (_showGrid)
        {
            using var grid = new Pen(Color.FromArgb(120, c.Border));
            using var minor = new Pen(Color.FromArgb(60, c.Border));
            foreach (var v in yAxis.MinorValues()) DrawHLine(g, minor, plot, yAxis.ToFraction(v));
            foreach (var v in yAxis.LabelValues()) DrawHLine(g, grid, plot, yAxis.ToFraction(v));
            if (!discrete)
            {
                foreach (var v in xAxis.MinorValues()) DrawVLine(g, minor, plot, xAxis.ToFraction(v));
                foreach (var v in xAxis.LabelValues()) DrawVLine(g, grid, plot, xAxis.ToFraction(v));
            }
            else if (active != null)
            {
                for (var i = 0; i < active.Count; i++) DrawVLine(g, grid, plot, (i + 0.5) / Math.Max(1, active.Count));
            }
        }

        if (!compact)
        {
            foreach (var v in Thin(yAxis.LabelValues(), plot.Height * yAxis.LabelStep / yAxis.Range, font.Height + S(2)))
            {
                var y = plot.Bottom - (int)(yAxis.ToFraction(v) * plot.Height);
                Chrome.DrawText(g, v.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture), font, new Rectangle(bounds.X, y - font.Height / 2, plot.X - bounds.X - S(4), font.Height), c.Muted, ContentAlignment.MiddleRight, back: surface);
            }

            if (discrete && active != null)
            {
                for (var i = 0; i < active.Count; i++)
                {
                    var x = plot.X + (int)((i + 0.5) * plot.Width / Math.Max(1, active.Count));
                    if (RightToLeft == RightToLeft.Yes) x = plot.Right - (x - plot.X);
                    Chrome.DrawText(g, (i + 1).ToString(System.Globalization.CultureInfo.CurrentCulture), font, new Rectangle(x - S(14), plot.Bottom + S(3), S(28), font.Height), c.Muted, ContentAlignment.MiddleCenter, back: surface);
                }
            }
            else
            {
                foreach (var v in Thin(xAxis.LabelValues(), plot.Width * xAxis.LabelStep / xAxis.Range, S(36)))
                {
                    var fraction = xAxis.ToFraction(v);
                    var x = plot.X + (int)(fraction * plot.Width);
                    if (RightToLeft == RightToLeft.Yes) x = plot.Right - (x - plot.X);
                    Chrome.DrawText(g, v.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture), font, new Rectangle(x - S(20), plot.Bottom + S(3), S(40), font.Height), c.Muted, ContentAlignment.MiddleCenter, back: surface);
                }
            }

            if (xAxis.Title.Length > 0 || xAxis.Unit.Length > 0)
                Chrome.DrawText(g, (xAxis.Title + (xAxis.Unit.Length > 0 ? $" [{xAxis.Unit}]" : string.Empty)).Trim(), font, new Rectangle(plot.X, bounds.Bottom - font.Height - S(2), plot.Width, font.Height), c.Text, ContentAlignment.MiddleCenter, back: surface);
            if (_title.Length > 0) Chrome.DrawText(g, _title, BoldFont, new Rectangle(plot.X, bounds.Y + S(4), plot.Width, BoldFont.Height), c.Text, ContentAlignment.MiddleLeft, back: surface);
            if (yAxis.Title.Length > 0 || yAxis.Unit.Length > 0)
            {
                var state = g.Save();
                g.TranslateTransform(bounds.X + S(2), plot.Y + plot.Height / 2f);
                g.RotateTransform(-90);
                using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near };
                using var brush = new SolidBrush(c.Muted);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.DrawString((yAxis.Title + (yAxis.Unit.Length > 0 ? $" [{yAxis.Unit}]" : string.Empty)).Trim(), font, brush, 0, 0, sf);
                g.Restore(state);
            }
        }

        using (var border = new Pen(c.Border)) g.DrawRectangle(border, plot.X, plot.Y, plot.Width - 1, plot.Height - 1);

        var gstate = g.Save();
        g.IntersectClip(Rectangle.Inflate(plot, S(8), S(8)));
        for (var pass = 0; pass < 2; pass++)
        {
            for (var ci = 0; ci < Profiles.Curves.Count; ci++)
            {
                var isActive = ci == Profiles.ActiveIndex;
                if (isActive != (pass == 1)) continue;
                DrawCurve(g, Profiles.Curves[ci], ci, plot, isActive, compact, interactive);
            }
        }

        g.Restore(gstate);

        var invalid = !Profiles.IsValid;
        if (invalid)
        {
            using var pen = new Pen(c.Danger, Math.Max(2f, S(compact ? 4 : 3)));
            g.DrawRectangle(pen, bounds.X + pen.Width / 2, bounds.Y + pen.Width / 2, bounds.Width - pen.Width, bounds.Height - pen.Width);
        }
        else if (interactive && Focused && !compact) Chrome.DrawFocusRing(g, bounds, c, 2);
        else if (interactive && Focused && compact) Chrome.DrawFocusRing(g, bounds, c, 2);
    }

    /// <summary>Keeps every k-th label so that neighbouring labels are at least <paramref name="minimum"/> pixels apart.</summary>
    private static IReadOnlyList<double> Thin(IReadOnlyList<double> values, double pixelsBetween, int minimum)
    {
        if (values.Count < 3 || pixelsBetween >= minimum || pixelsBetween <= 0) return values;
        var k = (int)Math.Ceiling(minimum / pixelsBetween);
        return values.Where((_, i) => i % k == 0).ToList();
    }

    private int MeasureAxisLabels()
    {
        var widest = 0;
        foreach (var v in Profiles.YAxis.LabelValues()) widest = Math.Max(widest, Chrome.MeasureText(v.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture), SmallFont));
        return Math.Max(S(24), widest + S(14));
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _axisLabelWidth = 0;
    }

    private void DrawHLine(Graphics g, Pen pen, Rectangle plot, double fraction)
    {
        var y = plot.Bottom - (int)(fraction * plot.Height);
        g.DrawLine(pen, plot.X, y, plot.Right - 1, y);
    }

    private void DrawVLine(Graphics g, Pen pen, Rectangle plot, double fraction)
    {
        var x = plot.X + (int)(fraction * plot.Width);
        if (RightToLeft == RightToLeft.Yes) x = plot.Right - (x - plot.X);
        g.DrawLine(pen, x, plot.Y, x, plot.Bottom - 1);
    }

    private void DrawCurve(Graphics g, ProfileCurve curve, int index, Rectangle plot, bool isActive, bool compact, bool interactive)
    {
        if (curve.Count == 0) return;
        var c = Colors;
        var style = GetStyle(index);
        var color = CurveColor(index);
        if (!isActive && Profiles.Curves.Count > 1) color = Color.FromArgb(150, color);
        var pts = curve.Points.Select(p => ToPixel(curve, p, plot)).ToArray();
        if (curve.Discrete)
        {
            var slot = plot.Width / (float)Math.Max(1, curve.Count);
            var barWidth = Math.Max(3f, slot * 0.6f);
            var zero = plot.Bottom - (float)(Profiles.YAxis.ToFraction(Math.Clamp(0, Profiles.YAxis.Minimum, Profiles.YAxis.Maximum)) * plot.Height);
            for (var i = 0; i < pts.Length; i++)
            {
                var top = Math.Min(pts[i].Y, zero);
                var height = Math.Max(2f, Math.Abs(pts[i].Y - zero));
                using var fill = new SolidBrush(Color.FromArgb(isActive ? 150 : 70, color));
                using var line = new Pen(color, Math.Max(1f, style.Thickness / 2));
                g.FillRectangle(fill, pts[i].X - barWidth / 2, top, barWidth, height);
                g.DrawRectangle(line, pts[i].X - barWidth / 2, top, barWidth, height);
            }
        }
        else
        {
            if (style.Fill && pts.Length > 1)
            {
                var poly = pts.Concat(new[] { new PointF(pts[^1].X, plot.Bottom), new PointF(pts[0].X, plot.Bottom) }).ToArray();
                using var fill = new SolidBrush(Color.FromArgb(isActive ? 55 : 28, color));
                g.FillPolygon(fill, poly);
            }

            if (pts.Length > 1)
            {
                using var pen = new Pen(color, Math.Max(1.5f, S((int)Math.Round(style.Thickness)))) { DashStyle = style.Dash, LineJoin = LineJoin.Round };
                g.DrawLines(pen, pts);
            }
        }

        if (!_showPoints || compact && !isActive) return;
        var r = compact ? S(3) : S(5);
        for (var i = 0; i < pts.Length; i++)
        {
            var hot = interactive && index == _hotCurve && i == _hotPoint;
            var selected = interactive && isActive && i == _selectedPoint;
            var rr = selected || hot ? r + S(2) : r;
            var box = new RectangleF(pts[i].X - rr, pts[i].Y - rr, rr * 2, rr * 2);
            using var fill = new SolidBrush(selected ? color : c.Surface);
            using var edge = new Pen(color, Math.Max(1.5f, S(2)));
            g.FillEllipse(fill, box);
            g.DrawEllipse(edge, box);
        }
    }
}
