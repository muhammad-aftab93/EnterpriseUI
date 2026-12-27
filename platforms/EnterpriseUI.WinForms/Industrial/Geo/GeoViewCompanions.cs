using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

/// <summary>Base of the map companions (scale bar, compass, overview, coordinate bar, toolbar) that follow an <see cref="EnterpriseGeoViewControl"/>.</summary>
public abstract class EnterpriseGeoViewBoundControl : EnterpriseControlBase
{
    private EnterpriseGeoViewControl? _view;

    /// <summary>The map this control follows.</summary>
    [DefaultValue(null)]
    public EnterpriseGeoViewControl? View
    {
        get => _view;
        set
        {
            if (ReferenceEquals(_view, value)) return;
            if (_view != null)
            {
                _view.ViewChanged -= OnViewEvent;
                _view.PointerMoved -= OnViewEvent;
                _view.SelectedFeatureChanged -= OnViewEvent;
                _view.MeasurementChanged -= OnViewEvent;
                _view.ToolChanged -= OnViewEvent;
                _view.LayersChanged -= OnViewEvent;
            }

            _view = value;
            if (_view != null)
            {
                _view.ViewChanged += OnViewEvent;
                _view.PointerMoved += OnViewEvent;
                _view.SelectedFeatureChanged += OnViewEvent;
                _view.MeasurementChanged += OnViewEvent;
                _view.ToolChanged += OnViewEvent;
                _view.LayersChanged += OnViewEvent;
            }

            OnViewAttached();
            Invalidate();
        }
    }

    private void OnViewEvent(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        if (IsHandleCreated && InvokeRequired)
        {
            try { BeginInvoke(new Action(OnViewActivity)); } catch (InvalidOperationException) { }
            return;
        }

        OnViewActivity();
    }

    private void OnViewActivity()
    {
        if (IsDisposed) return;
        OnViewChangedCore();
        Invalidate();
    }

    /// <summary>The view was replaced.</summary>
    protected virtual void OnViewAttached() { }

    /// <summary>The view moved, was clicked on or changed its layers.</summary>
    protected virtual void OnViewChangedCore() { }

    protected override void Dispose(bool disposing)
    {
        if (disposing) View = null;
        base.Dispose(disposing);
    }
}

/// <summary>Map scale as a distance bar and a ratio such as 1:25,000; follows the zoom of a map view.</summary>
public class EnterpriseGeoScaleBarControl : EnterpriseGeoViewBoundControl
{
    private GeoUnitSystem _units = GeoUnitSystem.Metric;
    private bool _followViewUnits = true;
    private bool _showRatio = true;
    private bool _plate;

    public EnterpriseGeoScaleBarControl()
    {
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Size = new Size(220, 46);
        AccessibleRole = AccessibleRole.StaticText;
    }

    [DefaultValue(GeoUnitSystem.Metric)]
    public GeoUnitSystem Units
    {
        get => _units;
        set { _units = value; Invalidate(); }
    }

    /// <summary>Use the unit system of the map view instead of <see cref="Units"/>.</summary>
    [DefaultValue(true)]
    public bool FollowViewUnits
    {
        get => _followViewUnits;
        set { _followViewUnits = value; Invalidate(); }
    }

    [DefaultValue(true)]
    public bool ShowRatio
    {
        get => _showRatio;
        set { _showRatio = value; Invalidate(); }
    }

    /// <summary>Paint a framed plate behind the bar so it reads on top of a map.</summary>
    [DefaultValue(false)]
    public bool ShowPlate
    {
        get => _plate;
        set { _plate = value; Invalidate(); }
    }

    private GeoUnitSystem EffectiveUnits => _followViewUnits && View != null ? View.Units : _units;

    protected override AccessibleObject CreateAccessibilityInstance() => new ValueAccessibleObject(this, () => Describe(), name: () => "Map scale");

    private string Describe()
    {
        if (View == null) return "No map";
        var (length, _) = BarLength(Math.Max(S(40), Width - S(20)));
        return $"{GeoUnits.FormatLength(length, EffectiveUnits)}, 1:{View.Viewport.ScaleDenominator():N0}";
    }

    private (double Meters, double Pixels) BarLength(int maxPixels)
    {
        if (View == null) return (0, 0);
        var mpp = View.Viewport.MetersPerPixel;
        if (mpp <= 0 || double.IsNaN(mpp)) return (0, 0);
        var meters = GeoUnits.NiceLength(maxPixels * mpp, EffectiveUnits);
        return (meters, meters / mpp);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var c = Colors;
        Chrome.Prepare(g);
        var back = _plate ? c.Surface : Parent?.BackColor ?? c.Surface;
        g.Clear(back);
        if (_plate) Chrome.DrawRoundedBorder(g, new Rectangle(0, 0, Width - 1, Height - 1), c.Border, Math.Max(2, Chrome.Radius));
        if (View == null) return;
        var pad = S(10);
        var rtl = RightToLeft == RightToLeft.Yes;
        var ratio = _showRatio ? "1:" + View.Viewport.ScaleDenominator().ToString("N0", CultureInfo.CurrentCulture) : string.Empty;
        var ratioWidth = ratio.Length == 0 ? 0 : Chrome.MeasureText(ratio, Font) + S(8);
        var topRow = ratio.Length > 0 ? Font.Height + S(2) : 0;
        var labelRow = Font.Height;
        var barHeight = S(6);
        var maxBar = Math.Max(S(30), Width - pad * 2 - S(40));
        var (meters, pixels) = BarLength(maxBar);
        if (meters <= 0) return;
        var barWidth = (int)Math.Max(S(8), Math.Min(maxBar, pixels));
        var x0 = rtl ? Width - pad - barWidth : pad;
        var y0 = pad / 2 + topRow + labelRow + S(2);
        if (ratio.Length > 0)
        {
            Chrome.DrawText(g, ratio, Font, new Rectangle(pad, pad / 2, Width - pad * 2, Font.Height), c.Muted, rtl ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft, back: back);
        }

        var half = barWidth / 2;
        var segments = new[] { new Rectangle(x0, y0, half, barHeight), new Rectangle(x0 + half, y0, barWidth - half, barHeight) };
        using (var dark = new SolidBrush(c.Text)) g.FillRectangle(dark, segments[rtl ? 1 : 0]);
        using (var light = new SolidBrush(c.Surface)) g.FillRectangle(light, segments[rtl ? 0 : 1]);
        using (var pen = new Pen(c.Text, 1f)) g.DrawRectangle(pen, x0, y0, barWidth - 1, barHeight - 1);
        var labels = new[] { (x0, "0"), (x0 + half, GeoUnits.FormatLength(meters / 2, EffectiveUnits)), (x0 + barWidth, GeoUnits.FormatLength(meters, EffectiveUnits)) };
        foreach (var (x, text) in labels)
        {
            var w = Chrome.MeasureText(text, Font) + S(4);
            var rect = new Rectangle(x - w / 2, pad / 2 + topRow, w, labelRow);
            rect.X = Math.Clamp(rect.X, 0, Math.Max(0, Width - rect.Width));
            Chrome.DrawText(g, text, Font, rect, c.Text, ContentAlignment.MiddleCenter, back: back);
        }

        _ = ratioWidth;
    }
}

/// <summary>North arrow. Follows the rotation of a map view and resets north when clicked; without a view it shows <see cref="Heading"/>.</summary>
public class EnterpriseGeoCompassControl : EnterpriseGeoViewBoundControl
{
    private double _heading;

    public EnterpriseGeoCompassControl()
    {
        Size = new Size(72, 72);
        AccessibleRole = AccessibleRole.Graphic;
        Cursor = Cursors.Hand;
    }

    /// <summary>Bearing in degrees that points up on screen; used when no view is attached.</summary>
    [DefaultValue(0.0)]
    public double Heading
    {
        get => _heading;
        set { _heading = ((value % 360) + 360) % 360; Invalidate(); }
    }

    private double Angle => View?.Rotation ?? _heading;

    /// <summary>The compass was activated; by default north is restored on the attached view.</summary>
    public event EventHandler? Activated;

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        Activate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space) { Activate(); e.Handled = true; }
    }

    private void Activate()
    {
        View?.ResetNorth();
        Activated?.Invoke(this, EventArgs.Empty);
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ActionAccessibleObject(this, Activate, () => "Reset north", () => $"North is {((360 - Angle) % 360):0}° from the top");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var c = Colors;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? c.Surface);
        var size = Math.Min(Width, Height) - S(6);
        if (size < S(20)) return;
        var center = new PointF(Width / 2f, Height / 2f);
        var r = size / 2f;
        var rect = new RectangleF(center.X - r, center.Y - r, size, size);
        using (var plate = new SolidBrush(c.Surface)) g.FillEllipse(plate, rect);
        using (var border = new Pen(Focused ? c.FocusRing : IsHovered ? c.Primary : c.Border, Focused ? 2f : 1f)) g.DrawEllipse(border, rect);
        var angle = -Angle * Math.PI / 180;
        using (var tick = new Pen(c.Muted, 1f))
        {
            for (var i = 0; i < 16; i++)
            {
                var a = angle + i * Math.PI / 8;
                var inner = r * (i % 4 == 0 ? 0.72 : 0.86);
                g.DrawLine(tick, center.X + (float)(Math.Sin(a) * inner), center.Y - (float)(Math.Cos(a) * inner), center.X + (float)(Math.Sin(a) * r * 0.95), center.Y - (float)(Math.Cos(a) * r * 0.95));
            }
        }

        PointF At(double a, double radius) => new(center.X + (float)(Math.Sin(a) * radius), center.Y - (float)(Math.Cos(a) * radius));
        var north = new[] { At(angle, r * 0.62), At(angle + Math.PI / 2, r * 0.16), At(angle - Math.PI / 2, r * 0.16) };
        var south = new[] { At(angle + Math.PI, r * 0.62), At(angle + Math.PI / 2, r * 0.16), At(angle - Math.PI / 2, r * 0.16) };
        using (var red = new SolidBrush(c.Danger)) g.FillPolygon(red, north);
        using (var gray = new SolidBrush(Chrome.Blend(c.Muted, c.Surface, 0.35))) g.FillPolygon(gray, south);
        using (var hub = new SolidBrush(c.Surface)) g.FillEllipse(hub, center.X - S(2), center.Y - S(2), S(4), S(4));
        var n = At(angle, r * 0.84);
        var label = new Rectangle((int)n.X - S(7), (int)n.Y - S(7), S(14), S(14));
        Chrome.DrawText(g, "N", BoldFont, label, c.Text, ContentAlignment.MiddleCenter, back: c.Surface);
    }
}

/// <summary>Small inset that shows the whole map and the part currently visible in a map view; click or drag it to move the view.</summary>
public class EnterpriseGeoOverviewControl : EnterpriseGeoViewBoundControl
{
    private readonly GeoViewport _vp = new();
    private bool _dragging;

    public EnterpriseGeoOverviewControl()
    {
        Size = new Size(220, 150);
        AccessibleRole = AccessibleRole.Graphic;
        Cursor = Cursors.Hand;
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ValueAccessibleObject(this, () => View == null ? "No map" : "Overview, centre " + GeoCoordinates.Format(View.Center, GeoCoordinateFormat.DecimalDegrees, 3), name: () => "Overview map");

    private void Navigate(Point p)
    {
        if (View == null || !_vp.FromScreen(p.X, p.Y).IsValid) return;
        View.Center = _vp.FromScreen(p.X, p.Y);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Focused) Focus();
        if (e.Button != MouseButtons.Left) return;
        _dragging = true;
        Capture = true;
        Navigate(e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) Navigate(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
        Capture = false;
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (View == null) return;
        var step = S(e.Shift ? 120 : 40);
        double dx = 0, dy = 0;
        switch (e.KeyCode)
        {
            case Keys.Left: dx = -step; break;
            case Keys.Right: dx = step; break;
            case Keys.Up: dy = -step; break;
            case Keys.Down: dy = step; break;
            default: return;
        }

        var (cx, cy) = _vp.ToScreen(View.Center);
        View.Center = _vp.FromScreen(cx + dx, cy + dy);
        e.Handled = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g);
        var c = Colors;
        var inner = new Rectangle(1, 1, Math.Max(1, Width - 2), Math.Max(1, Height - 2));
        var state = g.Save();
        using (var clip = Chrome.RoundedRect(inner, Math.Max(0, Chrome.Radius - 1))) g.SetClip(clip);
        using (var back = new SolidBrush(Chrome.Blend(c.Surface, c.Alt, 0.55))) g.FillRectangle(back, inner);
        if (View != null)
        {
            _vp.Width = Width;
            _vp.Height = Height;
            var content = View.Map.Extent;
            var visible = View.Viewport.VisibleBounds;
            var all = content.IsEmpty ? new GeoBounds(-60, -170, 75, 170) : content.Union(visible);
            _vp.Rotation = 0;
            _vp.Fit(all.Expand(0.25), S(8));
            DrawContent(g, c);
            DrawVisibleArea(g, c);
        }

        g.Restore(state);
        if (Focused) Chrome.DrawFocusRing(g, new Rectangle(0, 0, Width, Height), c);
    }

    private PointF Px(GeoPoint p)
    {
        var (x, y) = _vp.ToScreen(p);
        return GeoDraw.Clamp(new PointF((float)x, (float)y));
    }

    private void DrawContent(Graphics g, ControlColors c)
    {
        foreach (var layer in View!.Map.Layers)
        {
            if (!layer.IsVisible) continue;
            switch (layer)
            {
                case GeoSurfaceLayer surface:
                {
                    var b = surface.Extent;
                    var a = Px(new GeoPoint(b.MaxLatitude, b.MinLongitude));
                    var d = Px(new GeoPoint(b.MinLatitude, b.MaxLongitude));
                    using var brush = new SolidBrush(Color.FromArgb(90, Color.FromArgb(surface.Ramp.ColorAt((surface.Ramp.Minimum + surface.Ramp.Maximum) / 2))));
                    g.FillRectangle(brush, a.X, a.Y, d.X - a.X, d.Y - a.Y);
                    break;
                }

                case GeoHeatLayer heat:
                    using (var brush = new SolidBrush(Color.FromArgb(120, c.Danger)))
                    {
                        foreach (var (location, _) in heat.Points.Take(2000))
                        {
                            var p = Px(location);
                            g.FillEllipse(brush, p.X - 2, p.Y - 2, 4, 4);
                        }
                    }

                    break;
                case GeoVectorLayer vector:
                    foreach (var feature in vector.Features.Take(3000))
                    {
                        var symbol = vector.Renderer.GetSymbol(feature);
                        var color = Color.FromArgb(symbol.FillArgb != 0 ? symbol.FillArgb : symbol.StrokeArgb);
                        var geo = feature.Geometry;
                        foreach (var poly in geo.Polygons)
                        {
                            using var path = new GraphicsPath(FillMode.Alternate);
                            foreach (var ring in poly) if (ring.Count > 2) path.AddPolygon(ring.Select(Px).ToArray());
                            using var brush = new SolidBrush(Color.FromArgb(80, color));
                            using var pen = new Pen(Color.FromArgb(180, color), 1f);
                            g.FillPath(brush, path);
                            g.DrawPath(pen, path);
                        }

                        foreach (var line in geo.Lines)
                        {
                            if (line.Count < 2) continue;
                            using var pen = new Pen(Color.FromArgb(200, color), 1.2f);
                            g.DrawLines(pen, line.Select(Px).ToArray());
                        }

                        foreach (var p in geo.Points)
                        {
                            var px = Px(p);
                            using var brush = new SolidBrush(Color.FromArgb(220, color));
                            g.FillEllipse(brush, px.X - 2.5f, px.Y - 2.5f, 5, 5);
                        }
                    }

                    break;
            }
        }
    }

    private void DrawVisibleArea(Graphics g, ControlColors c)
    {
        var vp = View!.Viewport;
        var corners = new[] { vp.FromScreen(0, 0), vp.FromScreen(vp.Width, 0), vp.FromScreen(vp.Width, vp.Height), vp.FromScreen(0, vp.Height) };
        var pts = corners.Select(Px).ToArray();
        using var fill = new SolidBrush(Color.FromArgb(45, c.Primary));
        using var pen = new Pen(c.Primary, 2f) { LineJoin = LineJoin.Round };
        g.FillPolygon(fill, pts);
        g.DrawPolygon(pen, pts);
    }
}

/// <summary>Readout of the pointer position in a chosen notation, with scale and zoom, measurement summary and a box to jump to typed coordinates (click the readout or press F2).</summary>
public class EnterpriseGeoCoordinateBarControl : EnterpriseGeoViewBoundControl
{
    private readonly TextBox _editor = new() { BorderStyle = BorderStyle.None, Visible = false };
    private bool _error;
    private Rectangle _formatButton;
    private Rectangle _readout;
    private bool _hotFormat;
    private GeoCoordinateFormat _format = GeoCoordinateFormat.DecimalDegrees;

    public EnterpriseGeoCoordinateBarControl()
    {
        Size = new Size(640, 32);
        AccessibleRole = AccessibleRole.StaticText;
        _editor.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { Commit(); e.Handled = e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Escape) { CloseEditor(); e.Handled = e.SuppressKeyPress = true; }
        };
        _editor.LostFocus += (_, _) => CloseEditor();
        _editor.TextChanged += (_, _) => { if (_error) { _error = false; Invalidate(); } };
        Controls.Add(_editor);
    }

    [DefaultValue(GeoCoordinateFormat.DecimalDegrees)]
    public GeoCoordinateFormat Format
    {
        get => _format;
        set
        {
            _format = value;
            if (View != null) View.CoordinateFormat = value;
            Invalidate();
        }
    }

    protected override void OnViewAttached()
    {
        if (View != null) View.CoordinateFormat = _format;
    }

    /// <summary>Show the position of the map centre while the pointer is outside the view.</summary>
    [DefaultValue(true)]
    public bool ShowCenterWhenIdle { get; set; } = true;

    public event EventHandler<GeoPointEventArgs>? GoToRequested;

    protected override void OnThemeApplied()
    {
        _editor.BackColor = Chrome.FieldBack(Colors);
        _editor.ForeColor = Colors.Text;
    }

    private static readonly string[] FormatNames = { "DD", "DDM", "DMS", "UTM", "Mercator" };
    private static readonly string[] FormatTitles = { "Decimal degrees", "Degrees, decimal minutes", "Degrees, minutes, seconds", "UTM grid", "Web mercator (metres)" };

    private string ReadoutText()
    {
        if (View == null) return "No map attached";
        var point = View.PointerLocation ?? (ShowCenterWhenIdle ? View.Center : (GeoPoint?)null);
        return point == null ? "—" : GeoCoordinates.Format(point.Value, _format, _format == GeoCoordinateFormat.DegreesMinutesSeconds ? 5 : 5);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ValueAccessibleObject(this, ReadoutText, name: () => "Coordinates");

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.F2 or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.F2 or Keys.Enter) { OpenEditor(); e.Handled = true; }
        else if (e.KeyCode == Keys.F4 || (e.Alt && e.KeyCode == Keys.Down)) { ShowFormatMenu(); e.Handled = true; }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (_formatButton.Contains(e.Location)) ShowFormatMenu();
        else if (_readout.Contains(e.Location)) OpenEditor();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hot = _formatButton.Contains(e.Location);
        if (hot != _hotFormat) { _hotFormat = hot; Invalidate(); }
        Cursor = hot || _readout.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
    }

    private void ShowFormatMenu()
    {
        var menu = new ContextMenuStrip { Font = Font };
        for (var i = 0; i < FormatTitles.Length; i++)
        {
            var format = (GeoCoordinateFormat)i;
            var item = new ToolStripMenuItem(FormatTitles[i]) { Checked = format == _format };
            item.Click += (_, _) => Format = format;
            menu.Items.Add(item);
        }

        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(this, new Point(_formatButton.Left, _formatButton.Bottom));
    }

    private void OpenEditor()
    {
        if (View == null || _readout.Width < S(40)) return;
        _editor.Font = Font;
        _editor.BackColor = Chrome.FieldBack(Colors);
        _editor.ForeColor = Colors.Text;
        _editor.Bounds = new Rectangle(_readout.X + S(8), _readout.Y + (_readout.Height - _editor.PreferredHeight) / 2, Math.Max(S(40), _readout.Width - S(16)), _editor.PreferredHeight);
        _editor.Text = GeoCoordinates.Format(View.PointerLocation ?? View.Center, GeoCoordinateFormat.DecimalDegrees, 6);
        _editor.Visible = true;
        _editor.Focus();
        _editor.SelectAll();
        Invalidate();
    }

    private void CloseEditor()
    {
        if (!_editor.Visible) return;
        _editor.Visible = false;
        Invalidate();
    }

    private void Commit()
    {
        if (GeoCoordinates.TryParse(_editor.Text, out var point))
        {
            _error = false;
            CloseEditor();
            GoToRequested?.Invoke(this, new GeoPointEventArgs(point));
            View?.GoTo(point, Math.Max(View.Zoom, 12));
            Focus();
        }
        else
        {
            _error = true;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g);
        var c = Colors;
        var pad = S(6);
        var rtl = RightToLeft == RightToLeft.Yes;
        var h = Height - 2;
        var buttonWidth = Chrome.MeasureText(FormatNames[(int)_format], BoldFont) + S(30);
        _formatButton = new Rectangle(rtl ? Width - 1 - pad - buttonWidth : 1 + pad, 1 + S(3), buttonWidth, h - S(6));
        Chrome.FillRounded(g, _formatButton, _hotFormat ? Chrome.Blend(c.Surface, c.Primary, 0.2) : Chrome.Blend(c.Surface, c.Alt, 0.8), Math.Max(2, Chrome.Radius));
        Chrome.DrawRoundedBorder(g, _formatButton, _hotFormat ? c.Primary : c.Border, Math.Max(2, Chrome.Radius));
        var textRect = new Rectangle(_formatButton.X + S(8), _formatButton.Y, _formatButton.Width - S(26), _formatButton.Height);
        Chrome.DrawText(g, FormatNames[(int)_format], BoldFont, textRect, c.Text, ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: _hotFormat ? Chrome.Blend(c.Surface, c.Primary, 0.2) : Chrome.Blend(c.Surface, c.Alt, 0.8));
        Chrome.DrawChevron(g, new Rectangle(_formatButton.Right - S(18), _formatButton.Y + _formatButton.Height / 2 - S(3), S(10), S(6)), ChevronDirection.Down, c.Muted);

        var right = View == null ? string.Empty : $"1:{View.Viewport.ScaleDenominator():N0}   z {View.Zoom:0.0}" + (Math.Abs(View.Rotation) > 0.05 ? $"   {View.Rotation:0}°" : string.Empty);
        var rightWidth = right.Length == 0 ? 0 : Chrome.MeasureText(right, Font) + pad * 2;
        var measure = View != null && View.Measurement.Points.Count > 0 && View.Tool != GeoTool.Navigate ? View.Measurement.Summary : string.Empty;
        var measureWidth = measure.Length == 0 ? 0 : Math.Min((Width - buttonWidth - rightWidth) / 2, Chrome.MeasureText(measure, Font) + pad * 2);
        var readoutX = rtl ? 1 + pad + rightWidth + measureWidth : _formatButton.Right + pad;
        var readoutWidth = Math.Max(S(40), Width - 1 - pad - buttonWidth - pad - rightWidth - measureWidth - pad);
        _readout = new Rectangle(readoutX, 1, readoutWidth, h);
        if (_editor.Visible)
        {
            Chrome.DrawInputSurface(g, new Rectangle(_readout.X, _readout.Y + S(3), _readout.Width, _readout.Height - S(6)), c, Chrome.FieldBack(c), true, false, _error, true);
            if (_error) Chrome.DrawText(g, "Not a coordinate", Font, new Rectangle(_readout.Right - S(120), _readout.Y, S(116), _readout.Height), c.Danger, ContentAlignment.MiddleRight, back: Chrome.FieldBack(c));
        }
        else
        {
            Chrome.DrawText(g, ReadoutText(), Font, new Rectangle(_readout.X + S(4), _readout.Y, _readout.Width - S(8), _readout.Height), c.Text, ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: c.Surface);
        }

        if (measure.Length > 0)
        {
            var mx = rtl ? 1 + pad + rightWidth : _readout.Right + pad;
            Chrome.DrawText(g, measure, BoldFont, new Rectangle(mx, 1, measureWidth, h), c.Warning, ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: c.Surface);
        }

        if (right.Length > 0)
        {
            var rx = rtl ? 1 + pad : Width - 1 - rightWidth;
            Chrome.DrawText(g, right, Font, new Rectangle(rx, 1, rightWidth - pad, h), c.Muted, rtl ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight, back: c.Surface);
        }
    }
}

/// <summary>Tool strip for a map view: pan and select, measure distance or area, clear, fit all layers, toggle units and the grid of latitude and longitude lines.</summary>
public class EnterpriseGeoToolbarControl : EnterpriseGeoViewBoundControl
{
    private enum Tool { Navigate, Distance, Area, Clear, Extent, Units, Graticule }

    private static readonly Tool[] Order = { Tool.Navigate, Tool.Distance, Tool.Area, Tool.Clear, Tool.Extent, Tool.Units, Tool.Graticule };
    private readonly ThemedToolTip _tip;
    private Orientation _orientation = Orientation.Horizontal;
    private int _hot = -1;
    private int _pressed = -1;

    public EnterpriseGeoToolbarControl()
    {
        Size = new Size(260, 40);
        AccessibleRole = AccessibleRole.ToolBar;
        _tip = new ThemedToolTip(() => Colors, () => Font);
    }

    [DefaultValue(Orientation.Horizontal)]
    public Orientation Orientation
    {
        get => _orientation;
        set
        {
            _orientation = value;
            Size = value == Orientation.Horizontal ? new Size(S(Order.Length * 38 + 8), S(40)) : new Size(S(40), S(Order.Length * 38 + 8));
            Invalidate();
        }
    }

    private Rectangle Cell(int index)
    {
        var size = S(34);
        var gap = S(4);
        var offset = S(4) + index * (size + gap);
        if (_orientation == Orientation.Vertical) return new Rectangle(S(3), offset, size, size);
        var x = RightToLeft == RightToLeft.Yes ? Width - S(3) - size - index * (size + gap) - S(1) : offset;
        return new Rectangle(x, S(3), size, size);
    }

    private static string Title(Tool tool, EnterpriseGeoViewControl? view) => tool switch
    {
        Tool.Navigate => "Pan and select",
        Tool.Distance => "Measure distance",
        Tool.Area => "Measure area",
        Tool.Clear => "Clear measurement",
        Tool.Extent => "Zoom to all layers",
        Tool.Units => "Units: " + (view?.Units.ToString() ?? "Metric") + " (click to change)",
        _ => "Show or hide the latitude and longitude grid",
    };

    private bool IsOn(Tool tool) => View != null && tool switch
    {
        Tool.Navigate => View.Tool == GeoTool.Navigate,
        Tool.Distance => View.Tool == GeoTool.MeasureDistance,
        Tool.Area => View.Tool == GeoTool.MeasureArea,
        Tool.Graticule => View.ShowGraticule,
        _ => false,
    };

    private void Execute(Tool tool)
    {
        if (View == null) return;
        switch (tool)
        {
            case Tool.Navigate: View.Tool = GeoTool.Navigate; break;
            case Tool.Distance: View.Tool = GeoTool.MeasureDistance; break;
            case Tool.Area: View.Tool = GeoTool.MeasureArea; break;
            case Tool.Clear: View.ClearMeasurement(); break;
            case Tool.Extent: View.ZoomToExtent(); break;
            case Tool.Units: View.Units = (GeoUnitSystem)(((int)View.Units + 1) % 3); break;
            case Tool.Graticule: View.ShowGraticule = !View.ShowGraticule; break;
        }

        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hot = -1;
        for (var i = 0; i < Order.Length; i++) if (Cell(i).Contains(e.Location)) hot = i;
        if (hot == _hot) return;
        _hot = hot;
        if (hot >= 0) _tip.Show(this, Title(Order[hot], View), new Point(Cell(hot).X, Cell(hot).Bottom + S(4)));
        else _tip.Hide();
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = -1;
        _tip.Hide();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        for (var i = 0; i < Order.Length; i++)
        {
            if (!Cell(i).Contains(e.Location)) continue;
            _pressed = i;
            _tip.Hide();
            Execute(Order[i]);
            return;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _pressed = -1;
        Invalidate();
    }

    private int _focusIndex;

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var forward = e.KeyCode is Keys.Right or Keys.Down;
        var backward = e.KeyCode is Keys.Left or Keys.Up;
        if (RightToLeft == RightToLeft.Yes && _orientation == Orientation.Horizontal) (forward, backward) = (backward, forward);
        if (forward) { _focusIndex = Math.Min(Order.Length - 1, _focusIndex + 1); e.Handled = true; Invalidate(); }
        else if (backward) { _focusIndex = Math.Max(0, _focusIndex - 1); e.Handled = true; Invalidate(); }
        else if (e.KeyCode is Keys.Enter or Keys.Space) { Execute(Order[_focusIndex]); e.Handled = true; }
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new InteractivePartsAccessibleObject(this, () => View == null ? "No map" : View.Tool.ToString(), () =>
        Order.Select((t, i) => new InteractivePart(Title(t, View), AccessibleRole.PushButton, Cell(i), "Press", () => Execute(t), IsOn(t) ? AccessibleStates.Checked : AccessibleStates.None)).ToList(), name: () => "Map tools");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g);
        var c = Colors;
        for (var i = 0; i < Order.Length; i++)
        {
            var r = Cell(i);
            var on = IsOn(Order[i]);
            var hot = i == _hot;
            var fill = on ? c.SelectionBack : hot ? c.HoverBack : c.Surface;
            Chrome.FillRounded(g, r, fill, Math.Max(2, Chrome.Radius));
            if (on) Chrome.DrawRoundedBorder(g, r, c.Primary, Math.Max(2, Chrome.Radius));
            if (Focused && i == _focusIndex) Chrome.DrawFocusRing(g, r, c, Math.Max(2, Chrome.Radius));
            var ink = !Enabled || View == null ? c.Disabled : on ? c.SelectionText : c.Text;
            DrawIcon(g, Order[i], Rectangle.Inflate(r, -S(8), -S(8)), ink, fill, c);
        }
    }

    private void DrawIcon(Graphics g, Tool tool, Rectangle r, Color ink, Color back, ControlColors c)
    {
        using var pen = new Pen(ink, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, a = r.Width / 2f;
        switch (tool)
        {
            case Tool.Navigate:
            {
                var pts = new[] { new PointF(cx - a * 0.55f, cy - a), new PointF(cx - a * 0.55f, cy + a * 0.7f), new PointF(cx - a * 0.1f, cy + a * 0.3f), new PointF(cx + a * 0.25f, cy + a), new PointF(cx + a * 0.55f, cy + a * 0.85f), new PointF(cx + a * 0.2f, cy + a * 0.2f), new PointF(cx + a * 0.8f, cy + a * 0.15f) };
                using var brush = new SolidBrush(ink);
                g.FillPolygon(brush, pts);
                break;
            }

            case Tool.Distance:
            {
                g.DrawLine(pen, cx - a, cy + a * 0.6f, cx + a, cy - a * 0.6f);
                using var brush = new SolidBrush(ink);
                g.FillEllipse(brush, cx - a - 2, cy + a * 0.6f - 2.5f, 5, 5);
                g.FillEllipse(brush, cx + a - 3, cy - a * 0.6f - 2.5f, 5, 5);
                break;
            }

            case Tool.Area:
            {
                var pts = new[] { new PointF(cx - a, cy + a * 0.7f), new PointF(cx - a * 0.7f, cy - a * 0.8f), new PointF(cx + a * 0.8f, cy - a * 0.3f), new PointF(cx + a * 0.5f, cy + a * 0.8f) };
                using var fill = new SolidBrush(Color.FromArgb(60, ink));
                g.FillPolygon(fill, pts);
                g.DrawPolygon(pen, pts);
                break;
            }

            case Tool.Clear:
                g.DrawLine(pen, cx - a * 0.75f, cy - a * 0.75f, cx + a * 0.75f, cy + a * 0.75f);
                g.DrawLine(pen, cx + a * 0.75f, cy - a * 0.75f, cx - a * 0.75f, cy + a * 0.75f);
                break;
            case Tool.Extent:
            {
                var k = a * 0.55f;
                foreach (var (sx, sy) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                {
                    g.DrawLine(pen, cx + sx * a, cy + sy * a, cx + sx * (a - k), cy + sy * a);
                    g.DrawLine(pen, cx + sx * a, cy + sy * a, cx + sx * a, cy + sy * (a - k));
                }

                g.DrawRectangle(pen, cx - a * 0.3f, cy - a * 0.3f, a * 0.6f, a * 0.6f);
                break;
            }

            case Tool.Units:
            {
                var text = View?.Units switch { GeoUnitSystem.Imperial => "ft", GeoUnitSystem.Nautical => "nm", _ => "m" };
                Chrome.DrawText(g, text, BoldFont, Rectangle.Inflate(r, S(4), S(4)), ink, ContentAlignment.MiddleCenter, back: back);
                break;
            }

            default:
                g.DrawEllipse(pen, cx - a, cy - a, a * 2, a * 2);
                g.DrawEllipse(pen, cx - a * 0.45f, cy - a, a * 0.9f, a * 2);
                g.DrawLine(pen, cx - a, cy, cx + a, cy);
                break;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }
}
