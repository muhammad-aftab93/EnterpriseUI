using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Map;
using EnterpriseUI.Theming;
using EnterpriseUI.WinForms;

namespace EnterpriseUI.WinForms;

/// <summary>
/// Map view. Drag or use the arrow keys to pan, the wheel or +/- to zoom, click a marker or use Page Up/Page Down to select it.
/// </summary>
public class EnterpriseMapControl : Control, IThemeableControl
{
    private readonly EnterpriseGeoMap _map = new();
    private readonly EventHandler<ITheme> _themeHandler;
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private GeoMarker? _hoveredMarker;
    private GeoMarker? _selectedMarker;
    private bool _panning;
    private bool _panMoved;
    private Point _panDown;
    private Point _panLast;
    private int _wheelRemainder;

    public string? ThemeOverride { get; set; }

    public GeoLocation Center
    {
        get => _map.Center;
        set { _map.Center = value; Invalidate(); }
    }

    public int ZoomLevel
    {
        get => _map.ZoomLevel;
        set { _map.ZoomLevel = value; Invalidate(); }
    }

    public List<GeoMarker> Markers => _map.Markers;

    public string? AriaLabel
    {
        get => _map.AriaLabel;
        set
        {
            _map.AriaLabel = value;
            UpdateAccessibleName();
        }
    }

    public GeoMarker? SelectedMarker
    {
        get => _selectedMarker;
        set => SelectMarker(value);
    }

    public event EventHandler? SelectedMarkerChanged;

    public EnterpriseMapControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);

        DoubleBuffered = true;
        TabStop = true;
        Size = new Size(600, 380);
        Font = new Font("Segoe UI", 10f);
        AccessibleRole = AccessibleRole.List;
        UpdateAccessibleName();

        _themeHandler = (_, newTheme) => OnThemeChanged(newTheme);
        ThemeManager.Instance.ThemeChanged += _themeHandler;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeManager.Instance.ThemeChanged -= _themeHandler;
        base.Dispose(disposing);
    }

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        Invalidate();
    }

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    private void UpdateAccessibleName()
    {
        AccessibleName = string.IsNullOrWhiteSpace(_map.AriaLabel) ? "Map" : _map.AriaLabel;
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
    }

    private float PxPerDegree() => (float)Math.Pow(1.8, _map.ZoomLevel) * DeviceDpi / 96f;

    private PointF LatLonToScreen(GeoLocation loc)
    {
        // Simple Equirectangular projection centered on map Center
        var cx = Width / 2f;
        var cy = Height / 2f;
        var scale = PxPerDegree();

        var x = cx + (float)(loc.Longitude - _map.Center.Longitude) * scale;
        var y = cy - (float)(loc.Latitude - _map.Center.Latitude) * scale;
        return new PointF(x, y);
    }

    private GeoLocation ScreenToGeo(PointF point)
    {
        var scale = PxPerDegree();
        return new GeoLocation(
            _map.Center.Latitude - (point.Y - Height / 2f) / scale,
            _map.Center.Longitude + (point.X - Width / 2f) / scale);
    }

    private void SetCenter(double latitude, double longitude)
    {
        _map.Center = new GeoLocation(Math.Clamp(latitude, -85d, 85d), Math.Clamp(longitude, -180d, 180d));
        Invalidate();
    }

    private void PanByPixels(float dx, float dy)
    {
        var scale = PxPerDegree();
        SetCenter(_map.Center.Latitude + dy / scale, _map.Center.Longitude - dx / scale);
    }

    private void ZoomAt(int delta, PointF anchor)
    {
        var zoom = Math.Clamp(_map.ZoomLevel + delta, 1, 20);
        if (zoom == _map.ZoomLevel) return;

        var before = ScreenToGeo(anchor);
        _map.ZoomLevel = zoom;
        var scale = PxPerDegree();
        SetCenter(before.Latitude + (anchor.Y - Height / 2f) / scale, before.Longitude - (anchor.X - Width / 2f) / scale);
    }

    private Rectangle MarkerBounds(GeoMarker marker)
    {
        var p = LatLonToScreen(marker.Location);
        return new Rectangle((int)(p.X - S(10)), (int)(p.Y - S(24)), S(20), S(24));
    }

    private GeoMarker? FindMarkerAt(Point pt)
    {
        for (var i = _map.Markers.Count - 1; i >= 0; i--)
        {
            if (MarkerBounds(_map.Markers[i]).Contains(pt)) return _map.Markers[i];
        }

        return null;
    }

    private void SelectMarker(GeoMarker? marker)
    {
        if (marker != null && !_map.Markers.Contains(marker)) marker = null;
        if (ReferenceEquals(marker, _selectedMarker)) return;
        _selectedMarker = marker;
        if (marker != null)
        {
            if (!ClientRectangle.Contains(Point.Round(LatLonToScreen(marker.Location))))
            {
                SetCenter(marker.Location.Latitude, marker.Location.Longitude);
            }

            if (IsHandleCreated)
            {
                var index = _map.Markers.IndexOf(marker);
                AccessibilityNotifyClients(AccessibleEvents.Focus, index);
                AccessibilityNotifyClients(AccessibleEvents.Selection, index);
            }
        }

        SelectedMarkerChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    private void CycleMarker(int step)
    {
        var count = _map.Markers.Count;
        if (count == 0) return;
        var current = _selectedMarker == null ? -1 : _map.Markers.IndexOf(_selectedMarker);
        var next = current < 0 ? (step > 0 ? 0 : count - 1) : (current + step + count) % count;
        SelectMarker(_map.Markers[next]);
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) switch
    {
        Keys.Left or Keys.Right or Keys.Up or Keys.Down => true,
        _ => base.IsInputKey(keyData)
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = Math.Max(S(40), Math.Min(Width, Height) / 8f);
        var center = new PointF(Width / 2f, Height / 2f);
        switch (e.KeyCode)
        {
            case Keys.Left: PanByPixels(step, 0); break;
            case Keys.Right: PanByPixels(-step, 0); break;
            case Keys.Up: PanByPixels(0, step); break;
            case Keys.Down: PanByPixels(0, -step); break;
            case Keys.Add:
            case Keys.Oemplus: ZoomAt(1, center); break;
            case Keys.Subtract:
            case Keys.OemMinus: ZoomAt(-1, center); break;
            case Keys.PageDown: CycleMarker(1); break;
            case Keys.PageUp: CycleMarker(-1); break;
            case Keys.Escape:
                if (_selectedMarker == null) return;
                SelectMarker(null);
                break;
            default: return;
        }

        e.Handled = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        _panning = true;
        _panMoved = false;
        _panDown = e.Location;
        _panLast = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_panning)
        {
            var drag = SystemInformation.DragSize;
            if (!_panMoved && Math.Abs(e.X - _panDown.X) < drag.Width / 2 && Math.Abs(e.Y - _panDown.Y) < drag.Height / 2) return;
            _panMoved = true;
            Cursor = Cursors.SizeAll;
            PanByPixels(e.X - _panLast.X, e.Y - _panLast.Y);
            _panLast = e.Location;
            return;
        }

        var marker = FindMarkerAt(e.Location);
        if (marker != _hoveredMarker)
        {
            _hoveredMarker = marker;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_panning) return;
        _panning = false;
        Cursor = Cursors.Default;
        if (!_panMoved) SelectMarker(FindMarkerAt(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoveredMarker != null)
        {
            _hoveredMarker = null;
            Invalidate();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _wheelRemainder += e.Delta;
        var steps = _wheelRemainder / 120;
        if (steps == 0) return;
        _wheelRemainder -= steps * 120;
        ZoomAt(steps, e.Location);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new SpecializedAccessibleObject(
        this, AccessibleRole.List,
        count: () => _map.Markers.Count,
        child: CreateMarkerAccessible,
        selected: () => _selectedMarker == null ? -1 : _map.Markers.IndexOf(_selectedMarker),
        value: () => $"Zoom {_map.ZoomLevel}, center {_map.Center.Latitude:F2}, {_map.Center.Longitude:F2}, {_map.Markers.Count} markers",
        description: () => "Arrow keys pan, plus and minus zoom, Page Up and Page Down select markers.");

    private AccessibleObject? CreateMarkerAccessible(SpecializedAccessibleObject parent, int index)
    {
        var marker = _map.Markers[index];
        return new SpecializedItemAccessibleObject(
            this, parent, index, AccessibleRole.ListItem,
            () => marker.Title,
            () => MarkerBounds(marker),
            value: () => $"{marker.Location.Latitude:F4}, {marker.Location.Longitude:F4}",
            description: () => marker.Description,
            selected: () => ReferenceEquals(_selectedMarker, marker),
            onSelect: () => SelectMarker(marker),
            defaultAction: "Select");
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Chrome.Prepare(g);

        var border = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.BorderColor, Color.FromArgb(220, 220, 220));
        var primary = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Primary, Color.FromArgb(0, 120, 215));
        var ocean = Color.FromArgb(235, 242, 250);
        var land = Color.FromArgb(242, 244, 246);
        var scale = PxPerDegree();

        g.Clear(ocean);

        // World extent with a geographic grid so panning and zooming are visible
        var topLeft = LatLonToScreen(new GeoLocation(85, -180));
        var bottomRight = LatLonToScreen(new GeoLocation(-85, 180));
        var world = RectangleF.Intersect(RectangleF.FromLTRB(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y), new RectangleF(0, 0, Width, Height));
        if (world.Width > 0 && world.Height > 0)
        {
            using var landBrush = new SolidBrush(land);
            using var gridPen = new Pen(Color.FromArgb(50, border), 1f) { DashStyle = DashStyle.Dash };
            g.FillRectangle(landBrush, world);

            var step = 90d;
            foreach (var candidate in new[] { 90d, 45d, 30d, 15d, 10d, 5d, 2d, 1d, 0.5d, 0.25d, 0.1d, 0.05d, 0.01d, 0.005d, 0.001d })
            {
                if (candidate * scale < S(60)) break;
                step = candidate;
            }

            var halfW = Width / 2d / scale;
            var halfH = Height / 2d / scale;
            for (var lon = Math.Ceiling((_map.Center.Longitude - halfW) / step) * step; lon <= _map.Center.Longitude + halfW; lon += step)
            {
                var x = LatLonToScreen(new GeoLocation(_map.Center.Latitude, lon)).X;
                if (x >= world.Left && x <= world.Right) g.DrawLine(gridPen, x, world.Top, x, world.Bottom);
            }

            for (var lat = Math.Ceiling((_map.Center.Latitude - halfH) / step) * step; lat <= _map.Center.Latitude + halfH; lat += step)
            {
                var y = LatLonToScreen(new GeoLocation(lat, _map.Center.Longitude)).Y;
                if (y >= world.Top && y <= world.Bottom) g.DrawLine(gridPen, world.Left, y, world.Right, y);
            }
        }

        // Draw Markers
        using var boldFont = new Font(Font, FontStyle.Bold);
        using var labelBrush = new SolidBrush(Color.FromArgb(40, 40, 40));
        using var shadowBrush = new SolidBrush(Color.FromArgb(50, 0, 0, 0));
        using var centerBrush = new SolidBrush(Color.White);
        using var selectedPen = new Pen(primary, Chrome.FocusWidthFor(g) + 1);
        var visibleArea = Rectangle.Inflate(ClientRectangle, S(200), S(200));
        foreach (var m in _map.Markers)
        {
            var p = LatLonToScreen(m.Location);
            if (!visibleArea.Contains(Point.Round(p))) continue;

            using var markerBrush = new SolidBrush(SpecializedSupport.ParseColor(m.Color, Color.FromArgb(209, 52, 56)));

            // Shadow
            g.FillEllipse(shadowBrush, p.X - S(5), p.Y + S(2), S(10), S(4));

            // Pin Shape
            using var pinPath = new GraphicsPath();
            pinPath.AddEllipse(p.X - S(7), p.Y - S(22), S(14), S(14));
            pinPath.AddPolygon(new[] { new PointF(p.X - S(6), p.Y - S(14)), new PointF(p.X + S(6), p.Y - S(14)), new PointF(p.X, p.Y) });
            g.FillPath(markerBrush, pinPath);
            if (ReferenceEquals(m, _selectedMarker)) g.DrawPath(selectedPen, pinPath);

            g.FillEllipse(centerBrush, p.X - S(3), p.Y - S(18), S(6), S(6));

            // Label
            g.DrawString(m.Title, boldFont, labelBrush, p.X + S(10), p.Y - S(20));
        }

        // Active Marker Tooltip
        var tipMarker = _hoveredMarker ?? _selectedMarker;
        if (tipMarker != null && _map.Markers.Contains(tipMarker))
        {
            var p = LatLonToScreen(tipMarker.Location);
            var tip = string.IsNullOrEmpty(tipMarker.Description) ? tipMarker.Title : $"{tipMarker.Title}\n{tipMarker.Description}";
            using var tipFont = new Font("Segoe UI", 10f);
            var sz = g.MeasureString(tip, tipFont);
            var tipW = sz.Width + S(16);
            var tipH = sz.Height + S(10);
            var tipY = p.Y - S(50) - sz.Height;
            if (tipY < S(4)) tipY = p.Y + S(8);
            var tipRect = new RectangleF(Math.Clamp(p.X - (sz.Width / 2), S(4), Math.Max(S(4), Width - tipW - S(4))), tipY, tipW, tipH);

            using var tipBg = new SolidBrush(Color.FromArgb(240, 30, 30, 30));
            using var tipFg = new SolidBrush(Color.White);
            g.FillRoundedRectangle(tipBg, tipRect, S(4));
            g.DrawString(tip, tipFont, tipFg, tipRect.X + S(8), tipRect.Y + S(5));
        }

        // Zoom / Position Overlay
        using (var infoBrush = new SolidBrush(Color.FromArgb(180, 255, 255, 255)))
        using (var textBrush = new SolidBrush(Color.Black))
        using (var font = new Font(Font, FontStyle.Regular))
        {
            var status = $"Zoom: {_map.ZoomLevel}x  |  Center: ({_map.Center.Latitude:F2}, {_map.Center.Longitude:F2})  |  Markers: {_map.Markers.Count}";
            var statusW = g.MeasureString(status, font).Width + S(8);
            g.FillRectangle(infoBrush, S(10), Height - S(28), statusW, S(20));
            g.DrawString(status, font, textBrush, S(14), Height - S(26));
        }

        if (Focused)
        {
            using var focusPen = new Pen(primary, Chrome.FocusWidthFor(g));
            g.DrawRectangle(focusPen, 1, 1, Width - 3, Height - 3);
        }
    }
}
