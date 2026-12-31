using System.Drawing.Drawing2D;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

/// <summary>Supplies background map tiles in the common 256 pixel web tile scheme (zoom, column, row; row 0 at the north).</summary>
public interface IGeoTileSource
{
    /// <summary>Highest zoom level that has tiles.</summary>
    int MaxZoom { get; }

    /// <summary>The tile image, or null when it is not available. The caller does not dispose the image.</summary>
    Image? GetTile(int zoom, int column, int row);
}

/// <summary>Reads tiles from a folder laid out as <c>{zoom}/{column}/{row}.png</c>, for offline basemaps.</summary>
public sealed class GeoFolderTileSource : IGeoTileSource, IDisposable
{
    private readonly string _root;
    private readonly string _extension;
    private readonly int _capacity;
    private readonly Dictionary<(int, int, int), Image?> _cache = new();
    private readonly Queue<(int, int, int)> _order = new();

    public GeoFolderTileSource(string rootFolder, string extension = ".png", int maxZoom = 18, int cacheSize = 256)
    {
        _root = rootFolder;
        _extension = extension.StartsWith(".", StringComparison.Ordinal) ? extension : "." + extension;
        MaxZoom = maxZoom;
        _capacity = Math.Max(16, cacheSize);
    }

    public int MaxZoom { get; }

    public Image? GetTile(int zoom, int column, int row)
    {
        var key = (zoom, column, row);
        if (_cache.TryGetValue(key, out var cached)) return cached;
        Image? image = null;
        var path = Path.Combine(_root, zoom.ToString(CultureInfo.InvariantCulture), column.ToString(CultureInfo.InvariantCulture), row.ToString(CultureInfo.InvariantCulture) + _extension);
        if (File.Exists(path))
        {
            try
            {
                using var stream = File.OpenRead(path);
                using var temp = Image.FromStream(stream);
                image = new Bitmap(temp);
            }
            catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException or IOException or UnauthorizedAccessException)
            {
                image = null;
            }
        }

        _cache[key] = image;
        _order.Enqueue(key);
        while (_order.Count > _capacity)
        {
            var old = _order.Dequeue();
            if (_cache.TryGetValue(old, out var img)) img?.Dispose();
            _cache.Remove(old);
        }

        return image;
    }

    public void Dispose()
    {
        foreach (var img in _cache.Values) img?.Dispose();
        _cache.Clear();
        _order.Clear();
    }
}

public sealed class GeoPointEventArgs : EventArgs
{
    public GeoPointEventArgs(GeoPoint location) { Location = location; }
    public GeoPoint Location { get; }
}

public sealed class GeoFeatureEventArgs : EventArgs
{
    public GeoFeatureEventArgs(GeoVectorLayer? layer, GeoFeature? feature) { Layer = layer; Feature = feature; }
    public GeoVectorLayer? Layer { get; }
    public GeoFeature? Feature { get; }
}

/// <summary>Turns a feature into display rows, shared by the identify popup, the feature table and the info panels.</summary>
public static class GeoFeatureInfo
{
    public static IReadOnlyList<(string Name, string Value)> Describe(GeoFeature feature, GeoUnitSystem units = GeoUnitSystem.Metric, GeoCoordinateFormat format = GeoCoordinateFormat.DecimalDegrees)
    {
        var rows = new List<(string, string)>();
        foreach (var kv in feature.Attributes)
        {
            if (kv.Value == null || kv.Key.Equals("id", StringComparison.OrdinalIgnoreCase) || kv.Key.Equals("name", StringComparison.OrdinalIgnoreCase) || kv.Key.Equals("title", StringComparison.OrdinalIgnoreCase)) continue;
            var text = kv.Value is double d ? d.ToString("0.###", CultureInfo.CurrentCulture) : Convert.ToString(kv.Value, CultureInfo.CurrentCulture) ?? string.Empty;
            rows.Add((kv.Key, text));
        }

        var g = feature.Geometry;
        if (g.IsPoint && g.Points.Count == 1) rows.Add(("Location", GeoCoordinates.Format(g.Points[0], format)));
        if (g.IsLine) rows.Add(("Length", GeoUnits.FormatLength(g.Length, units)));
        if (g.IsPolygon)
        {
            rows.Add(("Area", GeoUnits.FormatArea(g.Area, units)));
            rows.Add(("Perimeter", GeoUnits.FormatLength(g.Length, units)));
        }

        return rows;
    }
}

internal static class GeoDraw
{
    public static Color FromArgb(int argb, double opacity = 1)
    {
        var c = Color.FromArgb(argb);
        return opacity >= 0.999 ? c : Color.FromArgb(Math.Clamp((int)Math.Round(c.A * opacity), 0, 255), c);
    }

    public static PointF Clamp(PointF p) => new(Math.Clamp(p.X, -50000f, 50000f), Math.Clamp(p.Y, -50000f, 50000f));

    public static void Marker(Graphics g, GeoShape shape, PointF center, float size, Color fill, Color stroke, float strokeWidth)
    {
        var r = size / 2;
        using var brush = new SolidBrush(fill);
        using var pen = new Pen(stroke, strokeWidth) { LineJoin = LineJoin.Round };
        switch (shape)
        {
            case GeoShape.Square:
                g.FillRectangle(brush, center.X - r, center.Y - r, size, size);
                g.DrawRectangle(pen, center.X - r, center.Y - r, size, size);
                break;
            case GeoShape.Diamond:
            {
                var pts = new[] { new PointF(center.X, center.Y - r * 1.2f), new PointF(center.X + r * 1.2f, center.Y), new PointF(center.X, center.Y + r * 1.2f), new PointF(center.X - r * 1.2f, center.Y) };
                g.FillPolygon(brush, pts);
                g.DrawPolygon(pen, pts);
                break;
            }

            case GeoShape.Triangle:
            {
                var pts = new[] { new PointF(center.X, center.Y - r * 1.15f), new PointF(center.X + r * 1.1f, center.Y + r * 0.9f), new PointF(center.X - r * 1.1f, center.Y + r * 0.9f) };
                g.FillPolygon(brush, pts);
                g.DrawPolygon(pen, pts);
                break;
            }

            case GeoShape.Cross:
            {
                using var thick = new Pen(fill, Math.Max(2.5f, size / 3.2f)) { StartCap = LineCap.Flat, EndCap = LineCap.Flat };
                g.DrawLine(thick, center.X - r, center.Y, center.X + r, center.Y);
                g.DrawLine(thick, center.X, center.Y - r, center.X, center.Y + r);
                break;
            }

            default:
                g.FillEllipse(brush, center.X - r, center.Y - r, size, size);
                g.DrawEllipse(pen, center.X - r, center.Y - r, size, size);
                break;
        }
    }

    public static Rectangle LabelRect(string text, Font font, Point anchor, int pad, bool centerHorizontally = false)
    {
        var size = TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        return new Rectangle(centerHorizontally ? anchor.X - size.Width / 2 - pad : anchor.X, anchor.Y, size.Width + pad * 2, size.Height + pad);
    }

    /// <summary>Opaque plate with text; plates keep text crisp on top of busy map content.</summary>
    public static Rectangle Label(Graphics g, string text, Font font, Point anchor, Color back, Color fore, Color border, int pad, bool centerHorizontally = false)
    {
        var rect = LabelRect(text, font, anchor, pad, centerHorizontally);
        using (var path = Chrome.RoundedRect(rect, Math.Max(2, pad)))
        using (var brush = new SolidBrush(back))
        using (var pen = new Pen(border))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        TextRenderer.DrawText(g, text, font, rect, fore, back, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        return rect;
    }
}
