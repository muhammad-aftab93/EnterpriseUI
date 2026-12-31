using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

public enum GeoTool { Navigate, MeasureDistance, MeasureArea }

/// <summary>
/// Interactive map for geographic data: vector layers (points, lines, polygons), gridded surfaces with contour lines, heat layers, optional
/// tile basemaps, measuring and feature identification. Drag to pan, wheel to zoom, Ctrl+drag to rotate, click to select a feature.
/// Arrow keys pan, + and - zoom, Home fits all layers, Page Up and Page Down step through features, N resets north, Esc clears.
/// </summary>
public class EnterpriseGeoViewControl : EnterpriseControlBase
{
    private readonly GeoViewport _vp = new() { Zoom = 3 };
    private readonly GeoMeasureSession _measure = new();
    private readonly ThemedToolTip _tip;
    private readonly Dictionary<GeoSurfaceLayer, (Bitmap Image, string Key)> _surfaceCache = new();
    private GeoMapModel _map = new();
    private GeoTool _tool = GeoTool.Navigate;
    private GeoVectorLayer? _selectedLayer;
    private GeoFeature? _selectedFeature;
    private GeoFeature? _hoverFeature;
    private Color _background = Color.Empty;
    private IGeoTileSource? _tiles;
    private bool _showGraticule = true;
    private bool _showNavigation = true;
    private bool _showIdentify = true;
    private GeoUnitSystem _units = GeoUnitSystem.Metric;
    private GeoCoordinateFormat _format = GeoCoordinateFormat.DecimalDegrees;
    private bool _dragging;
    private bool _rotating;
    private bool _dragMoved;
    private Point _dragStart;
    private Point _dragLast;
    private double _rotateStart;
    private int _hoverButton = -1;
    private Rectangle _popupBounds;
    private readonly List<Rectangle> _labelRects = new();
    private readonly List<(Rectangle Bounds, GeoVectorLayer Layer, GeoFeature Feature)> _hitPoints = new();
    private readonly List<(Rectangle Bounds, GeoCluster Cluster, GeoVectorLayer Layer)> _hitClusters = new();
    private GeoPoint _pointer;
    private bool _hasPointer;

    public EnterpriseGeoViewControl()
    {
        Size = new Size(640, 420);
        AccessibleRole = AccessibleRole.Diagram;
        _tip = new ThemedToolTip(() => Colors, () => Font);
        Wire(_map);
        _vp.Width = Width;
        _vp.Height = Height;
    }

    // ---- model ------------------------------------------------------------------------------------

    /// <summary>The layers and bookmarks shown by this view. Assigning a new model replaces the content.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public GeoMapModel Map
    {
        get => _map;
        set
        {
            if (ReferenceEquals(value, _map)) return;
            _map.Changed -= OnMapChanged;
            _map = value ?? new GeoMapModel();
            Wire(_map);
            ClearSelection();
            InvalidateSurfaces();
            Invalidate();
            LayersChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Wire(GeoMapModel map) => map.Changed += OnMapChanged;

    private void OnMapChanged(object? sender, EventArgs e)
    {
        if (_selectedLayer != null && !_map.Layers.Contains(_selectedLayer)) ClearSelection();
        InvalidateSurfaces();
        RefitIfNeeded();
        Invalidate();
        LayersChanged?.Invoke(this, EventArgs.Empty);
    }

    [Browsable(false)]
    public GeoViewport Viewport => _vp;

    /// <summary>Distance and area measurement collected by the measure tools.</summary>
    [Browsable(false)]
    public GeoMeasureSession Measurement => _measure;

    [Browsable(false)]
    public GeoPoint Center
    {
        get => _vp.Center;
        set { _vp.Center = value; ViewUpdated(); }
    }

    [DefaultValue(3.0)]
    public double Zoom
    {
        get => _vp.Zoom;
        set { _vp.Zoom = value; ViewUpdated(); }
    }

    /// <summary>Bearing in degrees shown at the top of the view; 0 keeps north up.</summary>
    [DefaultValue(0.0)]
    public double Rotation
    {
        get => _vp.Rotation;
        set { _vp.Rotation = value; ViewUpdated(); }
    }

    [DefaultValue(GeoTool.Navigate)]
    public GeoTool Tool
    {
        get => _tool;
        set
        {
            if (_tool == value) return;
            _tool = value;
            _measure.Mode = value == GeoTool.MeasureArea ? GeoMeasureMode.Area : GeoMeasureMode.Distance;
            if (value != GeoTool.Navigate) _measure.Clear();
            Cursor = value == GeoTool.Navigate ? Cursors.Default : Cursors.Cross;
            ToolChanged?.Invoke(this, EventArgs.Empty);
            MeasurementChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    [DefaultValue(GeoUnitSystem.Metric)]
    public GeoUnitSystem Units
    {
        get => _units;
        set { _units = value; _measure.Units = value; MeasurementChanged?.Invoke(this, EventArgs.Empty); Invalidate(); }
    }

    [DefaultValue(GeoCoordinateFormat.DecimalDegrees)]
    public GeoCoordinateFormat CoordinateFormat
    {
        get => _format;
        set { _format = value; Invalidate(); }
    }

    [DefaultValue(true)]
    public bool ShowGraticule
    {
        get => _showGraticule;
        set { _showGraticule = value; Invalidate(); }
    }

    /// <summary>Zoom and fit buttons in the corner of the view.</summary>
    [DefaultValue(true)]
    public bool ShowNavigationButtons
    {
        get => _showNavigation;
        set { _showNavigation = value; Invalidate(); }
    }

    /// <summary>A click selects the feature under it. Switch off to use clicks only to pick positions (see <see cref="MapClicked"/>).</summary>
    [DefaultValue(true)]
    public bool SelectOnClick
    {
        get => _selectOnClick;
        set => _selectOnClick = value;
    }

    private bool _selectOnClick = true;

    /// <summary>Show a callout with the attributes of the selected feature.</summary>
    [DefaultValue(true)]
    public bool ShowIdentifyPopup
    {
        get => _showIdentify;
        set { _showIdentify = value; Invalidate(); }
    }

    /// <summary>Colour behind the data; empty uses a neutral tone of the theme.</summary>
    public Color BackgroundColor
    {
        get => _background;
        set { _background = value; Invalidate(); }
    }

    private bool ShouldSerializeBackgroundColor() => !_background.IsEmpty;
    private void ResetBackgroundColor() => BackgroundColor = Color.Empty;

    /// <summary>Optional tiles drawn under all layers.</summary>
    [Browsable(false)]
    public IGeoTileSource? TileSource
    {
        get => _tiles;
        set { _tiles = value; Invalidate(); }
    }

    /// <summary>A spot to mark on the map, for example the position under the pointer in an elevation profile.</summary>
    [Browsable(false)]
    public GeoPoint? HighlightedLocation
    {
        get => _highlight;
        set { _highlight = value; Invalidate(); }
    }

    private GeoPoint? _highlight;

    [Browsable(false)]
    public GeoVectorLayer? SelectedLayer => _selectedLayer;

    [Browsable(false)]
    public GeoFeature? SelectedFeature => _selectedFeature;

    public event EventHandler? ViewChanged;

    /// <summary>Layers were added, removed, reordered, switched or restyled.</summary>
    public event EventHandler? LayersChanged;
    public event EventHandler<GeoFeatureEventArgs>? SelectedFeatureChanged;
    public event EventHandler<GeoPointEventArgs>? PointerMoved;
    public event EventHandler<GeoPointEventArgs>? MapClicked;
    public event EventHandler? MeasurementChanged;
    public event EventHandler? ToolChanged;

    /// <summary>Pointer position in map coordinates, or null while the pointer is outside the view.</summary>
    [Browsable(false)]
    public GeoPoint? PointerLocation => _hasPointer ? _pointer : null;

    // ---- navigation -------------------------------------------------------------------------------

    private void ViewUpdated()
    {
        if (!_fitting) _userMoved = true;
        Invalidate();
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    private bool _autoFit;
    private bool _userMoved;
    private bool _fitting;

    /// <summary>Keep all layers in view as the control is resized or layers change, until the view is moved by the user or by code.</summary>
    [DefaultValue(false)]
    public bool AutoFit
    {
        get => _autoFit;
        set
        {
            _autoFit = value;
            _userMoved = false;
            RefitIfNeeded();
        }
    }

    private void RefitIfNeeded()
    {
        if (!_autoFit || _userMoved || Width < 50 || Height < 50 || _map.Extent.IsEmpty) return;
        ZoomToBounds(_map.Extent);
    }

    public void GoTo(GeoPoint location, double? zoom = null)
    {
        _vp.Center = location;
        if (zoom.HasValue) _vp.Zoom = zoom.Value;
        ViewUpdated();
    }

    public void ZoomBy(double levels)
    {
        _vp.ZoomAt(levels, Width / 2.0, Height / 2.0);
        ViewUpdated();
    }

    public void ZoomToExtent() => ZoomToBounds(_map.Extent);

    public void ZoomToLayer(GeoLayer layer) => ZoomToBounds(layer.Extent);

    public void ZoomToFeature(GeoFeature feature)
    {
        var b = feature.Geometry.Bounds;
        if (b.IsEmpty) return;
        if (feature.Geometry.IsPoint && feature.Geometry.Points.Count == 1) GoTo(feature.Geometry.Points[0], Math.Max(_vp.Zoom, 12));
        else ZoomToBounds(b);
    }

    public void ZoomToBounds(GeoBounds bounds)
    {
        if (bounds.IsEmpty) return;
        _vp.Width = Width;
        _vp.Height = Height;
        _vp.Fit(bounds.Expand(0.05), S(28));
        _fitting = true;
        try { ViewUpdated(); }
        finally { _fitting = false; }
    }

    public GeoBookmark AddBookmark(string name)
    {
        var bookmark = new GeoBookmark(name, _vp.Center, _vp.Zoom);
        _map.Bookmarks.Add(bookmark);
        return bookmark;
    }

    public void GoToBookmark(GeoBookmark bookmark) => GoTo(bookmark.Center, bookmark.Zoom);

    public void ResetNorth()
    {
        _vp.Rotation = 0;
        ViewUpdated();
    }

    // ---- selection --------------------------------------------------------------------------------

    public void SelectFeature(GeoVectorLayer? layer, GeoFeature? feature)
    {
        if (ReferenceEquals(feature, _selectedFeature) && ReferenceEquals(layer, _selectedLayer)) return;
        _selectedLayer = feature == null ? null : layer;
        _selectedFeature = feature;
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        SelectedFeatureChanged?.Invoke(this, new GeoFeatureEventArgs(_selectedLayer, _selectedFeature));
        Invalidate();
    }

    public void ClearSelection() => SelectFeature(null, null);

    private IEnumerable<(GeoVectorLayer Layer, GeoFeature Feature)> SelectableFeatures() =>
        _map.Layers.OfType<GeoVectorLayer>().Where(l => l.IsVisibleAtZoom(_vp.Zoom) && l.IsSelectable).SelectMany(l => l.Features.Select(f => (l, f)));

    private void StepSelection(int step)
    {
        var all = SelectableFeatures().ToList();
        if (all.Count == 0) return;
        var current = _selectedFeature == null ? -1 : all.FindIndex(x => ReferenceEquals(x.Feature, _selectedFeature));
        var next = current < 0 ? (step > 0 ? 0 : all.Count - 1) : (current + step + all.Count) % all.Count;
        SelectFeature(all[next].Layer, all[next].Feature);
        var p = all[next].Feature.Geometry.Centroid;
        var (sx, sy) = _vp.ToScreen(p);
        if (sx < S(30) || sy < S(30) || sx > Width - S(30) || sy > Height - S(30)) GoTo(p);
    }

    // ---- measuring --------------------------------------------------------------------------------

    public void ClearMeasurement()
    {
        _measure.Clear();
        MeasurementChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    private void UndoMeasurement()
    {
        _measure.Undo();
        MeasurementChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    // ---- layout -----------------------------------------------------------------------------------

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        _vp.Width = Math.Max(1, Width);
        _vp.Height = Math.Max(1, Height);
        InvalidateSurfaces();
        RefitIfNeeded();
    }

    private Rectangle[] NavButtons()
    {
        var size = S(30);
        var gap = S(4);
        var x = RightToLeft == RightToLeft.Yes ? Width - S(10) - size : S(10);
        return new[]
        {
            new Rectangle(x, S(10), size, size),
            new Rectangle(x, S(10) + size + gap, size, size),
            new Rectangle(x, S(10) + 2 * (size + gap), size, size),
        };
    }

    // ---- mouse ------------------------------------------------------------------------------------

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Focused) Focus();
        if (_showNavigation && e.Button == MouseButtons.Left)
        {
            var buttons = NavButtons();
            for (var i = 0; i < buttons.Length; i++)
            {
                if (!buttons[i].Contains(e.Location)) continue;
                if (i == 0) ZoomBy(1);
                else if (i == 1) ZoomBy(-1);
                else if (_map.Extent.IsEmpty) GoTo(new GeoPoint(20, 0), 2);
                else ZoomToExtent();
                return;
            }
        }

        if (_popupBounds.Contains(e.Location)) return;
        if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Middle || e.Button == MouseButtons.Right)
        {
            _dragging = true;
            _dragMoved = false;
            _dragStart = _dragLast = e.Location;
            _rotating = (ModifierKeys & Keys.Control) == Keys.Control || e.Button == MouseButtons.Right;
            _rotateStart = _vp.Rotation;
            Capture = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _pointer = _vp.FromScreen(e.X, e.Y);
        _hasPointer = true;
        PointerMoved?.Invoke(this, new GeoPointEventArgs(_pointer));
        if (_dragging)
        {
            var dx = e.X - _dragLast.X;
            var dy = e.Y - _dragLast.Y;
            if (!_dragMoved && Math.Abs(e.X - _dragStart.X) + Math.Abs(e.Y - _dragStart.Y) < S(4)) return;
            _dragMoved = true;
            _tip.Hide();
            if (_rotating) _vp.Rotation = _rotateStart + (e.X - _dragStart.X) * 0.5;
            else _vp.PanByPixels(dx, dy);
            _dragLast = e.Location;
            ViewUpdated();
            return;
        }

        var hover = -1;
        if (_showNavigation)
        {
            var buttons = NavButtons();
            for (var i = 0; i < buttons.Length; i++) if (buttons[i].Contains(e.Location)) hover = i;
        }

        if (hover != _hoverButton)
        {
            _hoverButton = hover;
            Invalidate();
        }

        UpdateHover(e.Location);
        if (_tool != GeoTool.Navigate && _measure.Points.Count > 0) Invalidate();
    }

    private void UpdateHover(Point location)
    {
        GeoFeature? hit = null;
        if (_tool == GeoTool.Navigate && _hoverButton < 0 && !_popupBounds.Contains(location))
        {
            foreach (var (bounds, _, feature) in _hitPoints)
            {
                if (bounds.Contains(location)) { hit = feature; break; }
            }

            if (hit == null && _hitClusters.Count == 0)
            {
                var p = _vp.FromScreen(location.X, location.Y);
                var hits = _map.HitTest(p, S(7) * _vp.MetersPerPixel, _vp.Zoom);
                if (hits.Count > 0) hit = hits[0].Feature;
            }
        }

        if (ReferenceEquals(hit, _hoverFeature)) return;
        _hoverFeature = hit;
        Cursor = hit != null ? Cursors.Hand : _tool == GeoTool.Navigate ? Cursors.Default : Cursors.Cross;
        if (hit != null) _tip.Show(this, hit.Name, new Point(location.X + S(14), location.Y - S(30)));
        else _tip.Hide();
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hasPointer = false;
        _hoverButton = -1;
        _hoverFeature = null;
        _tip.Hide();
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging) return;
        _dragging = false;
        Capture = false;
        if (_dragMoved) return;
        if (e.Button != MouseButtons.Left) return;
        var location = _vp.FromScreen(e.X, e.Y);
        MapClicked?.Invoke(this, new GeoPointEventArgs(location));
        if (_tool != GeoTool.Navigate)
        {
            _measure.Add(location);
            MeasurementChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
            return;
        }

        if (!_selectOnClick) return;

        foreach (var (bounds, cluster, _) in _hitClusters)
        {
            if (!bounds.Contains(e.Location)) continue;
            _vp.ZoomAt(1.5, (float)cluster.X, (float)cluster.Y);
            ViewUpdated();
            return;
        }

        foreach (var (bounds, layer, feature) in _hitPoints)
        {
            if (!bounds.Contains(e.Location)) continue;
            SelectFeature(layer, feature);
            return;
        }

        var hits = _map.HitTest(location, S(8) * _vp.MetersPerPixel, _vp.Zoom);
        if (hits.Count > 0) SelectFeature(hits[0].Layer, hits[0].Feature);
        else ClearSelection();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _vp.ZoomAt(e.Delta / 120.0 * 0.5, e.X, e.Y);
        ViewUpdated();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (_tool == GeoTool.Navigate && !_popupBounds.Contains(e.Location) && _hoverButton < 0)
        {
            _vp.ZoomAt(1, e.X, e.Y);
            ViewUpdated();
        }
        else if (_tool != GeoTool.Navigate)
        {
            Tool = GeoTool.Navigate;
        }
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) switch
    {
        Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.PageUp or Keys.PageDown or Keys.Escape or Keys.Back => true,
        _ => base.IsInputKey(keyData)
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = S(e.Shift ? 160 : 60);
        switch (e.KeyCode)
        {
            case Keys.Left: _vp.PanByPixels(step, 0); ViewUpdated(); e.Handled = true; break;
            case Keys.Right: _vp.PanByPixels(-step, 0); ViewUpdated(); e.Handled = true; break;
            case Keys.Up: _vp.PanByPixels(0, step); ViewUpdated(); e.Handled = true; break;
            case Keys.Down: _vp.PanByPixels(0, -step); ViewUpdated(); e.Handled = true; break;
            case Keys.Add: case Keys.Oemplus: ZoomBy(1); e.Handled = true; break;
            case Keys.Subtract: case Keys.OemMinus: ZoomBy(-1); e.Handled = true; break;
            case Keys.Home: ZoomToExtent(); e.Handled = true; break;
            case Keys.N: ResetNorth(); e.Handled = true; break;
            case Keys.PageDown: StepSelection(1); e.Handled = true; break;
            case Keys.PageUp: StepSelection(-1); e.Handled = true; break;
            case Keys.Back: if (_tool != GeoTool.Navigate) { UndoMeasurement(); e.Handled = true; } break;
            case Keys.Enter: if (_tool != GeoTool.Navigate) { Tool = GeoTool.Navigate; e.Handled = true; } break;
            case Keys.Escape:
                if (_tool != GeoTool.Navigate) ClearMeasurement();
                else ClearSelection();
                e.Handled = true;
                break;
        }
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ValueAccessibleObject(this, () =>
    {
        var text = $"Centre {GeoCoordinates.Format(_vp.Center, _format)}, scale 1:{_vp.ScaleDenominator():N0}, {_map.Layers.Count(l => l.IsVisible)} of {_map.Layers.Count} layers visible";
        if (_selectedFeature != null) text += ", selected " + _selectedFeature.Name;
        if (_measure.Points.Count > 0) text += ", " + _measure.Summary;
        return text;
    }, name: () => "Map");

    // ---- painting ---------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g, drawFocus: false);
        var c = Colors;
        _vp.Width = Math.Max(1, Width);
        _vp.Height = Math.Max(1, Height);
        _hitPoints.Clear();
        _hitClusters.Clear();
        _labelRects.Clear();
        _popupBounds = Rectangle.Empty;

        var inner = new Rectangle(1, 1, Math.Max(1, Width - 2), Math.Max(1, Height - 2));
        var state = g.Save();
        using (var clip = Chrome.RoundedRect(inner, Math.Max(0, Chrome.Radius - 1))) g.SetClip(clip);
        using (var back = new SolidBrush(_background.IsEmpty ? Chrome.Blend(c.Surface, c.Alt, 0.55) : _background)) g.FillRectangle(back, inner);

        DrawTiles(g);
        if (_showGraticule) DrawGraticule(g, c);
        foreach (var layer in _map.Layers)
        {
            if (!layer.IsVisibleAtZoom(_vp.Zoom) || layer.Opacity <= 0) continue;
            switch (layer)
            {
                case GeoSurfaceLayer surface: DrawSurface(g, surface, c); break;
                case GeoHeatLayer heat: DrawHeat(g, heat); break;
                case GeoVectorLayer vector: DrawVector(g, vector, c); break;
            }
        }

        DrawSelection(g, c);
        DrawMeasure(g, c);
        if (_highlight is { } spot)
        {
            var p = Px(spot);
            using var halo = new Pen(c.Surface, 5f);
            using var ring = new Pen(c.Danger, 2.5f);
            var r = S(9);
            g.DrawEllipse(halo, p.X - r, p.Y - r, r * 2, r * 2);
            g.DrawEllipse(ring, p.X - r, p.Y - r, r * 2, r * 2);
            g.DrawLine(ring, p.X - r - S(5), p.Y, p.X - r + S(3), p.Y);
            g.DrawLine(ring, p.X + r - S(3), p.Y, p.X + r + S(5), p.Y);
        }

        g.Restore(state);
        DrawNavigation(g, c);
        DrawPopup(g, c);
        if (Focused) Chrome.DrawFocusRing(g, new Rectangle(0, 0, Width, Height), c);
    }

    private PointF Px(GeoPoint p)
    {
        var (x, y) = _vp.ToScreen(p);
        return new PointF((float)x, (float)y);
    }

    private PointF[] Px(IReadOnlyList<GeoPoint> points)
    {
        var result = new PointF[points.Count];
        for (var i = 0; i < points.Count; i++) result[i] = GeoDraw.Clamp(Px(points[i]));
        return result;
    }

    private GeoBounds ViewBounds() => _vp.VisibleBounds.Expand(0.1);

    // tiles

    private void DrawTiles(Graphics g)
    {
        var source = _tiles;
        if (source == null) return;
        var z = Math.Clamp((int)Math.Round(_vp.Zoom), 0, source.MaxZoom);
        var n = 1 << z;
        var view = _vp.VisibleBounds;
        if (view.IsEmpty) return;
        int X(double lon) => (int)Math.Floor((lon + 180) / 360 * n);
        int Y(double lat)
        {
            var rad = Math.Clamp(lat, -GeoProjection.MaxMercatorLatitude, GeoProjection.MaxMercatorLatitude) * Math.PI / 180;
            return (int)Math.Floor((1 - Math.Log(Math.Tan(rad) + 1 / Math.Cos(rad)) / Math.PI) / 2 * n);
        }

        int x0 = Math.Clamp(X(view.MinLongitude), 0, n - 1), x1 = Math.Clamp(X(view.MaxLongitude), 0, n - 1);
        int y0 = Math.Clamp(Y(view.MaxLatitude), 0, n - 1), y1 = Math.Clamp(Y(view.MinLatitude), 0, n - 1);
        if ((x1 - x0 + 1) * (y1 - y0 + 1) > 120) return;
        GeoPoint Corner(int tx, int ty) => new(Math.Atan(Math.Sinh(Math.PI * (1 - 2.0 * ty / n))) * 180 / Math.PI, tx / (double)n * 360 - 180);
        var oldMode = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        using var attrs = new ImageAttributes();
        attrs.SetWrapMode(WrapMode.TileFlipXY);
        for (var ty = y0; ty <= y1; ty++)
        {
            for (var tx = x0; tx <= x1; tx++)
            {
                var image = source.GetTile(z, tx, ty);
                if (image == null) continue;
                var nw = Px(Corner(tx, ty));
                var ne = Px(Corner(tx + 1, ty));
                var sw = Px(Corner(tx, ty + 1));
                g.DrawImage(image, new[] { nw, ne, sw }, new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel, attrs);
            }
        }

        g.InterpolationMode = oldMode;
    }

    // graticule

    private static readonly double[] GraticuleSteps = { 0.0005, 0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5, 10, 15, 30, 45 };

    private void DrawGraticule(Graphics g, ControlColors c)
    {
        var view = _vp.VisibleBounds;
        if (view.IsEmpty) return;
        var degreesPerPixel = _vp.MetersPerPixel / 111_320.0;
        var wanted = degreesPerPixel * S(110);
        var step = GraticuleSteps.FirstOrDefault(s => s >= wanted);
        if (step <= 0) step = 45;
        var line = Chrome.Blend(c.Border, _background.IsEmpty ? Chrome.Blend(c.Surface, c.Alt, 0.55) : _background, 0.35);
        using var pen = new Pen(line, 1f) { DashStyle = DashStyle.Dot };
        var oldHint = g.SmoothingMode;
        var labels = new List<(Point, string)>();
        for (var lat = Math.Ceiling(view.MinLatitude / step) * step; lat <= view.MaxLatitude; lat += step)
        {
            if (Math.Abs(lat) > 85) continue;
            var pts = new List<PointF>();
            for (var lon = view.MinLongitude; lon <= view.MaxLongitude + step; lon += Math.Max(step, view.LongitudeSpan / 20)) pts.Add(Px(new GeoPoint(lat, Math.Min(lon, 180))));
            if (pts.Count > 1) g.DrawLines(pen, pts.Select(GeoDraw.Clamp).ToArray());
            var left = Px(new GeoPoint(lat, view.MinLongitude + view.LongitudeSpan * 0.02));
            labels.Add((new Point((int)left.X, (int)left.Y - Font.Height), FormatDegrees(lat, 'N', 'S', step)));
        }

        for (var lon = Math.Ceiling(view.MinLongitude / step) * step; lon <= view.MaxLongitude; lon += step)
        {
            var pts = new List<PointF>();
            for (var lat = Math.Max(-85, view.MinLatitude); lat <= Math.Min(85, view.MaxLatitude) + step; lat += Math.Max(step, view.LatitudeSpan / 20)) pts.Add(Px(new GeoPoint(Math.Min(lat, 85), lon)));
            if (pts.Count > 1) g.DrawLines(pen, pts.Select(GeoDraw.Clamp).ToArray());
            var bottom = Px(new GeoPoint(view.MinLatitude + view.LatitudeSpan * 0.02, lon));
            labels.Add((new Point((int)bottom.X + S(3), (int)bottom.Y - Font.Height * 2), FormatDegrees(lon, 'E', 'W', step)));
        }

        g.SmoothingMode = oldHint;
        if (NorthIsUp)
        {
            var back = _background.IsEmpty ? Chrome.Blend(c.Surface, c.Alt, 0.55) : _background;
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            foreach (var (point, text) in labels.Take(40))
            {
                if (point.X < 2 || point.Y < 2 || point.X > Width - S(70) || point.Y > Height - S(30)) continue;
                var size = TextRenderer.MeasureText(text, Font, Size.Empty, flags);
                TextRenderer.DrawText(g, text, Font, new Rectangle(point, size), c.Muted, back, flags);
            }
        }
    }

    private bool NorthIsUp => Math.Abs(_vp.Rotation) < 0.01;

    private static string FormatDegrees(double value, char positive, char negative, double step)
    {
        var abs = Math.Abs(value);
        var format = step >= 1 ? "0" : step >= 0.1 ? "0.0" : step >= 0.01 ? "0.00" : "0.000";
        return abs.ToString(format, CultureInfo.CurrentCulture) + "°" + (value >= 0 ? positive : negative);
    }

    // surfaces

    private void InvalidateSurfaces()
    {
        foreach (var entry in _surfaceCache.Values) entry.Image.Dispose();
        _surfaceCache.Clear();
    }

    private void DrawSurface(Graphics g, GeoSurfaceLayer layer, ControlColors c)
    {
        if (layer.ShowFill)
        {
            var step = _dragging && _dragMoved ? 4 : 2;
            var key = $"{_vp.Center.Latitude:R}|{_vp.Center.Longitude:R}|{_vp.Zoom:R}|{_vp.Rotation:R}|{Width}x{Height}|{step}|{layer.Grid.GetHashCode()}|{layer.Ramp.GetHashCode()}|{layer.ContourInterval:R}";
            if (!_surfaceCache.TryGetValue(layer, out var cached) || cached.Key != key)
            {
                cached.Image?.Dispose();
                var bmp = RenderSurface(layer, step);
                _surfaceCache[layer] = cached = (bmp, key);
            }

            using var attrs = new ImageAttributes();
            var matrix = new ColorMatrix { Matrix33 = (float)(layer.Opacity * 0.9) };
            attrs.SetColorMatrix(matrix);
            var oldMode = g.InterpolationMode;
            var oldOffset = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(cached.Image, new Rectangle(0, 0, cached.Image.Width * step, cached.Image.Height * step), 0, 0, cached.Image.Width, cached.Image.Height, GraphicsUnit.Pixel, attrs);
            g.InterpolationMode = oldMode;
            g.PixelOffsetMode = oldOffset;
        }

        if (!layer.ShowContours) return;
        var lineColor = layer.ShowFill ? Chrome.Blend(c.Text, c.Surface, 0.35) : c.Text;
        using var minor = new Pen(GeoDraw.FromArgb(lineColor.ToArgb(), layer.Opacity * 0.75), 1f) { LineJoin = LineJoin.Round };
        using var major = new Pen(GeoDraw.FromArgb(lineColor.ToArgb(), layer.Opacity), 2f) { LineJoin = LineJoin.Round };
        var levels = layer.Levels;
        var view = ViewBounds();
        var labelBack = c.Surface;
        var labels = new List<(Point, string)>();
        foreach (var line in layer.Contours)
        {
            if (line.Points.Count < 2) continue;
            var lb = GeoBounds.FromPoints(line.Points);
            if (!lb.Intersects(view)) continue;
            var index = levels.ToList().IndexOf(line.Level);
            var isMajor = layer.MajorEvery > 0 && index >= 0 && index % layer.MajorEvery == 0;
            var pts = Px(line.Points);
            g.DrawLines(isMajor ? major : minor, pts);
            if (layer.LabelContours && (isMajor || layer.MajorEvery <= 0) && pts.Length > 6)
            {
                var mid = pts[pts.Length / 2];
                if (mid.X > S(20) && mid.Y > S(20) && mid.X < Width - S(40) && mid.Y < Height - S(20))
                    labels.Add((new Point((int)mid.X, (int)mid.Y - Font.Height / 2), line.Level.ToString("0.##", CultureInfo.CurrentCulture)));
            }
        }

        foreach (var (point, text) in labels)
        {
            var rect = GeoDraw.LabelRect(text, Font, point, S(2), centerHorizontally: true);
            var test = Rectangle.Inflate(rect, S(6), S(4));
            if (_labelRects.Any(used => used.IntersectsWith(test))) continue;
            _labelRects.Add(GeoDraw.Label(g, text, Font, point, labelBack, c.Text, c.Border, S(2), centerHorizontally: true));
        }
    }

    private Bitmap RenderSurface(GeoSurfaceLayer layer, int step)
    {
        var w = Math.Max(1, (Width + step - 1) / step);
        var h = Math.Max(1, (Height + step - 1) / step);
        var pixels = new int[w * h];
        var levels = layer.Levels.ToArray();
        layer.Grid.TryGetRange(out var min, out var max);
        var edges = new double[levels.Length + 2];
        edges[0] = min;
        for (var i = 0; i < levels.Length; i++) edges[i + 1] = Math.Min(max, Math.Max(min, levels[i]));
        edges[edges.Length - 1] = max;
        var colors = new int[edges.Length - 1];
        for (var i = 0; i < colors.Length; i++) colors[i] = layer.Ramp.ColorAt((edges[i] + edges[i + 1]) / 2);
        var grid = layer.Grid;
        var extent = grid.Extent;
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var p = _vp.FromScreen(x * step + step / 2.0, y * step + step / 2.0);
                if (!extent.Contains(p)) continue;
                var v = grid.Sample(p);
                if (v == null) continue;
                var band = Array.BinarySearch(edges, v.Value);
                band = band >= 0 ? band : ~band - 1;
                pixels[y * w + x] = colors[Math.Clamp(band, 0, colors.Length - 1)];
            }
        }

        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
        finally { bmp.UnlockBits(data); }
        return bmp;
    }

    // heat

    private void DrawHeat(Graphics g, GeoHeatLayer layer)
    {
        if (layer.Points.Count == 0) return;
        const int step = 3;
        var w = Math.Max(1, (Width + step - 1) / step);
        var h = Math.Max(1, (Height + step - 1) / step);
        var buffer = new float[w * h];
        var radius = Math.Max(4, S(layer.RadiusPixels)) / step;
        var maxWeight = layer.Points.Max(p => Math.Abs(p.Weight));
        if (maxWeight <= 0) maxWeight = 1;
        var drawn = 0;
        foreach (var (location, weight) in layer.Points)
        {
            if (drawn++ > 6000) break;
            var p = Px(location);
            int cx = (int)(p.X / step), cy = (int)(p.Y / step);
            if (cx < -radius || cy < -radius || cx > w + radius || cy > h + radius) continue;
            var wt = (float)(Math.Abs(weight) / maxWeight);
            for (var y = Math.Max(0, cy - radius); y <= Math.Min(h - 1, cy + radius); y++)
            {
                for (var x = Math.Max(0, cx - radius); x <= Math.Min(w - 1, cx + radius); x++)
                {
                    var d2 = ((x - cx) * (x - cx) + (y - cy) * (y - cy)) / (float)(radius * radius);
                    if (d2 >= 1) continue;
                    var k = 1 - d2;
                    buffer[y * w + x] += wt * k * k;
                }
            }
        }

        var peak = buffer.Max();
        if (peak <= 0) return;
        var cap = Math.Max(peak * 0.85f, 1f);
        var pixels = new int[w * h];
        for (var i = 0; i < pixels.Length; i++)
        {
            var t = Math.Min(1f, buffer[i] / cap);
            if (t < 0.04f) continue;
            var color = Color.FromArgb(layer.Ramp.ColorAt(layer.Ramp.Minimum + (layer.Ramp.Maximum - layer.Ramp.Minimum) * t));
            var alpha = (int)(Math.Min(1f, t * 1.6f) * 200 * layer.Opacity);
            pixels[i] = Color.FromArgb(alpha, color).ToArgb();
        }

        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
        finally { bmp.UnlockBits(data); }
        var oldMode = g.InterpolationMode;
        var oldOffset = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(bmp, new Rectangle(0, 0, w * step, h * step), 0, 0, w, h, GraphicsUnit.Pixel);
        g.InterpolationMode = oldMode;
        g.PixelOffsetMode = oldOffset;
    }

    // vector

    private void DrawVector(Graphics g, GeoVectorLayer layer, ControlColors c)
    {
        var view = ViewBounds();
        var opacity = layer.Opacity;
        var pointItems = new List<(GeoFeature Feature, PointF Position, GeoSymbol Symbol)>();
        foreach (var feature in layer.Features)
        {
            var geo = feature.Geometry;
            var b = geo.Bounds;
            if (b.IsEmpty || !b.Intersects(view)) continue;
            var symbol = layer.Renderer.GetSymbol(feature);
            if (geo.IsPolygon)
            {
                foreach (var poly in geo.Polygons)
                {
                    using var path = new GraphicsPath(FillMode.Alternate);
                    foreach (var ring in poly)
                    {
                        if (ring.Count < 3) continue;
                        path.AddPolygon(Px(ring));
                    }

                    if (symbol.FillArgb != 0)
                    {
                        using var brush = new SolidBrush(GeoDraw.FromArgb(symbol.FillArgb, 0.42 * opacity));
                        g.FillPath(brush, path);
                    }

                    using var pen = new Pen(GeoDraw.FromArgb(symbol.FillArgb != 0 ? symbol.FillArgb : symbol.StrokeArgb, opacity), Math.Max(1f, symbol.StrokeWidth)) { LineJoin = LineJoin.Round };
                    g.DrawPath(pen, path);
                }
            }

            if (geo.IsLine)
            {
                using var pen = new Pen(GeoDraw.FromArgb(symbol.FillArgb, opacity), Math.Max(1f, symbol.StrokeWidth * 1.4f)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
                foreach (var line in geo.Lines)
                {
                    if (line.Count > 1) g.DrawLines(pen, Px(line));
                }
            }

            if (geo.IsPoint)
            {
                foreach (var p in geo.Points)
                {
                    var pos = Px(p);
                    if (pos.X < -20 || pos.Y < -20 || pos.X > Width + 20 || pos.Y > Height + 20) continue;
                    pointItems.Add((feature, pos, symbol));
                }
            }
            else if (layer.LabelField.Length > 0 && (geo.IsPolygon || geo.IsLine))
            {
                var label = feature.GetText(layer.LabelField);
                if (label.Length > 0)
                {
                    var p = Px(geo.Centroid);
                    if (p.X > 0 && p.Y > 0 && p.X < Width && p.Y < Height) TryLabel(g, label, new Point((int)p.X, (int)p.Y), c, true);
                }
            }
        }

        if (pointItems.Count == 0) return;
        var clustered = layer.ClusterPoints && pointItems.Count > 1;
        var singles = pointItems;
        if (clustered)
        {
            var clusters = GeoClusterer.Cluster(pointItems.Select(p => ((double)p.Position.X, (double)p.Position.Y)).ToList(), S(layer.ClusterRadius));
            singles = new List<(GeoFeature, PointF, GeoSymbol)>();
            foreach (var cluster in clusters)
            {
                if (cluster.Indices.Count == 1) { singles.Add(pointItems[cluster.Indices[0]]); continue; }
                DrawCluster(g, layer, cluster, c);
            }
        }

        foreach (var (feature, pos, symbol) in singles)
        {
            var size = S(symbol.Size);
            var fill = GeoDraw.FromArgb(symbol.FillArgb, opacity);
            var stroke = GeoDraw.FromArgb(symbol.StrokeArgb, opacity);
            GeoDraw.Marker(g, symbol.Shape, pos, size, fill, stroke, Math.Max(1f, symbol.StrokeWidth));
            var hit = new Rectangle((int)pos.X - size, (int)pos.Y - size, size * 2, size * 2);
            _hitPoints.Add((hit, layer, feature));
            if (layer.LabelField.Length > 0)
            {
                var text = feature.GetText(layer.LabelField);
                if (text.Length > 0) TryLabel(g, text, new Point((int)pos.X + size / 2 + S(4), (int)pos.Y - Font.Height / 2), c, false);
            }
        }
    }

    private void DrawCluster(Graphics g, GeoVectorLayer layer, GeoCluster cluster, ControlColors c)
    {
        var radius = S(11 + Math.Min(10, (int)Math.Log(cluster.Indices.Count + 1, 2) * 2));
        var center = new PointF((float)cluster.X, (float)cluster.Y);
        using (var halo = new SolidBrush(Color.FromArgb(70, c.Primary))) g.FillEllipse(halo, center.X - radius - S(4), center.Y - radius - S(4), (radius + S(4)) * 2, (radius + S(4)) * 2);
        using (var fill = new SolidBrush(c.Primary)) g.FillEllipse(fill, center.X - radius, center.Y - radius, radius * 2, radius * 2);
        using (var pen = new Pen(c.PrimaryText, 1.5f)) g.DrawEllipse(pen, center.X - radius, center.Y - radius, radius * 2, radius * 2);
        var rect = new Rectangle((int)center.X - radius, (int)center.Y - radius, radius * 2, radius * 2);
        TextRenderer.DrawText(g, cluster.Indices.Count.ToString(CultureInfo.CurrentCulture), BoldFont, rect, c.PrimaryText, c.Primary, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        _hitClusters.Add((rect, cluster, layer));
    }

    private void TryLabel(Graphics g, string text, Point anchor, ControlColors c, bool centered)
    {
        var size = TextRenderer.MeasureText(text, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        var pad = S(3);
        var rect = new Rectangle(centered ? anchor.X - size.Width / 2 - pad : anchor.X, centered ? anchor.Y - size.Height / 2 : anchor.Y, size.Width + pad * 2, size.Height + pad);
        var test = Rectangle.Inflate(rect, 2, 1);
        foreach (var used in _labelRects) if (used.IntersectsWith(test)) return;
        if (rect.Right > Width || rect.Bottom > Height || rect.Left < 0 || rect.Top < 0) return;
        _labelRects.Add(GeoDraw.Label(g, text, Font, new Point(rect.X, rect.Y), c.Surface, c.Text, c.Border, pad));
    }

    // selection overlay

    private void DrawSelection(Graphics g, ControlColors c)
    {
        DrawHighlight(g, c, _hoverFeature, 1.5f, 90);
        DrawHighlight(g, c, _selectedFeature, 3f, 255);
    }

    private void DrawHighlight(Graphics g, ControlColors c, GeoFeature? feature, float width, int alpha)
    {
        if (feature == null) return;
        var geo = feature.Geometry;
        using var pen = new Pen(Color.FromArgb(alpha, c.Primary), width) { LineJoin = LineJoin.Round };
        foreach (var line in geo.Lines) if (line.Count > 1) g.DrawLines(pen, Px(line));
        foreach (var poly in geo.Polygons) foreach (var ring in poly) if (ring.Count > 2) g.DrawPolygon(pen, Px(ring));
        foreach (var p in geo.Points)
        {
            var pos = Px(p);
            var r = S(10) + width;
            g.DrawEllipse(pen, pos.X - r, pos.Y - r, r * 2, r * 2);
        }
    }

    // measure

    private void DrawMeasure(Graphics g, ControlColors c)
    {
        if (_tool == GeoTool.Navigate && _measure.Points.Count == 0) return;
        var pts = _measure.Points;
        var accent = c.Warning;
        if (pts.Count > 0)
        {
            var pixels = Px(pts);
            if (_measure.Mode == GeoMeasureMode.Area && pts.Count >= 3)
            {
                using var fill = new SolidBrush(Color.FromArgb(60, accent));
                g.FillPolygon(fill, pixels);
            }

            using var pen = new Pen(accent, 2.5f) { LineJoin = LineJoin.Round, DashStyle = DashStyle.Solid };
            if (pixels.Length > 1) g.DrawLines(pen, pixels);
            if (_measure.Mode == GeoMeasureMode.Area && pixels.Length >= 3)
            {
                using var close = new Pen(Color.FromArgb(150, accent), 1.5f) { DashStyle = DashStyle.Dash };
                g.DrawLine(close, pixels[pixels.Length - 1], pixels[0]);
            }

            if (_hasPointer && _tool != GeoTool.Navigate)
            {
                using var rubber = new Pen(Color.FromArgb(170, accent), 1.5f) { DashStyle = DashStyle.Dash };
                g.DrawLine(rubber, pixels[pixels.Length - 1], Px(_pointer));
            }

            foreach (var p in pixels)
            {
                using var dot = new SolidBrush(c.Surface);
                using var ring = new Pen(accent, 2f);
                g.FillEllipse(dot, p.X - S(4), p.Y - S(4), S(8), S(8));
                g.DrawEllipse(ring, p.X - S(4), p.Y - S(4), S(8), S(8));
            }

            if (_measure.Mode == GeoMeasureMode.Distance && pts.Count > 1)
            {
                double walked = 0;
                for (var i = 1; i < pts.Count; i++)
                {
                    walked += Geodesy.Distance(pts[i - 1], pts[i]);
                    var mid = Px(Geodesy.Midpoint(pts[i - 1], pts[i]));
                    GeoDraw.Label(g, GeoUnits.FormatLength(Geodesy.Distance(pts[i - 1], pts[i]), _units), Font, new Point((int)mid.X, (int)mid.Y - Font.Height - S(4)), c.Surface, c.Text, accent, S(3), true);
                }
            }
        }

        var summary = _measure.Summary;
        GeoDraw.Label(g, summary, BoldFont, new Point(S(10), Height - BoldFont.Height - S(14)), c.Surface, c.Text, accent, S(5));
    }

    // overlay

    private void DrawNavigation(Graphics g, ControlColors c)
    {
        if (!_showNavigation) return;
        var buttons = NavButtons();
        for (var i = 0; i < buttons.Length; i++)
        {
            var r = buttons[i];
            var hot = i == _hoverButton;
            Chrome.FillRounded(g, r, hot ? Chrome.Blend(c.Surface, c.Primary, 0.18) : c.Surface, Math.Max(2, Chrome.Radius));
            Chrome.DrawRoundedBorder(g, r, hot ? c.Primary : c.Border, Math.Max(2, Chrome.Radius));
            using var pen = new Pen(c.Text, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var cx = r.X + r.Width / 2f;
            var cy = r.Y + r.Height / 2f;
            var a = r.Width * 0.22f;
            if (i == 0)
            {
                g.DrawLine(pen, cx - a, cy, cx + a, cy);
                g.DrawLine(pen, cx, cy - a, cx, cy + a);
            }
            else if (i == 1)
            {
                g.DrawLine(pen, cx - a, cy, cx + a, cy);
            }
            else
            {
                var k = a * 0.55f;
                foreach (var (sx, sy) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                {
                    g.DrawLine(pen, cx + sx * a, cy + sy * a, cx + sx * (a - k), cy + sy * a);
                    g.DrawLine(pen, cx + sx * a, cy + sy * a, cx + sx * a, cy + sy * (a - k));
                }
            }
        }
    }

    private void DrawPopup(Graphics g, ControlColors c)
    {
        if (!_showIdentify || _selectedFeature == null) return;
        var rows = GeoFeatureInfo.Describe(_selectedFeature, _units, _format).Take(8).ToList();
        var anchor = Px(_selectedFeature.Geometry.Centroid);
        if (anchor.X < -10 || anchor.Y < -10 || anchor.X > Width + 10 || anchor.Y > Height + 10) return;
        var pad = S(8);
        var title = _selectedFeature.Name;
        var titleWidth = TextRenderer.MeasureText(title, BoldFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
        var keyWidth = rows.Count == 0 ? 0 : rows.Max(r => TextRenderer.MeasureText(r.Name, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width);
        var valueWidth = rows.Count == 0 ? 0 : rows.Max(r => TextRenderer.MeasureText(r.Value, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width);
        var width = Math.Min(S(320), Math.Max(titleWidth, keyWidth + S(12) + valueWidth) + pad * 2);
        var lineH = Font.Height + S(2);
        var height = pad * 2 + BoldFont.Height + S(4) + rows.Count * lineH;
        var x = (int)anchor.X - width / 2;
        var y = (int)anchor.Y - height - S(16);
        var below = false;
        if (y < S(6)) { y = (int)anchor.Y + S(16); below = true; }
        x = Math.Clamp(x, S(6), Math.Max(S(6), Width - width - S(6)));
        y = Math.Clamp(y, S(6), Math.Max(S(6), Height - height - S(6)));
        var rect = new Rectangle(x, y, width, height);
        _popupBounds = rect;
        Chrome.DrawElevation(g, rect, Chrome.RadiusLarge, 2);
        Chrome.FillRounded(g, rect, c.Surface, Chrome.RadiusLarge);
        Chrome.DrawRoundedBorder(g, rect, c.Border, Chrome.RadiusLarge);
        var tipX = Math.Clamp((int)anchor.X, rect.Left + S(12), rect.Right - S(12));
        var tip = below
            ? new[] { new Point(tipX - S(6), rect.Top), new Point(tipX + S(6), rect.Top), new Point(tipX, rect.Top - S(8)) }
            : new[] { new Point(tipX - S(6), rect.Bottom - 1), new Point(tipX + S(6), rect.Bottom - 1), new Point(tipX, rect.Bottom + S(8)) };
        using (var brush = new SolidBrush(c.Surface)) g.FillPolygon(brush, tip);
        using (var pen = new Pen(c.Border)) { g.DrawLine(pen, tip[0], tip[2]); g.DrawLine(pen, tip[1], tip[2]); }
        Chrome.DrawText(g, title, BoldFont, new Rectangle(rect.X + pad, rect.Y + pad, rect.Width - pad * 2, BoldFont.Height), c.Text, back: c.Surface);
        var yy = rect.Y + pad + BoldFont.Height + S(4);
        foreach (var (name, value) in rows)
        {
            Chrome.DrawText(g, name, Font, new Rectangle(rect.X + pad, yy, keyWidth, lineH), c.Muted, back: c.Surface);
            Chrome.DrawText(g, value, Font, new Rectangle(rect.X + pad + keyWidth + S(12), yy, Math.Max(10, rect.Width - pad * 2 - keyWidth - S(12)), lineH), c.Text, back: c.Surface);
            yy += lineH;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _map.Changed -= OnMapChanged;
            InvalidateSurfaces();
            _tip.Dispose();
        }

        base.Dispose(disposing);
    }
}
