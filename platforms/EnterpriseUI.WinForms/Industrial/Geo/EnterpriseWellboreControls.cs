using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

internal static class AxisMath
{
    public static double NiceStep(double span, int targetCount)
    {
        if (span <= 0 || double.IsNaN(span)) return 1;
        var raw = span / Math.Max(1, targetCount);
        var pow = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var m = raw / pow;
        return (m <= 1 ? 1 : m <= 2 ? 2 : m <= 5 ? 5 : 10) * pow;
    }

    public static string Format(double value, double step) => value.ToString(step >= 1 ? "0" : step >= 0.1 ? "0.0" : step >= 0.01 ? "0.00" : "0.###", CultureInfo.CurrentCulture);
}

/// <summary>Completion diagram of a well along depth: casing and liner strings, tubing, packers, perforations, plugs and formations drawn to scale.</summary>
public class EnterpriseWellboreSchematicControl : EnterpriseControlBase
{
    private readonly ThemedToolTip _tip;
    private readonly List<(WellboreComponent Component, Rectangle Bounds)> _hits = new();
    private WellboreSchematicModel _model = new();
    private WellboreComponent? _selected;
    private WellboreComponent? _hover;
    private string _depthUnit = "m";
    private string _diameterUnit = "in";

    public EnterpriseWellboreSchematicControl()
    {
        Size = new Size(420, 520);
        AccessibleRole = AccessibleRole.Diagram;
        _tip = new ThemedToolTip(() => Colors, () => Font);
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public WellboreSchematicModel Model
    {
        get => _model;
        set { _model = value ?? new WellboreSchematicModel(); _selected = null; Invalidate(); }
    }

    [DefaultValue("m")]
    public string DepthUnit
    {
        get => _depthUnit;
        set { _depthUnit = value ?? "m"; Invalidate(); }
    }

    [DefaultValue("in")]
    public string DiameterUnit
    {
        get => _diameterUnit;
        set { _diameterUnit = value ?? "in"; Invalidate(); }
    }

    [Browsable(false)]
    public WellboreComponent? SelectedComponent
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value)) return;
            _selected = value;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            SelectedComponentChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? SelectedComponentChanged;

    /// <summary>Call after changing the model's components or formations.</summary>
    public void RefreshModel() => Invalidate();

    private double MaxDepth => Math.Max(1, Math.Max(_model.TotalDepth, _model.Components.Select(c => c.BaseDepth).DefaultIfEmpty(0).Max()));

    private static string Describe(WellboreComponent c, string diameterUnit, string depthUnit)
    {
        var name = c.Label.Length > 0 ? c.Label : c.Kind.ToString();
        var od = c.OuterDiameter > 0 ? " " + c.OuterDiameter.ToString("0.###", CultureInfo.CurrentCulture) + diameterUnit : string.Empty;
        return $"{name}{od}: {c.TopDepth:0.#}–{c.BaseDepth:0.#} {depthUnit}";
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = HitAt(e.Location);
        if (ReferenceEquals(hit, _hover)) return;
        _hover = hit;
        Cursor = hit != null ? Cursors.Hand : Cursors.Default;
        if (hit != null) _tip.Show(this, Describe(hit, _diameterUnit, _depthUnit), new Point(e.X + S(14), e.Y + S(10)));
        else _tip.Hide();
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = null;
        _tip.Hide();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Focused) Focus();
        if (e.Button == MouseButtons.Left) SelectedComponent = HitAt(e.Location);
    }

    private WellboreComponent? HitAt(Point p)
    {
        // Smaller (inner) components are drawn later and win; search from the end.
        for (var i = _hits.Count - 1; i >= 0; i--) if (_hits[i].Bounds.Contains(p)) return _hits[i].Component;
        return null;
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) is Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var list = _model.Components.OrderBy(c => c.TopDepth).ThenBy(c => c.Kind).ToList();
        if (list.Count == 0) return;
        var index = _selected == null ? -1 : list.IndexOf(_selected);
        switch (e.KeyCode)
        {
            case Keys.Down: SelectedComponent = list[Math.Min(list.Count - 1, index + 1)]; break;
            case Keys.Up: SelectedComponent = list[Math.Max(0, index <= 0 ? 0 : index - 1)]; break;
            case Keys.Home: SelectedComponent = list[0]; break;
            case Keys.End: SelectedComponent = list[list.Count - 1]; break;
            default: return;
        }

        e.Handled = true;
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ValueAccessibleObject(this,
        () => _selected != null ? Describe(_selected, _diameterUnit, _depthUnit) : $"{_model.Components.Count} components, total depth {_model.TotalDepth:0.#} {_depthUnit}",
        name: () => _model.WellName.Length > 0 ? "Wellbore schematic " + _model.WellName : "Wellbore schematic");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g);
        var c = Colors;
        _hits.Clear();
        var state = g.Save();
        using (var clip = Chrome.RoundedRect(new Rectangle(1, 1, Width - 2, Height - 2), Math.Max(0, Chrome.Radius - 1))) g.SetClip(clip);
        var titleH = _model.WellName.Length > 0 ? BoldFont.Height + S(10) : 0;
        if (titleH > 0) Chrome.DrawText(g, _model.WellName, BoldFont, new Rectangle(S(10), S(4), Width - S(20), BoldFont.Height + S(4)), c.Text, ContentAlignment.MiddleLeft, back: c.Surface);
        var axisW = S(54);
        var labelW = Math.Min(S(250), (int)(Width * 0.46));
        var top = 1 + titleH + S(26);
        var bottom = Height - S(14);
        var area = new Rectangle(1 + axisW, top, Math.Max(S(60), Width - 2 - axisW - labelW), Math.Max(S(40), bottom - top));
        var maxDepth = MaxDepth * 1.03;
        float Y(double depth) => area.Y + (float)(depth / maxDepth * area.Height);
        var strings = _model.Strings.ToList();
        var maxOd = strings.Select(s => s.OuterDiameter).DefaultIfEmpty(0).Max();
        var pxPerUnit = maxOd <= 0 ? S(6) : (area.Width * 0.44f) / (float)(maxOd / 2);
        var cx = area.X + area.Width / 2;
        var rtl = RightToLeft == RightToLeft.Yes;

        // ground
        var groundY = (int)Y(0);
        using (var ground = new HatchBrush(HatchStyle.WideUpwardDiagonal, Chrome.Blend(c.Muted, c.Surface, 0.5), c.Surface)) g.FillRectangle(ground, area.X, groundY - S(12), area.Width, S(12));
        using (var line = new Pen(c.Text, 1.5f)) g.DrawLine(line, area.X, groundY, area.Right, groundY);

        // formations
        var tops = _model.Formations.OrderBy(f => f.Depth).ToList();
        for (var i = 0; i < tops.Count; i++)
        {
            var y1 = Y(tops[i].Depth);
            var y2 = i + 1 < tops.Count ? Y(tops[i + 1].Depth) : Y(maxDepth);
            var color = Color.FromArgb(tops[i].ColorArgb);
            using (var brush = new SolidBrush(Color.FromArgb(46, color))) g.FillRectangle(brush, area.X, y1, area.Width, y2 - y1);
            using (var pen = new Pen(Color.FromArgb(150, color), 1f) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, area.X, y1, area.Right, y1);
        }

        // depth axis
        var step = AxisMath.NiceStep(maxDepth, Math.Max(3, area.Height / S(60)));
        using (var tick = new Pen(c.Muted))
        {
            for (var d = 0.0; d <= maxDepth; d += step)
            {
                var y = Y(d);
                var axisX = rtl ? area.Right : area.X;
                g.DrawLine(tick, axisX - (rtl ? -S(6) : S(6)), y, axisX, y);
                var label = new Rectangle(rtl ? area.Right + S(8) : 1, (int)y - Font.Height / 2, axisW - S(10), Font.Height);
                Chrome.DrawText(g, AxisMath.Format(d, step), Font, label, c.Muted, rtl ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight, back: c.Surface);
            }

            Chrome.DrawText(g, _depthUnit, Font, new Rectangle(1, groundY - Font.Height - S(14), axisW - S(10), Font.Height), c.Muted, ContentAlignment.MiddleRight, back: c.Surface);
        }

        var wall = Math.Max(2, S(4));
        float Half(double od) => (float)(od * pxPerUnit / 2);

        // open hole
        foreach (var hole in _model.Components.Where(x => x.Kind == WellboreComponentKind.OpenHole))
        {
            var half = Half(hole.OuterDiameter > 0 ? hole.OuterDiameter : maxOd * 0.5);
            var rect = new RectangleF(cx - half, Y(hole.TopDepth), half * 2, Y(hole.BaseDepth) - Y(hole.TopDepth));
            using (var fill = new SolidBrush(Chrome.Blend(c.Surface, Color.FromArgb(0x8B, 0x5E, 0x3C), 0.1))) g.FillRectangle(fill, rect);
            using (var pen = new Pen(Color.FromArgb(0x8B, 0x5E, 0x3C), 1.5f) { DashStyle = DashStyle.Dash })
            {
                g.DrawLine(pen, rect.X, rect.Y, rect.X, rect.Bottom);
                g.DrawLine(pen, rect.Right, rect.Y, rect.Right, rect.Bottom);
            }

            _hits.Add((hole, Rectangle.Round(rect)));
        }

        // strings, largest first so the smaller ones sit inside
        foreach (var s in strings.Where(x => x.Kind != WellboreComponentKind.OpenHole).OrderByDescending(x => x.OuterDiameter).ThenBy(x => x.TopDepth))
        {
            var half = Half(s.OuterDiameter);
            var y1 = Y(s.TopDepth);
            var y2 = Y(s.BaseDepth);
            var tubing = s.Kind == WellboreComponentKind.Tubing;
            var steel = tubing ? Chrome.Blend(c.Muted, c.Text, 0.35) : Chrome.Blend(c.Muted, c.Surface, 0.15);
            using (var inner = new SolidBrush(Chrome.Blend(c.Surface, c.Primary, tubing ? 0.07 : 0.025))) g.FillRectangle(inner, cx - half, y1, half * 2, y2 - y1);
            using (var brush = new SolidBrush(steel))
            {
                g.FillRectangle(brush, cx - half, y1, wall, y2 - y1);
                g.FillRectangle(brush, cx + half - wall, y1, wall, y2 - y1);
                if (s.Kind == WellboreComponentKind.Liner) g.FillRectangle(brush, cx - half - wall, y1, half * 2 + wall * 2, S(4));
                if (!tubing)
                {
                    g.FillPolygon(brush, new[] { new PointF(cx - half, y2), new PointF(cx - half - wall * 1.6f, y2), new PointF(cx - half, y2 - wall * 2.2f) });
                    g.FillPolygon(brush, new[] { new PointF(cx + half, y2), new PointF(cx + half + wall * 1.6f, y2), new PointF(cx + half, y2 - wall * 2.2f) });
                }
            }

            _hits.Add((s, new Rectangle((int)(cx - half - wall), (int)y1, (int)(half * 2 + wall * 2), Math.Max(2, (int)(y2 - y1)))));
        }

        float WidthAt(double depth)
        {
            var od = strings.Where(x => x.Kind != WellboreComponentKind.OpenHole && depth >= x.TopDepth && depth <= x.BaseDepth).Select(x => x.OuterDiameter).DefaultIfEmpty(0).Min();
            if (od <= 0) od = strings.Select(x => x.OuterDiameter).DefaultIfEmpty(0).Min();
            return Half(od <= 0 ? 6 : od);
        }

        // seals, plugs, perforations
        foreach (var comp in _model.Components)
        {
            var y1 = Y(Math.Min(comp.TopDepth, comp.BaseDepth));
            var y2 = Y(Math.Max(comp.TopDepth, comp.BaseDepth));
            var half = WidthAt((comp.TopDepth + comp.BaseDepth) / 2);
            switch (comp.Kind)
            {
                case WellboreComponentKind.Packer:
                {
                    var wide = half * 1.0f;
                    var rect = new RectangleF(cx - wide, y1, wide * 2, Math.Max(S(10), y2 - y1));
                    using (var brush = new SolidBrush(Chrome.Blend(c.Text, c.Surface, 0.15))) g.FillRectangle(brush, rect);
                    using (var pen = new Pen(c.Surface, 1f)) g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                    _hits.Add((comp, Rectangle.Round(rect)));
                    break;
                }

                case WellboreComponentKind.CementPlug:
                case WellboreComponentKind.BridgePlug:
                {
                    var rect = new RectangleF(cx - half, y1, half * 2, Math.Max(S(8), y2 - y1));
                    if (comp.Kind == WellboreComponentKind.CementPlug)
                    {
                        using var brush = new HatchBrush(HatchStyle.DiagonalCross, Chrome.Blend(c.Muted, c.Text, 0.3), Chrome.Blend(c.Surface, c.Muted, 0.18));
                        g.FillRectangle(brush, rect);
                    }
                    else
                    {
                        using var brush = new SolidBrush(c.Text);
                        g.FillRectangle(brush, rect);
                    }

                    using (var pen = new Pen(c.Text, 1f)) g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                    _hits.Add((comp, Rectangle.Round(rect)));
                    break;
                }

                case WellboreComponentKind.Perforations:
                {
                    var color = Color.FromArgb(0xE0, 0x6A, 0x1B);
                    using var pen = new Pen(color, 2f) { EndCap = LineCap.ArrowAnchor };
                    var spacing = S(7);
                    for (var y = y1; y <= y2 + 0.5f; y += spacing)
                    {
                        g.DrawLine(pen, cx - half, y, cx - half - S(12), y);
                        g.DrawLine(pen, cx + half, y, cx + half + S(12), y);
                    }

                    _hits.Add((comp, new Rectangle((int)(cx - half - S(14)), (int)y1 - S(2), (int)(half * 2 + S(28)), (int)(y2 - y1) + S(4))));
                    break;
                }
            }
        }

        // selection / hover outline
        foreach (var formation in tops)
        {
            var color = Color.FromArgb(formation.ColorArgb);
            var width = Chrome.MeasureText(formation.Name, Font) + S(10);
            var rect = new Rectangle(rtl ? area.Right - width - S(3) : area.X + S(3), (int)Y(formation.Depth) + 2, width, Font.Height + S(2));
            Chrome.FillRounded(g, rect, Chrome.Blend(c.Surface, color, 0.22), S(3));
            Chrome.DrawRoundedBorder(g, rect, Color.FromArgb(170, color), S(3));
            Chrome.DrawText(g, formation.Name, Font, rect, c.Text, ContentAlignment.MiddleCenter, back: Chrome.Blend(c.Surface, color, 0.22));
        }

        foreach (var (comp, bounds) in _hits)
        {
            if (!ReferenceEquals(comp, _selected) && !ReferenceEquals(comp, _hover)) continue;
            using var pen = new Pen(ReferenceEquals(comp, _selected) ? c.Primary : Chrome.Blend(c.Primary, c.Surface, 0.4), ReferenceEquals(comp, _selected) ? 2.5f : 1.5f);
            g.DrawRectangle(pen, Rectangle.Inflate(bounds, 2, 1));
        }

        // total depth
        var tdY = Y(_model.TotalDepth > 0 ? _model.TotalDepth : MaxDepth);
        using (var td = new Pen(c.Danger, 1.5f)) g.DrawLine(td, area.X, tdY, area.Right, tdY);
        Chrome.DrawText(g, "TD " + (_model.TotalDepth > 0 ? _model.TotalDepth : MaxDepth).ToString("0.#", CultureInfo.CurrentCulture) + " " + _depthUnit, BoldFont, new Rectangle(area.Right - S(110), (int)tdY + 1, S(106), BoldFont.Height), c.Danger, ContentAlignment.MiddleRight, back: c.Surface);

        DrawLabels(g, c, area, labelW, Y, cx, WidthAt, rtl);
        g.Restore(state);
        if (Focused) Chrome.DrawFocusRing(g, new Rectangle(0, 0, Width, Height), c);
    }

    private void DrawLabels(Graphics g, ControlColors c, Rectangle area, int labelW, Func<double, float> y, int cx, Func<double, float> widthAt, bool rtl)
    {
        var items = _model.Components.Where(x => x.Kind != WellboreComponentKind.OpenHole).OrderBy(x => x.Kind is WellboreComponentKind.Casing or WellboreComponentKind.Liner or WellboreComponentKind.Tubing ? x.BaseDepth : (x.TopDepth + x.BaseDepth) / 2).ToList();
        var placed = new List<float>();
        foreach (var comp in items)
        {
            var anchorDepth = comp.Kind is WellboreComponentKind.Casing or WellboreComponentKind.Liner or WellboreComponentKind.Tubing ? comp.BaseDepth : (comp.TopDepth + comp.BaseDepth) / 2;
            var ay = y(anchorDepth);
            var ly = ay;
            foreach (var p in placed) if (Math.Abs(ly - p) < Font.Height + S(3)) ly = p + Font.Height + S(3);
            placed.Add(ly);
            var half = widthAt(anchorDepth);
            var startX = rtl ? cx - half : cx + half;
            var textX = rtl ? 1 + S(4) : area.Right + S(12);
            var elbowX = rtl ? area.X - S(8) : area.Right + S(6);
            using var pen = new Pen(Chrome.Blend(c.Muted, c.Surface, 0.2), 1f);
            g.DrawLine(pen, startX, ay, elbowX, ly);
            var text = Describe(comp, _diameterUnit, _depthUnit);
            var rect = new Rectangle(textX, (int)ly - Font.Height / 2, labelW - S(14), Font.Height);
            var selected = ReferenceEquals(comp, _selected);
            Chrome.DrawText(g, text, selected ? BoldFont : Font, rect, selected ? c.Primary : c.Text, rtl ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft, back: c.Surface);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }
}

public sealed class WellTrajectoryItem
{
    public WellTrajectoryItem(string name, WellTrajectory trajectory, Color color = default)
    {
        Name = name;
        Trajectory = trajectory;
        Color = color;
    }

    public string Name { get; set; }
    public WellTrajectory Trajectory { get; }

    /// <summary>Line colour; empty picks one from the theme palette.</summary>
    public Color Color { get; set; }

    /// <summary>Position of the wellhead relative to the common origin, in the same unit as the survey depths.</summary>
    public double OffsetNorth { get; set; }

    public double OffsetEast { get; set; }
}

public enum WellTrajectoryViewMode { Plan, Section, Both }

/// <summary>Plan view (north up) and vertical section of one or more well paths from deviation surveys, optionally coloured by dogleg severity.</summary>
public class EnterpriseWellTrajectoryControl : EnterpriseControlBase
{
    private readonly ThemedToolTip _tip;
    private WellTrajectoryViewMode _mode = WellTrajectoryViewMode.Both;
    private double? _sectionAzimuth;
    private bool _colorByDogleg;
    private double _doglegLimit = 3;
    private bool _equalScale = true;
    private WellTrajectoryItem? _selected;
    private string _unit = "m";
    private (WellTrajectoryItem Item, WellTrajectoryPoint Point)? _hover;

    public EnterpriseWellTrajectoryControl()
    {
        Size = new Size(720, 420);
        AccessibleRole = AccessibleRole.Diagram;
        _tip = new ThemedToolTip(() => Colors, () => Font);
        Wells.CollectionChanged += (_, _) => Invalidate();
    }

    [Browsable(false)]
    public ObservableCollection<WellTrajectoryItem> Wells { get; } = new();

    [DefaultValue(WellTrajectoryViewMode.Both)]
    public WellTrajectoryViewMode ViewMode
    {
        get => _mode;
        set { _mode = value; Invalidate(); }
    }

    /// <summary>Direction of the vertical section in degrees; null chooses the direction of the longest reach.</summary>
    [Browsable(false)]
    public double? SectionAzimuth
    {
        get => _sectionAzimuth;
        set { _sectionAzimuth = value; Invalidate(); }
    }

    /// <summary>Colour each part of a path from green to red by its dogleg severity.</summary>
    [DefaultValue(false)]
    public bool ColorByDogleg
    {
        get => _colorByDogleg;
        set { _colorByDogleg = value; Invalidate(); }
    }

    /// <summary>Dogleg severity (degrees per 30 length units) drawn in full red.</summary>
    [DefaultValue(3.0)]
    public double DoglegLimit
    {
        get => _doglegLimit;
        set { _doglegLimit = Math.Max(0.1, value); Invalidate(); }
    }

    /// <summary>Use the same scale horizontally and vertically in the section.</summary>
    [DefaultValue(true)]
    public bool EqualScale
    {
        get => _equalScale;
        set { _equalScale = value; Invalidate(); }
    }

    [DefaultValue("m")]
    public string LengthUnit
    {
        get => _unit;
        set { _unit = value ?? "m"; Invalidate(); }
    }

    [Browsable(false)]
    public WellTrajectoryItem? SelectedWell
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value)) return;
            _selected = value;
            Invalidate();
            SelectedWellChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? SelectedWellChanged;

    public WellTrajectoryItem Add(string name, WellTrajectory trajectory, Color color = default)
    {
        var item = new WellTrajectoryItem(name, trajectory, color);
        Wells.Add(item);
        return item;
    }

    private Color ColorOf(WellTrajectoryItem item)
    {
        if (!item.Color.IsEmpty) return item.Color;
        var i = Wells.IndexOf(item);
        var c = Colors;
        return (i % 5) switch { 0 => c.Primary, 1 => c.Danger, 2 => c.Success, 3 => c.Warning, _ => Chrome.Blend(c.Text, c.Primary, 0.5) };
    }

    private double EffectiveAzimuth()
    {
        if (_sectionAzimuth.HasValue) return _sectionAzimuth.Value;
        WellTrajectoryPoint? best = null;
        foreach (var w in Wells)
        {
            foreach (var p in w.Trajectory.Points)
            {
                var north = p.North + w.OffsetNorth;
                var east = p.East + w.OffsetEast;
                if (best == null || Math.Sqrt(north * north + east * east) > best.Displacement) best = p with { North = north, East = east };
            }
        }

        return best == null || best.Displacement < 1e-6 ? 0 : (Math.Atan2(best.East, best.North) * 180 / Math.PI + 360) % 360;
    }

    private (double X, double Y) Plan(WellTrajectoryItem w, WellTrajectoryPoint p) => (p.East + w.OffsetEast, p.North + w.OffsetNorth);

    private (double X, double Y) Section(WellTrajectoryItem w, WellTrajectoryPoint p, double azimuth)
    {
        var a = azimuth * Math.PI / 180;
        var north = p.North + w.OffsetNorth;
        var east = p.East + w.OffsetEast;
        return (north * Math.Cos(a) + east * Math.Sin(a), p.TrueVerticalDepth);
    }

    private sealed class Panel
    {
        public Rectangle Bounds;
        public Rectangle Plot;
        public bool IsPlan;
        public double MinX, MaxX, MinY, MaxY;
        public float Scale, ScaleY;
        public PointF To(double x, double y) => IsPlan
            ? new PointF(Plot.X + (float)((x - MinX) * Scale), Plot.Bottom - (float)((y - MinY) * ScaleY))
            : new PointF(Plot.X + (float)((x - MinX) * Scale), Plot.Y + (float)((y - MinY) * ScaleY));
    }

    private List<Panel> BuildPanels()
    {
        var panels = new List<Panel>();
        var inner = new Rectangle(1, 1, Width - 2, Height - 2);
        var legendH = Wells.Count > 0 ? Font.Height + S(12) : 0;
        inner = new Rectangle(inner.X, inner.Y + legendH, inner.Width, Math.Max(1, inner.Height - legendH));
        var two = _mode == WellTrajectoryViewMode.Both;
        var horizontal = inner.Width >= inner.Height * 1.1;
        var half1 = two ? (horizontal ? new Rectangle(inner.X, inner.Y, inner.Width / 2, inner.Height) : new Rectangle(inner.X, inner.Y, inner.Width, inner.Height / 2)) : inner;
        var half2 = two ? (horizontal ? new Rectangle(inner.X + inner.Width / 2, inner.Y, inner.Width - inner.Width / 2, inner.Height) : new Rectangle(inner.X, inner.Y + inner.Height / 2, inner.Width, inner.Height - inner.Height / 2)) : inner;
        var azimuth = EffectiveAzimuth();
        if (_mode is WellTrajectoryViewMode.Plan or WellTrajectoryViewMode.Both) panels.Add(MakePanel(half1, true, azimuth));
        if (_mode is WellTrajectoryViewMode.Section or WellTrajectoryViewMode.Both) panels.Add(MakePanel(half2, false, azimuth));
        return panels;
    }

    private Panel MakePanel(Rectangle bounds, bool plan, double azimuth)
    {
        var panel = new Panel { Bounds = bounds, IsPlan = plan };
        var left = S(56);
        var top = BoldFont.Height + S(12);
        panel.Plot = new Rectangle(bounds.X + left, bounds.Y + top, Math.Max(S(30), bounds.Width - left - S(18)), Math.Max(S(30), bounds.Height - top - Font.Height * 2 - S(12)));
        double minX = 0, maxX = 0, minY = 0, maxY = 0;
        var any = false;
        foreach (var w in Wells)
        {
            foreach (var p in w.Trajectory.Points)
            {
                var (x, y) = plan ? Plan(w, p) : Section(w, p, azimuth);
                if (!any) { minX = maxX = x; minY = maxY = y; any = true; }
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
            }
        }

        if (!any) { maxX = maxY = 100; }
        if (plan || !plan)
        {
            if (plan) { minX = Math.Min(minX, 0); maxX = Math.Max(maxX, 0); minY = Math.Min(minY, 0); maxY = Math.Max(maxY, 0); }
            else { minX = Math.Min(minX, 0); maxX = Math.Max(maxX, 0); minY = 0; }
        }

        var spanX = Math.Max(1, maxX - minX);
        var spanY = Math.Max(1, maxY - minY);
        var padX = spanX * 0.08;
        var padY = spanY * 0.08;
        minX -= padX; maxX += padX; maxY += padY; if (plan) minY -= padY;
        spanX = maxX - minX;
        spanY = maxY - minY;
        var scaleX = panel.Plot.Width / spanX;
        var scaleY = panel.Plot.Height / spanY;
        if (plan || _equalScale)
        {
            var s = Math.Min(scaleX, scaleY);
            var usedW = s * spanX;
            var usedH = s * spanY;
            panel.Plot = new Rectangle(panel.Plot.X + (int)((panel.Plot.Width - usedW) / 2), plan ? panel.Plot.Y + (int)((panel.Plot.Height - usedH) / 2) : panel.Plot.Y, (int)usedW, (int)usedH);
            scaleX = scaleY = s;
        }

        panel.MinX = minX; panel.MaxX = maxX; panel.MinY = minY; panel.MaxY = maxY;
        panel.Scale = (float)scaleX;
        panel.ScaleY = (float)scaleY;
        return panel;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var panels = BuildPanels();
        var azimuth = EffectiveAzimuth();
        (WellTrajectoryItem, WellTrajectoryPoint)? best = null;
        var bestDist = S(14) * S(14);
        foreach (var panel in panels)
        {
            if (!panel.Bounds.Contains(e.Location)) continue;
            foreach (var w in Wells)
            {
                foreach (var p in w.Trajectory.Points)
                {
                    var (x, y) = panel.IsPlan ? Plan(w, p) : Section(w, p, azimuth);
                    var pt = panel.To(x, y);
                    var d = (pt.X - e.X) * (pt.X - e.X) + (pt.Y - e.Y) * (pt.Y - e.Y);
                    if (d < bestDist) { bestDist = (int)d; best = (w, p); }
                }
            }
        }

        if (Equals(best, _hover)) return;
        _hover = best;
        Cursor = best != null ? Cursors.Hand : Cursors.Default;
        if (best is { } hit)
        {
            var p = hit.Item2;
            _tip.Show(this, $"{hit.Item1.Name}  MD {p.MeasuredDepth:0.#}  TVD {p.TrueVerticalDepth:0.#}  Inc {p.InclinationDegrees:0.#}°  Az {p.AzimuthDegrees:0.#}°  DLS {p.DoglegSeverity:0.##}", new Point(e.X + S(14), e.Y + S(12)));
        }
        else _tip.Hide();

        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = null;
        _tip.Hide();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Focused) Focus();
        if (e.Button == MouseButtons.Left && _hover is { } hit) SelectedWell = hit.Item;
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Wells.Count == 0) return;
        var index = _selected == null ? -1 : Wells.IndexOf(_selected);
        if (e.KeyCode is Keys.Right or Keys.Down) SelectedWell = Wells[Math.Min(Wells.Count - 1, index + 1)];
        else if (e.KeyCode is Keys.Left or Keys.Up) SelectedWell = Wells[Math.Max(0, index <= 0 ? 0 : index - 1)];
        else return;
        e.Handled = true;
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ValueAccessibleObject(this,
        () => Wells.Count == 0 ? "No wells" : string.Join("; ", Wells.Select(w => $"{w.Name}: TD {w.Trajectory.TotalMeasuredDepth:0.#}, reach {w.Trajectory.MaxDisplacement:0.#}")), name: () => "Well trajectory");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g);
        var c = Colors;
        var state = g.Save();
        using (var clip = Chrome.RoundedRect(new Rectangle(1, 1, Width - 2, Height - 2), Math.Max(0, Chrome.Radius - 1))) g.SetClip(clip);
        DrawLegend(g, c);
        var azimuth = EffectiveAzimuth();
        foreach (var panel in BuildPanels()) DrawPanel(g, c, panel, azimuth);
        g.Restore(state);
        if (Focused) Chrome.DrawFocusRing(g, new Rectangle(0, 0, Width, Height), c);
    }

    private void DrawLegend(Graphics g, ControlColors c)
    {
        var x = S(12);
        foreach (var w in Wells)
        {
            var color = ColorOf(w);
            using (var pen = new Pen(color, ReferenceEquals(w, _selected) ? 4f : 2.5f)) g.DrawLine(pen, x, S(14), x + S(18), S(14));
            var selected = ReferenceEquals(w, _selected);
            var width = Chrome.MeasureText(w.Name, selected ? BoldFont : Font) + S(6);
            Chrome.DrawText(g, w.Name, selected ? BoldFont : Font, new Rectangle(x + S(22), S(6), width, Font.Height + S(4)), c.Text, ContentAlignment.MiddleLeft, back: c.Surface);
            x += S(22) + width + S(14);
        }

        if (_colorByDogleg)
        {
            var barW = S(90);
            var bar = new Rectangle(Width - barW - S(70), S(9), barW, S(8));
            using (var brush = new LinearGradientBrush(bar, Color.FromArgb(0x2E, 0xA0, 0x4F), Color.FromArgb(0xD4, 0x2B, 0x1E), LinearGradientMode.Horizontal)) g.FillRectangle(brush, bar);
            Chrome.DrawText(g, $"DLS 0–{_doglegLimit:0.#}°", Font, new Rectangle(bar.Right + S(4), S(4), S(66), Font.Height + S(2)), c.Muted, ContentAlignment.MiddleLeft, back: c.Surface);
        }
    }

    private Color DoglegColor(double dls)
    {
        var t = Math.Clamp(dls / _doglegLimit, 0, 1);
        return Chrome.Blend(Color.FromArgb(0x2E, 0xA0, 0x4F), Color.FromArgb(0xD4, 0x2B, 0x1E), t);
    }

    private void DrawPanel(Graphics g, ControlColors c, Panel panel, double azimuth)
    {
        var title = panel.IsPlan ? "Plan view (N up)" : $"Vertical section {azimuth:0}°";
        Chrome.DrawText(g, title, BoldFont, new Rectangle(panel.Bounds.X + S(10), panel.Bounds.Y + S(2) + (Wells.Count > 0 ? 0 : 0), panel.Bounds.Width - S(20), BoldFont.Height + S(4)), c.Text, ContentAlignment.MiddleLeft, back: c.Surface);
        var plot = panel.Plot;
        using (var back = new SolidBrush(Chrome.Blend(c.Surface, c.Alt, 0.4))) g.FillRectangle(back, plot);
        var stepX = AxisMath.NiceStep(panel.MaxX - panel.MinX, Math.Max(2, plot.Width / S(80)));
        var stepY = AxisMath.NiceStep(panel.MaxY - panel.MinY, Math.Max(2, plot.Height / S(60)));
        using var grid = new Pen(Chrome.Blend(c.Border, c.Surface, 0.55), 1f);
        for (var x = Math.Ceiling(panel.MinX / stepX) * stepX; x <= panel.MaxX; x += stepX)
        {
            var px = panel.To(x, panel.MinY).X;
            g.DrawLine(grid, px, plot.Y, px, plot.Bottom);
            Chrome.DrawText(g, AxisMath.Format(x, stepX), Font, new Rectangle((int)px - S(30), plot.Bottom + S(2), S(60), Font.Height), c.Muted, ContentAlignment.MiddleCenter, back: c.Surface);
        }

        for (var y = Math.Ceiling(panel.MinY / stepY) * stepY; y <= panel.MaxY; y += stepY)
        {
            var py = panel.To(panel.MinX, y).Y;
            g.DrawLine(grid, plot.X, py, plot.Right, py);
            Chrome.DrawText(g, AxisMath.Format(y, stepY), Font, new Rectangle(plot.X - S(52), (int)py - Font.Height / 2, S(48), Font.Height), c.Muted, ContentAlignment.MiddleRight, back: c.Surface);
        }

        using (var border = new Pen(c.Border)) g.DrawRectangle(border, plot);
        Chrome.DrawText(g, panel.IsPlan ? "East (" + _unit + ")" : "Section distance (" + _unit + ")", Font, new Rectangle(plot.X, plot.Bottom + Font.Height + S(2), plot.Width, Font.Height), c.Muted, ContentAlignment.MiddleCenter, back: c.Surface);
        Chrome.DrawText(g, panel.IsPlan ? "North" : "TVD", Font, new Rectangle(plot.X + S(4), plot.Y + S(3), S(60), Font.Height), c.Muted, ContentAlignment.MiddleLeft, back: Chrome.Blend(c.Surface, c.Alt, 0.4));

        var state = g.Save();
        g.SetClip(plot, CombineMode.Intersect);
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var w in Wells)
        {
            var color = ColorOf(w);
            var width = ReferenceEquals(w, _selected) ? 3.5f : 2.2f;
            var pts = w.Trajectory.Points;
            if (pts.Count == 0) continue;
            var pixels = pts.Select(p => { var (x, y) = panel.IsPlan ? Plan(w, p) : Section(w, p, azimuth); return panel.To(x, y); }).ToArray();
            if (_colorByDogleg)
            {
                for (var i = 1; i < pixels.Length; i++)
                {
                    using var pen = new Pen(DoglegColor(pts[i].DoglegSeverity), width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    g.DrawLine(pen, pixels[i - 1], pixels[i]);
                }
            }
            else if (pixels.Length > 1)
            {
                using var pen = new Pen(color, width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLines(pen, pixels);
            }

            using (var head = new SolidBrush(c.Surface)) using (var ring = new Pen(color, 2f))
            {
                g.FillEllipse(head, pixels[0].X - S(5), pixels[0].Y - S(5), S(10), S(10));
                g.DrawEllipse(ring, pixels[0].X - S(5), pixels[0].Y - S(5), S(10), S(10));
            }

            var td = pixels[pixels.Length - 1];
            using (var brush = new SolidBrush(color)) g.FillRectangle(brush, td.X - S(4), td.Y - S(4), S(8), S(8));
            if (pixels.Length > 1)
            {
                var rect = new Rectangle((int)td.X + S(8), (int)td.Y - Font.Height / 2, Chrome.MeasureText(w.Name, Font) + S(4), Font.Height);
                if (rect.Right <= plot.Right) Chrome.DrawText(g, w.Name, Font, rect, c.Text, ContentAlignment.MiddleLeft, back: Chrome.Blend(c.Surface, c.Alt, 0.4));
            }
        }

        if (_hover is { } hit)
        {
            var (x, y) = panel.IsPlan ? Plan(hit.Item, hit.Point) : Section(hit.Item, hit.Point, azimuth);
            var p = panel.To(x, y);
            using var pen = new Pen(c.Text, 2f);
            g.DrawEllipse(pen, p.X - S(6), p.Y - S(6), S(12), S(12));
        }

        g.SmoothingMode = old;
        g.Restore(state);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }
}
