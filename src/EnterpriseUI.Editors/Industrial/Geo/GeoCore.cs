using System.Globalization;
using System.Text;

namespace EnterpriseUI.Editors.Industrial;

/// <summary>A position on the earth in degrees (WGS 84).</summary>
public readonly record struct GeoPoint(double Latitude, double Longitude)
{
    public bool IsValid => Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180 && !double.IsNaN(Latitude) && !double.IsNaN(Longitude);

    public override string ToString() => Latitude.ToString("0.000000", CultureInfo.InvariantCulture) + ", " + Longitude.ToString("0.000000", CultureInfo.InvariantCulture);
}

/// <summary>Rectangle in degrees; an empty rectangle contains nothing and unions to whatever is added.</summary>
public readonly struct GeoBounds
{
    public GeoBounds(double minLatitude, double minLongitude, double maxLatitude, double maxLongitude)
    {
        MinLatitude = Math.Min(minLatitude, maxLatitude);
        MaxLatitude = Math.Max(minLatitude, maxLatitude);
        MinLongitude = Math.Min(minLongitude, maxLongitude);
        MaxLongitude = Math.Max(minLongitude, maxLongitude);
        IsEmpty = false;
    }

    private GeoBounds(bool empty)
    {
        MinLatitude = MinLongitude = double.MaxValue;
        MaxLatitude = MaxLongitude = double.MinValue;
        IsEmpty = empty;
    }

    public static GeoBounds Empty => new(true);

    public double MinLatitude { get; }
    public double MinLongitude { get; }
    public double MaxLatitude { get; }
    public double MaxLongitude { get; }
    public bool IsEmpty { get; }

    public double LatitudeSpan => IsEmpty ? 0 : MaxLatitude - MinLatitude;
    public double LongitudeSpan => IsEmpty ? 0 : MaxLongitude - MinLongitude;
    public GeoPoint Center => IsEmpty ? default : new GeoPoint((MinLatitude + MaxLatitude) / 2, (MinLongitude + MaxLongitude) / 2);

    public bool Contains(GeoPoint p) => !IsEmpty && p.Latitude >= MinLatitude && p.Latitude <= MaxLatitude && p.Longitude >= MinLongitude && p.Longitude <= MaxLongitude;

    public bool Intersects(GeoBounds other) =>
        !IsEmpty && !other.IsEmpty && MinLatitude <= other.MaxLatitude && MaxLatitude >= other.MinLatitude && MinLongitude <= other.MaxLongitude && MaxLongitude >= other.MinLongitude;

    public GeoBounds Union(GeoPoint p) => IsEmpty
        ? new GeoBounds(p.Latitude, p.Longitude, p.Latitude, p.Longitude)
        : new GeoBounds(Math.Min(MinLatitude, p.Latitude), Math.Min(MinLongitude, p.Longitude), Math.Max(MaxLatitude, p.Latitude), Math.Max(MaxLongitude, p.Longitude));

    public GeoBounds Union(GeoBounds other)
    {
        if (other.IsEmpty) return this;
        if (IsEmpty) return other;
        return new GeoBounds(Math.Min(MinLatitude, other.MinLatitude), Math.Min(MinLongitude, other.MinLongitude), Math.Max(MaxLatitude, other.MaxLatitude), Math.Max(MaxLongitude, other.MaxLongitude));
    }

    /// <summary>Grows the rectangle by a fraction of its size on every side.</summary>
    public GeoBounds Expand(double fraction)
    {
        if (IsEmpty) return this;
        var dLat = Math.Max(LatitudeSpan * fraction, 1e-6);
        var dLon = Math.Max(LongitudeSpan * fraction, 1e-6);
        return new GeoBounds(Math.Max(-90, MinLatitude - dLat), Math.Max(-180, MinLongitude - dLon), Math.Min(90, MaxLatitude + dLat), Math.Min(180, MaxLongitude + dLon));
    }

    public static GeoBounds FromPoints(IEnumerable<GeoPoint> points)
    {
        var bounds = Empty;
        foreach (var p in points) bounds = bounds.Union(p);
        return bounds;
    }

    public override string ToString() => IsEmpty ? "empty" : $"{MinLatitude:0.####},{MinLongitude:0.####} .. {MaxLatitude:0.####},{MaxLongitude:0.####}";
}

public enum GeoUnitSystem { Metric, Imperial, Nautical }

/// <summary>Length and area formatting for map measurements.</summary>
public static class GeoUnits
{
    public const double MetersPerFoot = 0.3048;
    public const double MetersPerMile = 1609.344;
    public const double MetersPerNauticalMile = 1852;

    public static string FormatLength(double meters, GeoUnitSystem system)
    {
        switch (system)
        {
            case GeoUnitSystem.Imperial:
            {
                var feet = meters / MetersPerFoot;
                return feet < 5280 ? feet.ToString("0.#", CultureInfo.CurrentCulture) + " ft" : (meters / MetersPerMile).ToString("0.##", CultureInfo.CurrentCulture) + " mi";
            }
            case GeoUnitSystem.Nautical:
                return (meters / MetersPerNauticalMile).ToString("0.##", CultureInfo.CurrentCulture) + " nmi";
            default:
                return meters < 1000 ? meters.ToString("0.#", CultureInfo.CurrentCulture) + " m" : (meters / 1000).ToString("0.##", CultureInfo.CurrentCulture) + " km";
        }
    }

    public static string FormatArea(double squareMeters, GeoUnitSystem system)
    {
        switch (system)
        {
            case GeoUnitSystem.Imperial:
            {
                var acres = squareMeters / 4046.8564224;
                return acres < 640 ? acres.ToString("0.##", CultureInfo.CurrentCulture) + " ac" : (squareMeters / 2589988.110336).ToString("0.##", CultureInfo.CurrentCulture) + " mi²";
            }
            case GeoUnitSystem.Nautical:
                return (squareMeters / (MetersPerNauticalMile * MetersPerNauticalMile)).ToString("0.##", CultureInfo.CurrentCulture) + " nmi²";
            default:
                return squareMeters < 10000 ? squareMeters.ToString("0.#", CultureInfo.CurrentCulture) + " m²" : squareMeters < 1_000_000 ? (squareMeters / 10000).ToString("0.##", CultureInfo.CurrentCulture) + " ha" : (squareMeters / 1_000_000).ToString("0.###", CultureInfo.CurrentCulture) + " km²";
        }
    }

    /// <summary>A round length (1, 2 or 5 times a power of ten) no longer than <paramref name="maxMeters"/>, for scale bars.</summary>
    public static double NiceLength(double maxMeters, GeoUnitSystem system)
    {
        if (maxMeters <= 0) return 0;
        var factor = system switch { GeoUnitSystem.Imperial => MetersPerFoot, GeoUnitSystem.Nautical => MetersPerNauticalMile, _ => 1.0 };
        var unit = system == GeoUnitSystem.Imperial && maxMeters >= MetersPerMile ? MetersPerMile : factor;
        var value = maxMeters / unit;
        var pow = Math.Pow(10, Math.Floor(Math.Log10(value)));
        var m = value / pow;
        var nice = m >= 5 ? 5 : m >= 2 ? 2 : 1;
        return nice * pow * unit;
    }
}

/// <summary>Distances, bearings, destinations and areas on a sphere (mean earth radius).</summary>
public static class Geodesy
{
    public const double EarthRadius = 6371008.8;

    private static double Rad(double deg) => deg * Math.PI / 180;
    private static double Deg(double rad) => rad * 180 / Math.PI;

    /// <summary>Great-circle distance in metres (haversine).</summary>
    public static double Distance(GeoPoint a, GeoPoint b)
    {
        var dLat = Rad(b.Latitude - a.Latitude);
        var dLon = Rad(b.Longitude - a.Longitude);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(Rad(a.Latitude)) * Math.Cos(Rad(b.Latitude)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadius * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    /// <summary>Initial bearing from a to b in degrees clockwise from north (0..360).</summary>
    public static double Bearing(GeoPoint a, GeoPoint b)
    {
        var lat1 = Rad(a.Latitude);
        var lat2 = Rad(b.Latitude);
        var dLon = Rad(b.Longitude - a.Longitude);
        var y = Math.Sin(dLon) * Math.Cos(lat2);
        var x = Math.Cos(lat1) * Math.Sin(lat2) - Math.Sin(lat1) * Math.Cos(lat2) * Math.Cos(dLon);
        return (Deg(Math.Atan2(y, x)) + 360) % 360;
    }

    /// <summary>The point reached by travelling <paramref name="meters"/> from <paramref name="origin"/> on the given bearing.</summary>
    public static GeoPoint Destination(GeoPoint origin, double bearingDegrees, double meters)
    {
        var d = meters / EarthRadius;
        var brg = Rad(bearingDegrees);
        var lat1 = Rad(origin.Latitude);
        var lon1 = Rad(origin.Longitude);
        var lat2 = Math.Asin(Math.Sin(lat1) * Math.Cos(d) + Math.Cos(lat1) * Math.Sin(d) * Math.Cos(brg));
        var lon2 = lon1 + Math.Atan2(Math.Sin(brg) * Math.Sin(d) * Math.Cos(lat1), Math.Cos(d) - Math.Sin(lat1) * Math.Sin(lat2));
        return new GeoPoint(Deg(lat2), ((Deg(lon2) + 540) % 360) - 180);
    }

    public static GeoPoint Midpoint(GeoPoint a, GeoPoint b)
    {
        var lat1 = Rad(a.Latitude);
        var lat2 = Rad(b.Latitude);
        var lon1 = Rad(a.Longitude);
        var dLon = Rad(b.Longitude - a.Longitude);
        var bx = Math.Cos(lat2) * Math.Cos(dLon);
        var by = Math.Cos(lat2) * Math.Sin(dLon);
        var lat3 = Math.Atan2(Math.Sin(lat1) + Math.Sin(lat2), Math.Sqrt((Math.Cos(lat1) + bx) * (Math.Cos(lat1) + bx) + by * by));
        var lon3 = lon1 + Math.Atan2(by, Math.Cos(lat1) + bx);
        return new GeoPoint(Deg(lat3), ((Deg(lon3) + 540) % 360) - 180);
    }

    /// <summary>The point at <paramref name="fraction"/> (0..1) along the great circle from a to b.</summary>
    public static GeoPoint Interpolate(GeoPoint a, GeoPoint b, double fraction)
    {
        var d = Distance(a, b);
        return d < 1e-6 ? a : Destination(a, Bearing(a, b), d * Math.Clamp(fraction, 0, 1));
    }

    public static double PathLength(IReadOnlyList<GeoPoint> points)
    {
        double total = 0;
        for (var i = 1; i < points.Count; i++) total += Distance(points[i - 1], points[i]);
        return total;
    }

    /// <summary>Area of a ring in square metres (spherical excess approximation); the ring may be open or closed.</summary>
    public static double RingArea(IReadOnlyList<GeoPoint> ring)
    {
        var n = ring.Count;
        if (n > 1 && ring[0].Equals(ring[n - 1])) n--;
        if (n < 3) return 0;
        double sum = 0;
        for (var i = 0; i < n; i++)
        {
            var p1 = ring[i];
            var p2 = ring[(i + 1) % n];
            sum += Rad(p2.Longitude - p1.Longitude) * (2 + Math.Sin(Rad(p1.Latitude)) + Math.Sin(Rad(p2.Latitude)));
        }

        return Math.Abs(sum * EarthRadius * EarthRadius / 2);
    }

    /// <summary>Distance in metres from a point to the nearest point of a polyline, measured in a local flat projection.</summary>
    public static double DistanceToPath(GeoPoint p, IReadOnlyList<GeoPoint> path, out GeoPoint nearest, out double alongMeters)
    {
        nearest = path.Count > 0 ? path[0] : p;
        alongMeters = 0;
        var best = double.MaxValue;
        double walked = 0;
        for (var i = 1; i < path.Count; i++)
        {
            var a = path[i - 1];
            var b = path[i];
            var segment = Distance(a, b);
            var cosLat = Math.Cos(Rad(p.Latitude));
            double ax = Rad(a.Longitude) * cosLat * EarthRadius, ay = Rad(a.Latitude) * EarthRadius;
            double bx = Rad(b.Longitude) * cosLat * EarthRadius, by = Rad(b.Latitude) * EarthRadius;
            double px = Rad(p.Longitude) * cosLat * EarthRadius, py = Rad(p.Latitude) * EarthRadius;
            double dx = bx - ax, dy = by - ay;
            var len2 = dx * dx + dy * dy;
            var t = len2 < 1e-9 ? 0 : Math.Clamp(((px - ax) * dx + (py - ay) * dy) / len2, 0, 1);
            var qx = ax + t * dx;
            var qy = ay + t * dy;
            var dist = Math.Sqrt((px - qx) * (px - qx) + (py - qy) * (py - qy));
            if (dist < best)
            {
                best = dist;
                nearest = new GeoPoint(a.Latitude + (b.Latitude - a.Latitude) * t, a.Longitude + (b.Longitude - a.Longitude) * t);
                alongMeters = walked + segment * t;
            }

            walked += segment;
        }

        return best == double.MaxValue ? Distance(p, nearest) : best;
    }
}

/// <summary>A position in the Universal Transverse Mercator grid.</summary>
public readonly record struct UtmCoordinate(int Zone, bool IsNorth, double Easting, double Northing)
{
    public char Band(double latitude)
    {
        const string bands = "CDEFGHJKLMNPQRSTUVWXX";
        return bands[(int)Math.Clamp(Math.Floor((latitude + 80) / 8), 0, bands.Length - 1)];
    }

    public override string ToString() => $"{Zone}{(IsNorth ? "N" : "S")} {Easting.ToString("0", CultureInfo.InvariantCulture)} {Northing.ToString("0", CultureInfo.InvariantCulture)}";
}

/// <summary>Conversions between degrees, web mercator metres and UTM.</summary>
public static class GeoProjection
{
    public const double WebMercatorRadius = 6378137.0;
    public const double MaxMercatorLatitude = 85.0511287798066;

    private const double A = 6378137.0;
    private const double F = 1 / 298.257223563;
    private const double K0 = 0.9996;

    private static double Rad(double deg) => deg * Math.PI / 180;
    private static double Deg(double rad) => rad * 180 / Math.PI;

    /// <summary>Spherical (web) mercator in metres, as used by tile maps.</summary>
    public static (double X, double Y) ToWebMercator(GeoPoint p)
    {
        var lat = Math.Clamp(p.Latitude, -MaxMercatorLatitude, MaxMercatorLatitude);
        return (WebMercatorRadius * Rad(p.Longitude), WebMercatorRadius * Math.Log(Math.Tan(Math.PI / 4 + Rad(lat) / 2)));
    }

    public static GeoPoint FromWebMercator(double x, double y) =>
        new(Deg(2 * Math.Atan(Math.Exp(y / WebMercatorRadius)) - Math.PI / 2), Deg(x / WebMercatorRadius));

    public static int UtmZone(double longitude) => Math.Clamp((int)Math.Floor((longitude + 180) / 6) + 1, 1, 60);

    public static UtmCoordinate ToUtm(GeoPoint p, int? zone = null)
    {
        var z = zone ?? UtmZone(p.Longitude);
        var lat = Rad(p.Latitude);
        var lon = Rad(p.Longitude);
        var lon0 = Rad(z * 6 - 183);
        var e2 = F * (2 - F);
        var ep2 = e2 / (1 - e2);
        var sin = Math.Sin(lat);
        var cos = Math.Cos(lat);
        var tan = Math.Tan(lat);
        var n = A / Math.Sqrt(1 - e2 * sin * sin);
        var t = tan * tan;
        var c = ep2 * cos * cos;
        var a = cos * (lon - lon0);
        var m = A * ((1 - e2 / 4 - 3 * e2 * e2 / 64 - 5 * e2 * e2 * e2 / 256) * lat
            - (3 * e2 / 8 + 3 * e2 * e2 / 32 + 45 * e2 * e2 * e2 / 1024) * Math.Sin(2 * lat)
            + (15 * e2 * e2 / 256 + 45 * e2 * e2 * e2 / 1024) * Math.Sin(4 * lat)
            - 35 * e2 * e2 * e2 / 3072 * Math.Sin(6 * lat));
        var easting = K0 * n * (a + (1 - t + c) * Math.Pow(a, 3) / 6 + (5 - 18 * t + t * t + 72 * c - 58 * ep2) * Math.Pow(a, 5) / 120) + 500000;
        var northing = K0 * (m + n * tan * (a * a / 2 + (5 - t + 9 * c + 4 * c * c) * Math.Pow(a, 4) / 24 + (61 - 58 * t + t * t + 600 * c - 330 * ep2) * Math.Pow(a, 6) / 720));
        var north = p.Latitude >= 0;
        if (!north) northing += 10_000_000;
        return new UtmCoordinate(z, north, easting, northing);
    }

    public static GeoPoint FromUtm(UtmCoordinate u)
    {
        var e2 = F * (2 - F);
        var ep2 = e2 / (1 - e2);
        var x = u.Easting - 500000;
        var y = u.IsNorth ? u.Northing : u.Northing - 10_000_000;
        var m = y / K0;
        var mu = m / (A * (1 - e2 / 4 - 3 * e2 * e2 / 64 - 5 * e2 * e2 * e2 / 256));
        var e1 = (1 - Math.Sqrt(1 - e2)) / (1 + Math.Sqrt(1 - e2));
        var phi1 = mu + (3 * e1 / 2 - 27 * Math.Pow(e1, 3) / 32) * Math.Sin(2 * mu)
            + (21 * e1 * e1 / 16 - 55 * Math.Pow(e1, 4) / 32) * Math.Sin(4 * mu)
            + 151 * Math.Pow(e1, 3) / 96 * Math.Sin(6 * mu)
            + 1097 * Math.Pow(e1, 4) / 512 * Math.Sin(8 * mu);
        var sin = Math.Sin(phi1);
        var cos = Math.Cos(phi1);
        var n1 = A / Math.Sqrt(1 - e2 * sin * sin);
        var t1 = Math.Tan(phi1) * Math.Tan(phi1);
        var c1 = ep2 * cos * cos;
        var r1 = A * (1 - e2) / Math.Pow(1 - e2 * sin * sin, 1.5);
        var d = x / (n1 * K0);
        var lat = phi1 - n1 * Math.Tan(phi1) / r1 * (d * d / 2 - (5 + 3 * t1 + 10 * c1 - 4 * c1 * c1 - 9 * ep2) * Math.Pow(d, 4) / 24
            + (61 + 90 * t1 + 298 * c1 + 45 * t1 * t1 - 252 * ep2 - 3 * c1 * c1) * Math.Pow(d, 6) / 720);
        var lon = Rad(u.Zone * 6 - 183) + (d - (1 + 2 * t1 + c1) * Math.Pow(d, 3) / 6 + (5 - 2 * c1 + 28 * t1 - 3 * c1 * c1 + 8 * ep2 + 24 * t1 * t1) * Math.Pow(d, 5) / 120) / cos;
        return new GeoPoint(Deg(lat), Deg(lon));
    }
}

public enum GeoCoordinateFormat { DecimalDegrees, DegreesDecimalMinutes, DegreesMinutesSeconds, Utm, WebMercator }

/// <summary>Formats and parses coordinates in the common notations.</summary>
public static class GeoCoordinates
{
    public static string Format(GeoPoint p, GeoCoordinateFormat format, int decimals = 5)
    {
        var ci = CultureInfo.InvariantCulture;
        switch (format)
        {
            case GeoCoordinateFormat.DegreesDecimalMinutes:
                return Hemisphere(p.Latitude, 'N', 'S', false, decimals) + ", " + Hemisphere(p.Longitude, 'E', 'W', false, decimals);
            case GeoCoordinateFormat.DegreesMinutesSeconds:
                return Hemisphere(p.Latitude, 'N', 'S', true, Math.Max(0, decimals - 2)) + ", " + Hemisphere(p.Longitude, 'E', 'W', true, Math.Max(0, decimals - 2));
            case GeoCoordinateFormat.Utm:
            {
                var u = GeoProjection.ToUtm(p);
                return $"{u.Zone}{u.Band(p.Latitude)} {u.Easting.ToString("0", ci)} {u.Northing.ToString("0", ci)}";
            }
            case GeoCoordinateFormat.WebMercator:
            {
                var (x, y) = GeoProjection.ToWebMercator(p);
                return $"{x.ToString("0", ci)}, {y.ToString("0", ci)}";
            }
            default:
                return p.Latitude.ToString("F" + decimals, ci) + ", " + p.Longitude.ToString("F" + decimals, ci);
        }
    }

    private static string Hemisphere(double value, char positive, char negative, bool seconds, int decimals)
    {
        var ci = CultureInfo.InvariantCulture;
        var abs = Math.Abs(value);
        var degrees = (int)Math.Floor(abs);
        var minutes = (abs - degrees) * 60;
        var hemi = value >= 0 ? positive : negative;
        if (!seconds) return $"{degrees}° {minutes.ToString("F" + decimals, ci)}′ {hemi}";
        var wholeMinutes = (int)Math.Floor(minutes);
        var sec = (minutes - wholeMinutes) * 60;
        if (Math.Round(sec, decimals) >= 60) { sec = 0; wholeMinutes++; }
        if (wholeMinutes >= 60) { wholeMinutes = 0; degrees++; }
        return $"{degrees}° {wholeMinutes}′ {sec.ToString("F" + decimals, ci)}″ {hemi}";
    }

    /// <summary>Reads decimal degrees ("40.4, -79.9"), degrees with minutes and seconds with hemisphere letters, or a UTM position ("17N 589000 4477000").</summary>
    public static bool TryParse(string? text, out GeoPoint point)
    {
        point = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text!.Trim();
        var utm = System.Text.RegularExpressions.Regex.Match(s, @"^(\d{1,2})\s*([C-HJ-NP-X])?\s*([NS])?[\s,;]+(\d{5,7}(?:\.\d+)?)\s*m?E?[\s,;]+(\d{5,8}(?:\.\d+)?)\s*m?N?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (utm.Success)
        {
            var zone = int.Parse(utm.Groups[1].Value, CultureInfo.InvariantCulture);
            if (zone is < 1 or > 60) return false;
            var band = utm.Groups[2].Success ? char.ToUpperInvariant(utm.Groups[2].Value[0]) : 'N';
            var hemi = utm.Groups[3].Success ? char.ToUpperInvariant(utm.Groups[3].Value[0]) : band >= 'N' ? 'N' : 'S';
            var east = double.Parse(utm.Groups[4].Value, CultureInfo.InvariantCulture);
            var north = double.Parse(utm.Groups[5].Value, CultureInfo.InvariantCulture);
            point = GeoProjection.FromUtm(new UtmCoordinate(zone, hemi == 'N', east, north));
            return point.IsValid;
        }

        var tokens = Tokenize(s);
        if (tokens == null) return false;
        var hasMarks = tokens.Any(t => t.Hemi != '\0' || t.Marker != '\0');
        if (!hasMarks)
        {
            var numbers = tokens.Where(t => t.Hemi == '\0').Select(t => t.Value).ToList();
            if (numbers.Count != 2) return false;
            point = new GeoPoint(numbers[0], numbers[1]);
            return point.IsValid;
        }

        var parts = new List<(char Hemi, List<double> Numbers)>();
        var cur = (Hemi: '\0', Numbers: new List<double>());
        foreach (var t in tokens)
        {
            if (t.Hemi != '\0')
            {
                if (cur.Numbers.Count == 0 && cur.Hemi == '\0') cur.Hemi = t.Hemi;
                else if (cur.Hemi == '\0') { cur.Hemi = t.Hemi; parts.Add(cur); cur = ('\0', new List<double>()); }
                else { parts.Add(cur); cur = (t.Hemi, new List<double>()); }
                continue;
            }

            if (t.Marker == '°' && cur.Numbers.Count > 0 && cur.Hemi == '\0') { parts.Add(cur); cur = ('\0', new List<double>()); }
            cur.Numbers.Add(t.Value);
            if (cur.Numbers.Count > 3) return false;
        }

        if (cur.Numbers.Count > 0 || cur.Hemi != '\0') parts.Add(cur);
        if (parts.Count != 2) return false;
        double ToDegrees((char Hemi, List<double> Numbers) part)
        {
            if (part.Numbers.Count == 0) return double.NaN;
            var sign = part.Numbers[0] < 0 || part.Hemi is 'S' or 'W' ? -1 : 1;
            var value = Math.Abs(part.Numbers[0]);
            if (part.Numbers.Count > 1) value += Math.Abs(part.Numbers[1]) / 60;
            if (part.Numbers.Count > 2) value += Math.Abs(part.Numbers[2]) / 3600;
            return sign * value;
        }

        var first = parts[0];
        var second = parts[1];
        var firstIsLon = first.Hemi is 'E' or 'W';
        var secondIsLat = second.Hemi is 'N' or 'S';
        var lat = firstIsLon && secondIsLat ? ToDegrees(second) : ToDegrees(first);
        var lon = firstIsLon && secondIsLat ? ToDegrees(first) : ToDegrees(second);
        if (double.IsNaN(lat) || double.IsNaN(lon)) return false;
        point = new GeoPoint(lat, lon);
        return point.IsValid;
    }

    private readonly record struct Token(double Value, char Marker, char Hemi);

    private static List<Token>? Tokenize(string s)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (char.IsDigit(c) || ((c == '-' || c == '+') && i + 1 < s.Length && (char.IsDigit(s[i + 1]) || s[i + 1] == '.')) || (c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])))
            {
                var start = i;
                i++;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
                if (!double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return null;
                var j = i;
                while (j < s.Length && s[j] == ' ') j++;
                var marker = '\0';
                if (j < s.Length)
                {
                    var m = s[j];
                    if (m is '°' or 'º') marker = '°';
                    else if (m is '\'' or '′' or '’') marker = '\'';
                    else if (m is '"' or '″' or '”') marker = '"';
                }

                if (marker != '\0') i = j + 1;
                tokens.Add(new Token(value, marker, '\0'));
                continue;
            }

            var up = char.ToUpperInvariant(c);
            if (up is 'N' or 'S' or 'E' or 'W') { tokens.Add(new Token(0, '\0', up)); i++; continue; }
            if (c is ',' or ';' or ' ' or '\t' or '/' or ':') { i++; continue; }
            if (c is '°' or 'º' or '\'' or '′' or '’' or '"' or '″' or '”') { i++; continue; }
            return null;
        }

        return tokens;
    }
}
