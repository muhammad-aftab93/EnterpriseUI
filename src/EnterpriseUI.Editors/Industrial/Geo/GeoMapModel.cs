using System.Globalization;

namespace EnterpriseUI.Editors.Industrial;

/// <summary>Visible part of a map: centre, zoom (web map convention, 256 pixels per world at zoom 0), rotation and size in pixels.</summary>
public sealed class GeoViewport
{
    public const double TileSize = 256;
    public const double MinZoom = 0;
    public const double MaxZoom = 22;

    private GeoPoint _center = new(0, 0);
    private double _zoom = 2;
    private double _rotation;

    public GeoPoint Center
    {
        get => _center;
        set => _center = new GeoPoint(Math.Clamp(value.Latitude, -GeoProjection.MaxMercatorLatitude, GeoProjection.MaxMercatorLatitude), NormalizeLongitude(value.Longitude));
    }

    public double Zoom { get => _zoom; set => _zoom = Math.Clamp(value, MinZoom, MaxZoom); }

    /// <summary>Bearing in degrees that points to the top of the screen (0 keeps north up).</summary>
    public double Rotation { get => _rotation; set => _rotation = ((value % 360) + 360) % 360; }

    public double Width { get; set; } = 800;
    public double Height { get; set; } = 600;

    public double WorldSize => TileSize * Math.Pow(2, _zoom);

    private static double NormalizeLongitude(double lon) => ((lon + 540) % 360) - 180;

    private (double X, double Y) World(GeoPoint p)
    {
        var size = WorldSize;
        var lat = Math.Clamp(p.Latitude, -GeoProjection.MaxMercatorLatitude, GeoProjection.MaxMercatorLatitude) * Math.PI / 180;
        return ((p.Longitude + 180) / 360 * size, (0.5 - Math.Log(Math.Tan(Math.PI / 4 + lat / 2)) / (2 * Math.PI)) * size);
    }

    private GeoPoint FromWorld(double x, double y)
    {
        var size = WorldSize;
        var lon = x / size * 360 - 180;
        var n = Math.PI * (1 - 2 * y / size);
        return new GeoPoint(Math.Atan(Math.Sinh(n)) * 180 / Math.PI, lon);
    }

    /// <summary>Screen position of a coordinate.</summary>
    public (double X, double Y) ToScreen(GeoPoint p)
    {
        var (cx, cy) = World(_center);
        var (px, py) = World(p);
        var size = WorldSize;
        var dx = px - cx;
        if (dx > size / 2) dx -= size;
        else if (dx < -size / 2) dx += size;
        var dy = py - cy;
        var a = -_rotation * Math.PI / 180;
        var rx = dx * Math.Cos(a) - dy * Math.Sin(a);
        var ry = dx * Math.Sin(a) + dy * Math.Cos(a);
        return (Width / 2 + rx, Height / 2 + ry);
    }

    public GeoPoint FromScreen(double x, double y)
    {
        var rx = x - Width / 2;
        var ry = y - Height / 2;
        var a = _rotation * Math.PI / 180;
        var dx = rx * Math.Cos(a) - ry * Math.Sin(a);
        var dy = rx * Math.Sin(a) + ry * Math.Cos(a);
        var (cx, cy) = World(_center);
        var world = FromWorld(cx + dx, Math.Clamp(cy + dy, 0, WorldSize));
        return new GeoPoint(Math.Clamp(world.Latitude, -90, 90), NormalizeLongitude(world.Longitude));
    }

    public void PanByPixels(double dx, double dy)
    {
        var (x, y) = ToScreen(_center);
        Center = FromScreen(x - dx, y - dy);
    }

    /// <summary>Changes the zoom while keeping the coordinate under <paramref name="anchorX"/>,<paramref name="anchorY"/> fixed.</summary>
    public void ZoomAt(double delta, double anchorX, double anchorY)
    {
        var anchor = FromScreen(anchorX, anchorY);
        Zoom += delta;
        var (sx, sy) = ToScreen(anchor);
        PanByPixels(anchorX - sx, anchorY - sy);
    }

    /// <summary>Ground distance in metres covered by one pixel at the centre.</summary>
    public double MetersPerPixel => 2 * Math.PI * GeoProjection.WebMercatorRadius * Math.Cos(_center.Latitude * Math.PI / 180) / WorldSize;

    public double MetersPerPixelAt(double latitude) => 2 * Math.PI * GeoProjection.WebMercatorRadius * Math.Cos(latitude * Math.PI / 180) / WorldSize;

    /// <summary>Map scale denominator (1:n) for a screen with the given resolution.</summary>
    public double ScaleDenominator(double dpi = 96) => MetersPerPixel * dpi / 0.0254;

    public GeoBounds VisibleBounds
    {
        get
        {
            var bounds = GeoBounds.Empty;
            foreach (var (x, y) in new[] { (0.0, 0.0), (Width, 0.0), (Width, Height), (0.0, Height) }) bounds = bounds.Union(FromScreen(x, y));
            return bounds;
        }
    }

    /// <summary>Chooses centre and zoom so the rectangle fills the view with the given margin in pixels.</summary>
    public void Fit(GeoBounds bounds, double paddingPixels = 24)
    {
        if (bounds.IsEmpty) return;
        Center = bounds.Center;
        var availW = Math.Max(16, Width - 2 * paddingPixels);
        var availH = Math.Max(16, Height - 2 * paddingPixels);
        var saved = _zoom;
        _zoom = 0;
        var (x1, y1) = World(new GeoPoint(bounds.MinLatitude, bounds.MinLongitude));
        var (x2, y2) = World(new GeoPoint(bounds.MaxLatitude, bounds.MaxLongitude));
        var w = Math.Abs(x2 - x1);
        var h = Math.Abs(y2 - y1);
        _zoom = saved;
        if (w < 1e-9 && h < 1e-9) { Zoom = 14; return; }
        var zx = w < 1e-9 ? MaxZoom : Math.Log(availW / w, 2);
        var zy = h < 1e-9 ? MaxZoom : Math.Log(availH / h, 2);
        Zoom = Math.Min(zx, zy);
    }

    public GeoViewport Clone() => new() { _center = _center, _zoom = _zoom, _rotation = _rotation, Width = Width, Height = Height };
}

public enum GeoShape { Circle, Square, Diamond, Triangle, Cross }

/// <summary>How one feature is drawn. Colours are ARGB integers; a zero fill means "no fill".</summary>
public sealed record GeoSymbol(int FillArgb, int StrokeArgb, float StrokeWidth = 1.5f, float Size = 9f, GeoShape Shape = GeoShape.Circle)
{
    public static GeoSymbol Default { get; } = new(unchecked((int)0xFF2B7BEA), unchecked((int)0xFFFFFFFF), 1.5f, 9f);
}

public sealed record GeoLegendEntry(string Label, GeoSymbol Symbol);

/// <summary>Chooses the symbol of each feature in a layer and describes it for the legend.</summary>
public abstract class GeoRenderer
{
    public abstract GeoSymbol GetSymbol(GeoFeature feature);
    public abstract IReadOnlyList<GeoLegendEntry> LegendEntries { get; }
}

public sealed class GeoSimpleRenderer : GeoRenderer
{
    public GeoSimpleRenderer(GeoSymbol? symbol = null, string label = "") { Symbol = symbol ?? GeoSymbol.Default; Label = label; }

    public GeoSymbol Symbol { get; }
    public string Label { get; }
    public override GeoSymbol GetSymbol(GeoFeature feature) => Symbol;
    public override IReadOnlyList<GeoLegendEntry> LegendEntries => new[] { new GeoLegendEntry(Label, Symbol) };
}

/// <summary>One symbol per distinct attribute value.</summary>
public sealed class GeoUniqueValueRenderer : GeoRenderer
{
    private readonly List<(string Value, string Label, GeoSymbol Symbol)> _classes = new();

    public GeoUniqueValueRenderer(string field, GeoSymbol? defaultSymbol = null) { Field = field; DefaultSymbol = defaultSymbol ?? GeoSymbol.Default; }

    public string Field { get; }
    public GeoSymbol DefaultSymbol { get; }

    public GeoUniqueValueRenderer Add(string value, GeoSymbol symbol, string? label = null)
    {
        _classes.Add((value, label ?? value, symbol));
        return this;
    }

    public override GeoSymbol GetSymbol(GeoFeature feature)
    {
        var text = feature.GetText(Field);
        foreach (var c in _classes) if (string.Equals(c.Value, text, StringComparison.OrdinalIgnoreCase)) return c.Symbol;
        return DefaultSymbol;
    }

    public override IReadOnlyList<GeoLegendEntry> LegendEntries => _classes.Select(c => new GeoLegendEntry(c.Label, c.Symbol)).ToList();
}

/// <summary>Colours features by class breaks of a numeric attribute.</summary>
public sealed class GeoGraduatedRenderer : GeoRenderer
{
    private readonly GeoSymbol _template;
    private readonly int[] _colors;

    public GeoGraduatedRenderer(string field, IReadOnlyList<double> breaks, ThermalPalette ramp, GeoSymbol? template = null, string unit = "")
    {
        if (breaks.Count < 2) throw new ArgumentException("At least two breaks are required.", nameof(breaks));
        Field = field;
        Breaks = breaks;
        Unit = unit;
        _template = template ?? GeoSymbol.Default;
        _colors = new int[breaks.Count - 1];
        for (var i = 0; i < _colors.Length; i++)
        {
            var t = _colors.Length == 1 ? 0.5 : (double)i / (_colors.Length - 1);
            _colors[i] = ramp.ColorAt(ramp.Minimum + (ramp.Maximum - ramp.Minimum) * t);
        }
    }

    public string Field { get; }
    public IReadOnlyList<double> Breaks { get; }
    public string Unit { get; }
    public GeoSymbol MissingSymbol { get; set; } = new(unchecked((int)0xFFB0B0B0), unchecked((int)0xFFFFFFFF));

    public override GeoSymbol GetSymbol(GeoFeature feature)
    {
        if (!feature.TryGetNumber(Field, out var value)) return MissingSymbol;
        return _template with { FillArgb = _colors[GeoClassifier.ClassOf(value, Breaks)] };
    }

    public override IReadOnlyList<GeoLegendEntry> LegendEntries
    {
        get
        {
            var list = new List<GeoLegendEntry>();
            var suffix = string.IsNullOrEmpty(Unit) ? "" : " " + Unit;
            for (var i = 0; i < _colors.Length; i++)
            {
                var label = Breaks[i].ToString("0.##", CultureInfo.CurrentCulture) + " – " + Breaks[i + 1].ToString("0.##", CultureInfo.CurrentCulture) + suffix;
                list.Add(new GeoLegendEntry(label, _template with { FillArgb = _colors[i] }));
            }

            return list;
        }
    }
}

/// <summary>A drawable, switchable collection of map content.</summary>
public abstract class GeoLayer
{
    private bool _visible = true;
    private double _opacity = 1;

    public event EventHandler? Changed;

    public string Name { get; set; } = "Layer";
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string Description { get; set; } = string.Empty;

    public bool IsVisible { get => _visible; set { if (_visible == value) return; _visible = value; OnChanged(); } }
    public double Opacity { get => _opacity; set { var v = Math.Clamp(value, 0, 1); if (Math.Abs(v - _opacity) < 1e-9) return; _opacity = v; OnChanged(); } }

    /// <summary>The layer is hidden when the view is zoomed out further than this.</summary>
    public double MinZoom { get; set; } = GeoViewport.MinZoom;

    public double MaxZoom { get; set; } = GeoViewport.MaxZoom;
    public abstract GeoBounds Extent { get; }
    public abstract IReadOnlyList<GeoLegendEntry> LegendEntries { get; }

    public bool IsVisibleAtZoom(double zoom) => _visible && zoom >= MinZoom && zoom <= MaxZoom;

    public void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>Points, lines and polygons drawn with a renderer, optionally labelled and clustered.</summary>
public sealed class GeoVectorLayer : GeoLayer
{
    private GeoRenderer _renderer = new GeoSimpleRenderer();
    private GeoBounds? _extent;

    public List<GeoFeature> Features { get; } = new();

    public GeoRenderer Renderer { get => _renderer; set { _renderer = value ?? new GeoSimpleRenderer(); OnChanged(); } }

    /// <summary>Attribute drawn next to each feature; empty for no labels.</summary>
    public string LabelField { get; set; } = string.Empty;

    /// <summary>Collapse nearby points into numbered clusters while zoomed out.</summary>
    public bool ClusterPoints { get; set; }

    public double ClusterRadius { get; set; } = 36;
    public bool IsSelectable { get; set; } = true;

    public override GeoBounds Extent
    {
        get
        {
            if (_extent == null)
            {
                var e = GeoBounds.Empty;
                foreach (var f in Features) e = e.Union(f.Geometry.Bounds);
                _extent = e;
            }

            return _extent.Value;
        }
    }

    public override IReadOnlyList<GeoLegendEntry> LegendEntries => _renderer.LegendEntries;

    public GeoFeature Add(GeoFeature feature)
    {
        Features.Add(feature);
        Refresh();
        return feature;
    }

    public void AddRange(IEnumerable<GeoFeature> features)
    {
        Features.AddRange(features);
        Refresh();
    }

    /// <summary>Call after changing <see cref="Features"/> directly.</summary>
    public void Refresh()
    {
        _extent = null;
        OnChanged();
    }
}

/// <summary>A gridded surface such as a structure or thickness map, shown as filled bands and contour lines.</summary>
public sealed class GeoSurfaceLayer : GeoLayer
{
    private GeoGrid _grid;
    private IReadOnlyList<GeoContourLine>? _contours;
    private double _interval;

    public GeoSurfaceLayer(GeoGrid grid)
    {
        _grid = grid;
        grid.TryGetRange(out var min, out var max);
        Ramp = GeoColorRamps.Create(GeoColorRampKind.Spectrum, min, max);
    }

    public GeoGrid Grid { get => _grid; set { _grid = value; _contours = null; OnChanged(); } }
    public ThermalPalette Ramp { get; set; }
    public bool ShowFill { get; set; } = true;
    public bool ShowContours { get; set; } = true;
    public bool LabelContours { get; set; } = true;
    public string Unit { get; set; } = string.Empty;
    public int MajorEvery { get; set; } = 5;

    /// <summary>Distance between contour levels; zero picks a round interval automatically.</summary>
    public double ContourInterval { get => _interval; set { _interval = Math.Max(0, value); _contours = null; OnChanged(); } }

    public override GeoBounds Extent => _grid.Extent;

    public IReadOnlyList<double> Levels
    {
        get
        {
            if (!_grid.TryGetRange(out var min, out var max)) return Array.Empty<double>();
            if (_interval <= 0) return GeoContourGenerator.NiceLevels(min, max, 12);
            var list = new List<double>();
            for (var v = Math.Ceiling(min / _interval) * _interval; v <= max; v += _interval) list.Add(v);
            return list;
        }
    }

    public IReadOnlyList<GeoContourLine> Contours => _contours ??= GeoContourGenerator.Generate(_grid, Levels);

    public override IReadOnlyList<GeoLegendEntry> LegendEntries
    {
        get
        {
            var list = new List<GeoLegendEntry>();
            const int steps = 5;
            for (var i = steps; i >= 0; i--)
            {
                var v = Ramp.Minimum + (Ramp.Maximum - Ramp.Minimum) * i / steps;
                list.Add(new GeoLegendEntry(v.ToString("#,0.#", CultureInfo.CurrentCulture) + (Unit.Length == 0 ? "" : " " + Unit), new GeoSymbol(Ramp.ColorAt(v), unchecked((int)0xFFFFFFFF), 0.5f, 10, GeoShape.Square)));
            }

            return list;
        }
    }
}

/// <summary>Density of weighted points drawn as a smooth heat surface.</summary>
public sealed class GeoHeatLayer : GeoLayer
{
    public List<(GeoPoint Location, double Weight)> Points { get; } = new();
    public double RadiusPixels { get; set; } = 28;
    public ThermalPalette Ramp { get; set; } = GeoColorRamps.Create(GeoColorRampKind.Heat, 0, 1);

    public override GeoBounds Extent => GeoBounds.FromPoints(Points.Select(p => p.Location));

    public override IReadOnlyList<GeoLegendEntry> LegendEntries => new[]
    {
        new GeoLegendEntry("High density", new GeoSymbol(Ramp.ColorAt(1), unchecked((int)0xFFFFFFFF), 0.5f, 10, GeoShape.Square)),
        new GeoLegendEntry("Low density", new GeoSymbol(Ramp.ColorAt(0.2), unchecked((int)0xFFFFFFFF), 0.5f, 10, GeoShape.Square)),
    };
}

public sealed record GeoBookmark(string Name, GeoPoint Center, double Zoom);

/// <summary>The content of a map: ordered layers (the first is drawn at the bottom) and saved views.</summary>
public sealed class GeoMapModel
{
    public event EventHandler? Changed;

    public List<GeoLayer> Layers { get; } = new();
    public List<GeoBookmark> Bookmarks { get; } = new();

    public void AddLayer(GeoLayer layer)
    {
        Layers.Add(layer);
        layer.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool RemoveLayer(GeoLayer layer)
    {
        var removed = Layers.Remove(layer);
        if (removed) Changed?.Invoke(this, EventArgs.Empty);
        return removed;
    }

    /// <summary>Moves a layer by <paramref name="offset"/> positions (positive moves it up the stack).</summary>
    public void MoveLayer(GeoLayer layer, int offset)
    {
        var index = Layers.IndexOf(layer);
        if (index < 0) return;
        var target = Math.Clamp(index + offset, 0, Layers.Count - 1);
        if (target == index) return;
        Layers.RemoveAt(index);
        Layers.Insert(target, layer);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public GeoBounds Extent
    {
        get
        {
            var e = GeoBounds.Empty;
            foreach (var l in Layers) e = e.Union(l.Extent);
            return e;
        }
    }

    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>Selectable features closest to a position, nearest first, within a tolerance in metres.</summary>
    public IReadOnlyList<(GeoVectorLayer Layer, GeoFeature Feature, double Distance)> HitTest(GeoPoint p, double toleranceMeters, double zoom)
    {
        var hits = new List<(GeoVectorLayer, GeoFeature, double)>();
        foreach (var layer in Layers.OfType<GeoVectorLayer>())
        {
            if (!layer.IsVisibleAtZoom(zoom) || !layer.IsSelectable) continue;
            foreach (var f in layer.Features)
            {
                var b = f.Geometry.Bounds;
                if (b.IsEmpty) continue;
                var slack = toleranceMeters / 111_320.0;
                if (p.Latitude < b.MinLatitude - slack || p.Latitude > b.MaxLatitude + slack || p.Longitude < b.MinLongitude - slack * 2 || p.Longitude > b.MaxLongitude + slack * 2) continue;
                var d = f.Geometry.DistanceTo(p);
                if (d <= toleranceMeters) hits.Add((layer, f, d));
            }
        }

        return hits.OrderBy(h => h.Item3).ToList();
    }

    /// <summary>Finds features whose attributes contain the text.</summary>
    public IReadOnlyList<(GeoVectorLayer Layer, GeoFeature Feature)> Search(string text, int maxResults = 50)
    {
        var result = new List<(GeoVectorLayer, GeoFeature)>();
        if (string.IsNullOrWhiteSpace(text)) return result;
        foreach (var layer in Layers.OfType<GeoVectorLayer>())
        {
            foreach (var f in layer.Features)
            {
                if (f.Attributes.Values.Any(v => v != null && Convert.ToString(v, CultureInfo.CurrentCulture)?.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0))
                {
                    result.Add((layer, f));
                    if (result.Count >= maxResults) return result;
                }
            }
        }

        return result;
    }
}

/// <summary>A group of points that are close together at the current zoom.</summary>
public sealed record GeoCluster(IReadOnlyList<int> Indices, double X, double Y);

public static class GeoClusterer
{
    /// <summary>Groups positions that fall into the same square cell; each cluster reports the average position.</summary>
    public static IReadOnlyList<GeoCluster> Cluster(IReadOnlyList<(double X, double Y)> positions, double cellSize)
    {
        cellSize = Math.Max(1, cellSize);
        var cells = new Dictionary<(long, long), List<int>>();
        for (var i = 0; i < positions.Count; i++)
        {
            var key = ((long)Math.Floor(positions[i].X / cellSize), (long)Math.Floor(positions[i].Y / cellSize));
            if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<int>();
            list.Add(i);
        }

        return cells.Values.Select(list => new GeoCluster(list, list.Average(i => positions[i].X), list.Average(i => positions[i].Y))).ToList();
    }
}

public enum GeoMeasureMode { Distance, Area }

/// <summary>Collects vertices while the user measures a distance or an area.</summary>
public sealed class GeoMeasureSession
{
    private readonly List<GeoPoint> _points = new();

    public GeoMeasureMode Mode { get; set; } = GeoMeasureMode.Distance;
    public GeoUnitSystem Units { get; set; } = GeoUnitSystem.Metric;
    public IReadOnlyList<GeoPoint> Points => _points;

    public void Add(GeoPoint p) => _points.Add(p);
    public void Undo() { if (_points.Count > 0) _points.RemoveAt(_points.Count - 1); }
    public void Clear() => _points.Clear();

    public double Length => Geodesy.PathLength(_points);

    public double Perimeter => _points.Count < 3 ? Length : Length + Geodesy.Distance(_points[_points.Count - 1], _points[0]);

    public double Area => _points.Count < 3 ? 0 : Geodesy.RingArea(_points);

    public double? LastBearing => _points.Count < 2 ? null : Geodesy.Bearing(_points[_points.Count - 2], _points[_points.Count - 1]);

    public string Summary
    {
        get
        {
            if (_points.Count == 0) return "Click the map to start measuring.";
            if (Mode == GeoMeasureMode.Distance)
            {
                var text = "Distance " + GeoUnits.FormatLength(Length, Units);
                if (LastBearing is { } b) text += "  ·  bearing " + b.ToString("0.#", CultureInfo.CurrentCulture) + "°";
                return text;
            }

            return _points.Count < 3
                ? "Add at least three points to measure an area."
                : "Area " + GeoUnits.FormatArea(Area, Units) + "  ·  perimeter " + GeoUnits.FormatLength(Perimeter, Units);
        }
    }
}
