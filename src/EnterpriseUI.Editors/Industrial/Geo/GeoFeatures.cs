using System.Globalization;
using System.Text.Json;

namespace EnterpriseUI.Editors.Industrial;

public enum GeoGeometryKind { Point, MultiPoint, LineString, MultiLineString, Polygon, MultiPolygon }

/// <summary>Immutable vector geometry (points, lines or polygons with holes).</summary>
public sealed class GeoGeometry
{
    private static readonly IReadOnlyList<GeoPoint> NoPoints = Array.Empty<GeoPoint>();
    private static readonly IReadOnlyList<IReadOnlyList<GeoPoint>> NoLines = Array.Empty<IReadOnlyList<GeoPoint>>();
    private static readonly IReadOnlyList<IReadOnlyList<IReadOnlyList<GeoPoint>>> NoPolygons = Array.Empty<IReadOnlyList<IReadOnlyList<GeoPoint>>>();
    private GeoBounds? _bounds;

    private GeoGeometry(GeoGeometryKind kind, IReadOnlyList<GeoPoint> points, IReadOnlyList<IReadOnlyList<GeoPoint>> lines, IReadOnlyList<IReadOnlyList<IReadOnlyList<GeoPoint>>> polygons)
    {
        Kind = kind;
        Points = points;
        Lines = lines;
        Polygons = polygons;
    }

    public GeoGeometryKind Kind { get; }

    /// <summary>Vertices of a point or multi-point geometry.</summary>
    public IReadOnlyList<GeoPoint> Points { get; }

    /// <summary>Parts of a line geometry.</summary>
    public IReadOnlyList<IReadOnlyList<GeoPoint>> Lines { get; }

    /// <summary>Polygons, each a list of rings; the first ring is the outline and the rest are holes.</summary>
    public IReadOnlyList<IReadOnlyList<IReadOnlyList<GeoPoint>>> Polygons { get; }

    public static GeoGeometry Point(GeoPoint p) => new(GeoGeometryKind.Point, new[] { p }, NoLines, NoPolygons);
    public static GeoGeometry Point(double latitude, double longitude) => Point(new GeoPoint(latitude, longitude));
    public static GeoGeometry MultiPoint(IEnumerable<GeoPoint> points) => new(GeoGeometryKind.MultiPoint, points.ToArray(), NoLines, NoPolygons);
    public static GeoGeometry Line(IEnumerable<GeoPoint> points) => new(GeoGeometryKind.LineString, NoPoints, new IReadOnlyList<GeoPoint>[] { points.ToArray() }, NoPolygons);
    public static GeoGeometry MultiLine(IEnumerable<IEnumerable<GeoPoint>> lines) => new(GeoGeometryKind.MultiLineString, NoPoints, lines.Select(l => (IReadOnlyList<GeoPoint>)l.ToArray()).ToArray(), NoPolygons);

    /// <summary>A polygon from an outline followed by optional holes.</summary>
    public static GeoGeometry Polygon(IEnumerable<GeoPoint> outline, params IEnumerable<GeoPoint>[] holes)
    {
        var rings = new List<IReadOnlyList<GeoPoint>> { outline.ToArray() };
        rings.AddRange(holes.Select(h => (IReadOnlyList<GeoPoint>)h.ToArray()));
        return new GeoGeometry(GeoGeometryKind.Polygon, NoPoints, NoLines, new IReadOnlyList<IReadOnlyList<GeoPoint>>[] { rings });
    }

    public static GeoGeometry MultiPolygon(IEnumerable<IEnumerable<IEnumerable<GeoPoint>>> polygons) =>
        new(GeoGeometryKind.MultiPolygon, NoPoints, NoLines, polygons.Select(p => (IReadOnlyList<IReadOnlyList<GeoPoint>>)p.Select(r => (IReadOnlyList<GeoPoint>)r.ToArray()).ToArray()).ToArray());

    public bool IsPoint => Kind is GeoGeometryKind.Point or GeoGeometryKind.MultiPoint;
    public bool IsLine => Kind is GeoGeometryKind.LineString or GeoGeometryKind.MultiLineString;
    public bool IsPolygon => Kind is GeoGeometryKind.Polygon or GeoGeometryKind.MultiPolygon;

    public IEnumerable<GeoPoint> AllPoints()
    {
        foreach (var p in Points) yield return p;
        foreach (var line in Lines) foreach (var p in line) yield return p;
        foreach (var poly in Polygons) foreach (var ring in poly) foreach (var p in ring) yield return p;
    }

    public GeoBounds Bounds => _bounds ??= GeoBounds.FromPoints(AllPoints());

    /// <summary>A representative position: the point itself, the middle of a line, or the centre of the largest polygon.</summary>
    public GeoPoint Centroid
    {
        get
        {
            if (Points.Count > 0)
            {
                return new GeoPoint(Points.Average(p => p.Latitude), Points.Average(p => p.Longitude));
            }

            if (Lines.Count > 0)
            {
                var line = Lines.OrderByDescending(l => Geodesy.PathLength(l)).First();
                var half = Geodesy.PathLength(line) / 2;
                double walked = 0;
                for (var i = 1; i < line.Count; i++)
                {
                    var seg = Geodesy.Distance(line[i - 1], line[i]);
                    if (walked + seg >= half && seg > 0) return Geodesy.Interpolate(line[i - 1], line[i], (half - walked) / seg);
                    walked += seg;
                }

                return line.Count > 0 ? line[0] : default;
            }

            if (Polygons.Count > 0)
            {
                var ring = Polygons.OrderByDescending(p => Geodesy.RingArea(p[0])).First()[0];
                double a = 0, cx = 0, cy = 0;
                var n = ring.Count;
                if (n > 1 && ring[0].Equals(ring[n - 1])) n--;
                for (var i = 0; i < n; i++)
                {
                    var p1 = ring[i];
                    var p2 = ring[(i + 1) % n];
                    var cross = p1.Longitude * p2.Latitude - p2.Longitude * p1.Latitude;
                    a += cross;
                    cx += (p1.Longitude + p2.Longitude) * cross;
                    cy += (p1.Latitude + p2.Latitude) * cross;
                }

                if (Math.Abs(a) < 1e-12) return Bounds.Center;
                return new GeoPoint(cy / (3 * a), cx / (3 * a));
            }

            return default;
        }
    }

    /// <summary>Total length of all line parts, or the outline perimeter of polygons, in metres.</summary>
    public double Length
    {
        get
        {
            double total = 0;
            foreach (var l in Lines) total += Geodesy.PathLength(l);
            foreach (var poly in Polygons)
            {
                foreach (var ring in poly)
                {
                    total += Geodesy.PathLength(ring);
                    if (ring.Count > 1 && !ring[0].Equals(ring[ring.Count - 1])) total += Geodesy.Distance(ring[ring.Count - 1], ring[0]);
                }
            }

            return total;
        }
    }

    /// <summary>Total polygon area in square metres (holes subtracted).</summary>
    public double Area
    {
        get
        {
            double total = 0;
            foreach (var poly in Polygons)
            {
                for (var r = 0; r < poly.Count; r++) total += (r == 0 ? 1 : -1) * Geodesy.RingArea(poly[r]);
            }

            return Math.Max(0, total);
        }
    }

    /// <summary>True when the point lies inside any polygon of this geometry (holes excluded).</summary>
    public bool Contains(GeoPoint p)
    {
        foreach (var poly in Polygons)
        {
            if (!GeoGeometryOps.PointInRing(p, poly[0])) continue;
            var inHole = false;
            for (var r = 1; r < poly.Count && !inHole; r++) inHole = GeoGeometryOps.PointInRing(p, poly[r]);
            if (!inHole) return true;
        }

        return false;
    }

    /// <summary>Distance in metres from a position to the geometry; zero inside a polygon.</summary>
    public double DistanceTo(GeoPoint p)
    {
        var best = double.MaxValue;
        foreach (var pt in Points) best = Math.Min(best, Geodesy.Distance(p, pt));
        foreach (var line in Lines) best = Math.Min(best, Geodesy.DistanceToPath(p, line, out _, out _));
        foreach (var poly in Polygons)
        {
            if (Contains(p)) return 0;
            foreach (var ring in poly)
            {
                var closed = ring.Count > 1 && !ring[0].Equals(ring[ring.Count - 1]) ? ring.Concat(new[] { ring[0] }).ToList() : ring;
                best = Math.Min(best, Geodesy.DistanceToPath(p, closed, out _, out _));
            }
        }

        return best;
    }
}

/// <summary>One geographic object with attributes.</summary>
public sealed class GeoFeature
{
    public GeoFeature(GeoGeometry geometry, string? id = null)
    {
        Geometry = geometry;
        Id = id ?? Guid.NewGuid().ToString("N");
    }

    public string Id { get; }
    public GeoGeometry Geometry { get; }
    public IDictionary<string, object?> Attributes { get; } = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Display name: the "name" or "title" attribute when present, else the id.</summary>
    public string Name
    {
        get
        {
            foreach (var key in new[] { "name", "title", "label" })
            {
                if (Attributes.TryGetValue(key, out var v) && v != null && v.ToString() is { Length: > 0 } s) return s;
            }

            return Id;
        }
    }

    public string GetText(string key) => Attributes.TryGetValue(key, out var v) && v != null ? Convert.ToString(v, CultureInfo.CurrentCulture) ?? string.Empty : string.Empty;

    public bool TryGetNumber(string key, out double value)
    {
        value = 0;
        if (!Attributes.TryGetValue(key, out var v) || v == null) return false;
        switch (v)
        {
            case double d: value = d; return true;
            case int i: value = i; return true;
            case long l: value = l; return true;
            case float f: value = f; return true;
            case decimal m: value = (double)m; return true;
            case string s: return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            default: return false;
        }
    }

    public GeoFeature With(string key, object? value)
    {
        Attributes[key] = value;
        return this;
    }
}

/// <summary>Geometry helpers that work in metres or degrees.</summary>
public static class GeoGeometryOps
{
    /// <summary>Even-odd ray casting test against a ring of vertices.</summary>
    public static bool PointInRing(GeoPoint p, IReadOnlyList<GeoPoint> ring)
    {
        var inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            var a = ring[i];
            var b = ring[j];
            if ((a.Latitude > p.Latitude) != (b.Latitude > p.Latitude)
                && p.Longitude < (b.Longitude - a.Longitude) * (p.Latitude - a.Latitude) / (b.Latitude - a.Latitude) + a.Longitude)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    /// <summary>Approximates a circle as a polygon, useful for catchments and exclusion zones.</summary>
    public static GeoGeometry Circle(GeoPoint center, double radiusMeters, int segments = 48)
    {
        segments = Math.Max(8, segments);
        var ring = new List<GeoPoint>(segments + 1);
        for (var i = 0; i < segments; i++) ring.Add(Geodesy.Destination(center, 360.0 * i / segments, radiusMeters));
        ring.Add(ring[0]);
        return GeoGeometry.Polygon(ring);
    }

    /// <summary>Douglas-Peucker simplification with the tolerance in metres.</summary>
    public static IReadOnlyList<GeoPoint> Simplify(IReadOnlyList<GeoPoint> points, double toleranceMeters)
    {
        if (points.Count < 3 || toleranceMeters <= 0) return points;
        var keep = new bool[points.Count];
        keep[0] = keep[points.Count - 1] = true;
        var stack = new Stack<(int, int)>();
        stack.Push((0, points.Count - 1));
        while (stack.Count > 0)
        {
            var (first, last) = stack.Pop();
            var maxDist = 0.0;
            var index = -1;
            var segment = new[] { points[first], points[last] };
            for (var i = first + 1; i < last; i++)
            {
                var d = Geodesy.DistanceToPath(points[i], segment, out _, out _);
                if (d > maxDist) { maxDist = d; index = i; }
            }

            if (index > 0 && maxDist > toleranceMeters)
            {
                keep[index] = true;
                stack.Push((first, index));
                stack.Push((index, last));
            }
        }

        var result = new List<GeoPoint>();
        for (var i = 0; i < points.Count; i++) if (keep[i]) result.Add(points[i]);
        return result;
    }

    /// <summary>Resamples a path at a fixed spacing in metres, always including the final vertex.</summary>
    public static IReadOnlyList<GeoPoint> Resample(IReadOnlyList<GeoPoint> path, double spacingMeters)
    {
        var result = new List<GeoPoint>();
        if (path.Count == 0) return result;
        result.Add(path[0]);
        if (spacingMeters <= 0) { result.AddRange(path.Skip(1)); return result; }
        var next = spacingMeters;
        double walked = 0;
        for (var i = 1; i < path.Count; i++)
        {
            var seg = Geodesy.Distance(path[i - 1], path[i]);
            while (seg > 0 && next <= walked + seg + 1e-9)
            {
                result.Add(Geodesy.Interpolate(path[i - 1], path[i], (next - walked) / seg));
                next += spacingMeters;
            }

            walked += seg;
        }

        if (Geodesy.Distance(result[result.Count - 1], path[path.Count - 1]) > 0.01) result.Add(path[path.Count - 1]);
        return result;
    }
}

/// <summary>Reads and writes GeoJSON (points, lines, polygons and their multi-part forms).</summary>
public static class GeoJson
{
    public static IReadOnlyList<GeoFeature> Parse(string json)
    {
        var result = new List<GeoFeature>();
        using var doc = JsonDocument.Parse(json);
        ReadObject(doc.RootElement, result);
        return result;
    }

    private static void ReadObject(JsonElement el, List<GeoFeature> output)
    {
        if (el.ValueKind != JsonValueKind.Object || !el.TryGetProperty("type", out var typeEl)) return;
        switch (typeEl.GetString())
        {
            case "FeatureCollection":
                if (el.TryGetProperty("features", out var features) && features.ValueKind == JsonValueKind.Array)
                {
                    foreach (var f in features.EnumerateArray()) ReadObject(f, output);
                }

                break;
            case "Feature":
            {
                if (!el.TryGetProperty("geometry", out var g) || g.ValueKind != JsonValueKind.Object) return;
                var geometry = ReadGeometry(g);
                if (geometry == null) return;
                string? id = null;
                if (el.TryGetProperty("id", out var idEl)) id = idEl.ValueKind == JsonValueKind.String ? idEl.GetString() : idEl.GetRawText();
                var feature = new GeoFeature(geometry, id);
                if (el.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object)
                {
                    foreach (var p in props.EnumerateObject()) feature.Attributes[p.Name] = ReadValue(p.Value);
                }

                output.Add(feature);
                break;
            }

            default:
            {
                var geometry = ReadGeometry(el);
                if (geometry != null) output.Add(new GeoFeature(geometry));
                break;
            }
        }
    }

    private static object? ReadValue(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString(),
        JsonValueKind.Number => v.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null => null,
        _ => v.GetRawText(),
    };

    private static GeoPoint ReadPosition(JsonElement e) => new(e[1].GetDouble(), e[0].GetDouble());
    private static List<GeoPoint> ReadLine(JsonElement e) => e.EnumerateArray().Select(ReadPosition).ToList();
    private static List<List<GeoPoint>> ReadRings(JsonElement e) => e.EnumerateArray().Select(ReadLine).ToList();

    private static GeoGeometry? ReadGeometry(JsonElement g)
    {
        if (!g.TryGetProperty("type", out var t) || !g.TryGetProperty("coordinates", out var c)) return null;
        switch (t.GetString())
        {
            case "Point": return GeoGeometry.Point(ReadPosition(c));
            case "MultiPoint": return GeoGeometry.MultiPoint(ReadLine(c));
            case "LineString": return GeoGeometry.Line(ReadLine(c));
            case "MultiLineString": return GeoGeometry.MultiLine(ReadRings(c));
            case "Polygon":
            {
                var rings = ReadRings(c);
                return rings.Count == 0 ? null : GeoGeometry.Polygon(rings[0], rings.Skip(1).ToArray());
            }

            case "MultiPolygon":
                return GeoGeometry.MultiPolygon(c.EnumerateArray().Select(p => (IEnumerable<IEnumerable<GeoPoint>>)ReadRings(p)));
            default: return null;
        }
    }

    public static string ToJson(IEnumerable<GeoFeature> features)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteString("type", "FeatureCollection");
            w.WriteStartArray("features");
            foreach (var f in features)
            {
                w.WriteStartObject();
                w.WriteString("type", "Feature");
                w.WriteString("id", f.Id);
                w.WritePropertyName("geometry");
                WriteGeometry(w, f.Geometry);
                w.WriteStartObject("properties");
                foreach (var kv in f.Attributes)
                {
                    w.WritePropertyName(kv.Key);
                    switch (kv.Value)
                    {
                        case null: w.WriteNullValue(); break;
                        case bool b: w.WriteBooleanValue(b); break;
                        case string s: w.WriteStringValue(s); break;
                        case double d when !double.IsNaN(d) && !double.IsInfinity(d): w.WriteNumberValue(d); break;
                        case int i: w.WriteNumberValue(i); break;
                        case long l: w.WriteNumberValue(l); break;
                        case float fl when !float.IsNaN(fl) && !float.IsInfinity(fl): w.WriteNumberValue(fl); break;
                        case decimal m: w.WriteNumberValue(m); break;
                        default: w.WriteStringValue(Convert.ToString(kv.Value, CultureInfo.InvariantCulture)); break;
                    }
                }

                w.WriteEndObject();
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WritePosition(Utf8JsonWriter w, GeoPoint p)
    {
        w.WriteStartArray();
        w.WriteNumberValue(p.Longitude);
        w.WriteNumberValue(p.Latitude);
        w.WriteEndArray();
    }

    private static void WriteLine(Utf8JsonWriter w, IEnumerable<GeoPoint> pts)
    {
        w.WriteStartArray();
        foreach (var p in pts) WritePosition(w, p);
        w.WriteEndArray();
    }

    private static void WriteGeometry(Utf8JsonWriter w, GeoGeometry g)
    {
        w.WriteStartObject();
        w.WriteString("type", g.Kind.ToString());
        w.WritePropertyName("coordinates");
        switch (g.Kind)
        {
            case GeoGeometryKind.Point: WritePosition(w, g.Points[0]); break;
            case GeoGeometryKind.MultiPoint: WriteLine(w, g.Points); break;
            case GeoGeometryKind.LineString: WriteLine(w, g.Lines[0]); break;
            case GeoGeometryKind.MultiLineString:
                w.WriteStartArray();
                foreach (var l in g.Lines) WriteLine(w, l);
                w.WriteEndArray();
                break;
            case GeoGeometryKind.Polygon:
                w.WriteStartArray();
                foreach (var ring in g.Polygons[0]) WriteLine(w, ring);
                w.WriteEndArray();
                break;
            default:
                w.WriteStartArray();
                foreach (var poly in g.Polygons)
                {
                    w.WriteStartArray();
                    foreach (var ring in poly) WriteLine(w, ring);
                    w.WriteEndArray();
                }

                w.WriteEndArray();
                break;
        }

        w.WriteEndObject();
    }
}
