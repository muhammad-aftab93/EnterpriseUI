using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinFormsDemo.Modules;

/// <summary>A small fictional oil and gas field used by the geospatial workshop pages: licence blocks, wells, pipelines, facilities, a structure surface and a production heat layer.</summary>
public sealed class GeoFieldDataset
{
    public GeoMapModel Map { get; } = new();
    public GeoSurfaceLayer Structure { get; set; } = null!;
    public GeoVectorLayer Blocks { get; } = new() { Name = "Licence blocks", LabelField = "name", Description = "Licence blocks by status." };
    public GeoVectorLayer Pipelines { get; } = new() { Name = "Pipelines", Description = "Gathering lines by product." };
    public GeoVectorLayer Wells { get; } = new() { Name = "Wells", Description = "Wells by status." };
    public GeoVectorLayer Facilities { get; } = new() { Name = "Facilities", LabelField = "name", Description = "Plants, compressors and terminals." };
    public GeoHeatLayer Heat { get; } = new() { Name = "Production density", Opacity = 0.9, IsVisible = false };
}

public static class GeoSampleData
{
    public static readonly GeoBounds FieldExtent = new(29.20, -96.00, 29.90, -95.00);

    private static int Argb(uint v) => unchecked((int)v);

    public static GeoFieldDataset CreateField(int seed = 11)
    {
        var rng = new Random(seed);
        var data = new GeoFieldDataset();

        // structure: a gentle dome with a ridge, shallow at the crest (values are depths in metres)
        var grid = GeoGrid.FromFunction(FieldExtent, 71, 71, p =>
        {
            var dx = (p.Longitude + 95.45) / 0.30;
            var dy = (p.Latitude - 29.58) / 0.20;
            return 2650 - 520 * Math.Exp(-(dx * dx + dy * dy)) + 70 * Math.Sin(p.Longitude * 17) * Math.Cos(p.Latitude * 21) + (p.Latitude - 29.2) * 180;
        });
        data.Structure = new GeoSurfaceLayer(grid) { Name = "Top reservoir (depth)", Unit = "m", Opacity = 0.85, ContourInterval = 50, Ramp = GeoColorRamps.Create(GeoColorRampKind.Depth, 2000, 3000) };
        grid.TryGetRange(out var min, out var max);
        data.Structure.Ramp = GeoColorRamps.Create(GeoColorRampKind.Depth, min, max);

        // licence blocks
        var blockStatus = new[] { ("Producing", Argb(0xFF2E9E5B)), ("Appraisal", Argb(0xFFE0A21B)), ("Exploration", Argb(0xFF3C7DD9)), ("Open", Argb(0xFF8A8F98)) };
        var blockRenderer = new GeoUniqueValueRenderer("status", new GeoSymbol(Argb(0xFF8A8F98), Argb(0xFFFFFFFF), 1.6f));
        foreach (var (name, color) in blockStatus) blockRenderer.Add(name, new GeoSymbol(color, Argb(0xFFFFFFFF), 1.6f), name);
        data.Blocks.Renderer = blockRenderer;
        var latStep = (FieldExtent.MaxLatitude - FieldExtent.MinLatitude) / 2;
        var lonStep = (FieldExtent.MaxLongitude - FieldExtent.MinLongitude) / 2;
        var names = new[] { "Block A-1", "Block A-2", "Block B-1", "Block B-2" };
        var statuses = new[] { "Producing", "Appraisal", "Exploration", "Producing" };
        var operators = new[] { "Operator One", "Operator Two", "Operator Three", "Operator One" };
        for (var i = 0; i < 4; i++)
        {
            var row = i / 2;
            var col = i % 2;
            var south = FieldExtent.MinLatitude + row * latStep + 0.015;
            var north = south + latStep - 0.03;
            var west = FieldExtent.MinLongitude + col * lonStep + 0.02;
            var east = west + lonStep - 0.04;
            var poly = GeoGeometry.Polygon(new[] { new GeoPoint(south, west), new GeoPoint(south, east), new GeoPoint(north, east), new GeoPoint(north, west), new GeoPoint(south, west) });
            data.Blocks.Add(new GeoFeature(poly, "block-" + i).With("name", names[i]).With("status", statuses[i]).With("operator", operators[i]).With("area_km2", Math.Round(poly.Area / 1e6, 0)).With("reserves_mmboe", 40 + rng.Next(0, 160)));
        }

        // facilities
        var facilityRenderer = new GeoUniqueValueRenderer("type", new GeoSymbol(Argb(0xFF5B2A86), Argb(0xFFFFFFFF), 1.6f, 14))
            .Add("Processing plant", new GeoSymbol(Argb(0xFF5B2A86), Argb(0xFFFFFFFF), 1.6f, 16, GeoShape.Square), "Processing plant")
            .Add("Compressor station", new GeoSymbol(Argb(0xFFD35400), Argb(0xFFFFFFFF), 1.6f, 15, GeoShape.Triangle), "Compressor station")
            .Add("Export terminal", new GeoSymbol(Argb(0xFF1B4F72), Argb(0xFFFFFFFF), 1.6f, 16, GeoShape.Diamond), "Export terminal");
        data.Facilities.Renderer = facilityRenderer;
        var plant = new GeoPoint(29.55, -95.55);
        var compressor = new GeoPoint(29.38, -95.25);
        var terminal = new GeoPoint(29.28, -95.08);
        data.Facilities.Add(new GeoFeature(GeoGeometry.Point(plant), "fac-1").With("name", "Central Processing Plant").With("type", "Processing plant").With("capacity_bpd", 85000));
        data.Facilities.Add(new GeoFeature(GeoGeometry.Point(compressor), "fac-2").With("name", "Compressor Station 2").With("type", "Compressor station").With("capacity_mmscfd", 120));
        data.Facilities.Add(new GeoFeature(GeoGeometry.Point(terminal), "fac-3").With("name", "Bay Export Terminal").With("type", "Export terminal").With("capacity_bpd", 150000));

        // wells in three clusters
        var clusters = new[] { new GeoPoint(29.72, -95.80), new GeoPoint(29.60, -95.40), new GeoPoint(29.38, -95.65) };
        var wellRenderer = new GeoUniqueValueRenderer("status", new GeoSymbol(Argb(0xFF8A8F98), Argb(0xFFFFFFFF), 1.4f, 9))
            .Add("Producing", new GeoSymbol(Argb(0xFF2E9E5B), Argb(0xFFFFFFFF), 1.4f, 10), "Producing")
            .Add("Shut-in", new GeoSymbol(Argb(0xFFE0A21B), Argb(0xFFFFFFFF), 1.4f, 10, GeoShape.Square), "Shut-in")
            .Add("Drilling", new GeoSymbol(Argb(0xFF2B7BEA), Argb(0xFFFFFFFF), 1.4f, 11, GeoShape.Triangle), "Drilling")
            .Add("Abandoned", new GeoSymbol(Argb(0xFF6B7280), Argb(0xFFFFFFFF), 1.4f, 10, GeoShape.Cross), "Abandoned");
        data.Wells.Renderer = wellRenderer;
        data.Wells.LabelField = "name";
        var statusPool = new[] { "Producing", "Producing", "Producing", "Producing", "Shut-in", "Drilling", "Abandoned" };
        for (var i = 0; i < 64; i++)
        {
            var center = clusters[i % clusters.Length];
            var p = new GeoPoint(center.Latitude + Gauss(rng) * 0.055, center.Longitude + Gauss(rng) * 0.075);
            p = new GeoPoint(Math.Clamp(p.Latitude, FieldExtent.MinLatitude + 0.02, FieldExtent.MaxLatitude - 0.02), Math.Clamp(p.Longitude, FieldExtent.MinLongitude + 0.03, FieldExtent.MaxLongitude - 0.03));
            var status = statusPool[rng.Next(statusPool.Length)];
            var rate = status == "Producing" ? Math.Round(60 + Math.Abs(Gauss(rng)) * 320 + rng.Next(0, 120), 0) : 0;
            data.Wells.Add(new GeoFeature(GeoGeometry.Point(p), "well-" + i)
                .With("name", $"W-{i + 1:000}")
                .With("status", status)
                .With("type", rng.NextDouble() < 0.7 ? "Oil" : "Gas")
                .With("rate_bpd", rate)
                .With("depth_m", 1800 + rng.Next(0, 1700))
                .With("spud_year", 1998 + rng.Next(0, 26)));
            if (rate > 0) data.Heat.Points.Add((p, rate));
        }

        // pipelines from each cluster to the plant, then to the terminal
        var pipeRenderer = new GeoUniqueValueRenderer("product", new GeoSymbol(Argb(0xFF6B7280), Argb(0xFFFFFFFF), 1.6f))
            .Add("Oil", new GeoSymbol(Argb(0xFF8B4513), Argb(0xFFFFFFFF), 2.0f), "Oil line")
            .Add("Gas", new GeoSymbol(Argb(0xFFE67E22), Argb(0xFFFFFFFF), 2.0f), "Gas line")
            .Add("Export", new GeoSymbol(Argb(0xFF1B4F72), Argb(0xFFFFFFFF), 3.0f), "Export line");
        data.Pipelines.Renderer = pipeRenderer;
        for (var i = 0; i < clusters.Length; i++)
        {
            data.Pipelines.Add(new GeoFeature(GeoGeometry.Line(Route(clusters[i], plant, rng, 7)), "pipe-" + i).With("name", $"Gathering line {i + 1}").With("product", i == 1 ? "Gas" : "Oil").With("diameter_in", 12 + i * 2));
        }

        data.Pipelines.Add(new GeoFeature(GeoGeometry.Line(Route(plant, compressor, rng, 6).Concat(Route(compressor, terminal, rng, 6).Skip(1))), "pipe-export").With("name", "Export trunk line").With("product", "Export").With("diameter_in", 24));

        foreach (var layer in new GeoLayer[] { data.Structure, data.Blocks, data.Pipelines, data.Wells, data.Facilities, data.Heat }) data.Map.AddLayer(layer);
        data.Map.Bookmarks.Add(new GeoBookmark("Field overview", FieldExtent.Center, 9.2));
        data.Map.Bookmarks.Add(new GeoBookmark("Central plant", plant, 12));
        data.Map.Bookmarks.Add(new GeoBookmark("Western cluster", clusters[0], 11));
        data.Map.Bookmarks.Add(new GeoBookmark("Export terminal", terminal, 12));
        return data;
    }

    public static IReadOnlyList<GeoPoint> Route(GeoPoint from, GeoPoint to, Random rng, int points)
    {
        var list = new List<GeoPoint> { from };
        var bearing = Geodesy.Bearing(from, to);
        var length = Geodesy.Distance(from, to);
        for (var i = 1; i < points - 1; i++)
        {
            var along = Geodesy.Destination(from, bearing, length * i / (points - 1));
            list.Add(Geodesy.Destination(along, bearing + 90, Gauss(rng) * length * 0.05));
        }

        list.Add(to);
        return list;
    }

    private static double Gauss(Random rng)
    {
        var u1 = 1.0 - rng.NextDouble();
        var u2 = rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    /// <summary>A synthetic log of a clastic section: shale, a gas and oil bearing sand, a tight limestone and a wet sand.</summary>
    public static (WellLogData Data, List<WellFormationTop> Tops, List<WellLithologyInterval> Lithology) CreateWellLog(int seed = 5)
    {
        var rng = new Random(seed);
        const double start = 1500, stop = 2500, step = 0.5;
        var count = (int)((stop - start) / step) + 1;
        var depth = Enumerable.Range(0, count).Select(i => start + i * step).ToArray();
        (double Top, double Base, string Name, int Color, double Gr, double Rt, double Rhob, double Nphi)[] layers =
        {
            (1500, 1680, "Shale", Argb(0xFF8A8F98), 110, 1.8, 2.45, 0.34),
            (1680, 1790, "Sandstone (water)", Argb(0xFFF2D530), 45, 0.9, 2.28, 0.24),
            (1790, 1900, "Shale", Argb(0xFF8A8F98), 120, 2.2, 2.48, 0.36),
            (1900, 1990, "Sandstone (gas)", Argb(0xFFF7E27A), 35, 120, 2.12, 0.16),
            (1990, 2060, "Sandstone (oil)", Argb(0xFFE0A21B), 42, 55, 2.25, 0.2),
            (2060, 2200, "Shale", Argb(0xFF8A8F98), 105, 1.6, 2.5, 0.33),
            (2200, 2300, "Limestone", Argb(0xFF5DADE2), 25, 300, 2.68, 0.05),
            (2300, 2500, "Sandstone (water)", Argb(0xFFF2D530), 50, 0.7, 2.3, 0.23),
        };
        var gr = new double[count];
        var rt = new double[count];
        var rhob = new double[count];
        var nphi = new double[count];
        var cali = new double[count];
        for (var i = 0; i < count; i++)
        {
            var layer = layers.First(l => depth[i] >= l.Top && depth[i] < l.Base || (depth[i] == stop && l.Base == stop));
            gr[i] = Math.Max(5, layer.Gr + Gauss(rng) * 7);
            rt[i] = Math.Max(0.2, layer.Rt * Math.Exp(Gauss(rng) * 0.12));
            rhob[i] = layer.Rhob + Gauss(rng) * 0.015;
            nphi[i] = Math.Max(0.01, layer.Nphi + Gauss(rng) * 0.01);
            cali[i] = (layer.Name == "Shale" ? 9.4 : 8.6) + Gauss(rng) * 0.12;
        }

        // a few gaps, as in real logs
        for (var i = 120; i < 128; i++) { gr[i] = double.NaN; }
        for (var i = 700; i < 712; i++) { rt[i] = double.NaN; }

        var data = new WellLogData { WellName = "Well A-12", Field = "Northfield", DepthUnit = "m", Depths = depth };
        data.AddCurve("GR", "GAPI", gr, "Gamma ray");
        data.AddCurve("CALI", "in", cali, "Caliper");
        data.AddCurve("RT", "OHMM", rt, "True resistivity");
        data.AddCurve("NPHI", "v/v", nphi, "Neutron porosity");
        data.AddCurve("RHOB", "g/cc", rhob, "Bulk density");
        var tops = new List<WellFormationTop>
        {
            new("Marker A", 1680, Argb(0xFF8E44AD)), new("Gas sand", 1900, Argb(0xFFE0A21B)), new("Oil sand", 1990, Argb(0xFF8B4513)), new("Gas-oil contact", 1990, Argb(0xFFD35400)),
            new("Limestone", 2200, Argb(0xFF2E86C1)), new("Wet sand", 2300, Argb(0xFF1B6EC2)),
        };
        tops.RemoveAll(t => t.Name == "Gas-oil contact");
        var lithology = layers.Select(l => new WellLithologyInterval(l.Top, l.Base, l.Name, l.Color)).ToList();
        return (data, tops, lithology);
    }

    /// <summary>Writes a log in the common text exchange format (unwrapped), so the demo can show reading it back.</summary>
    public static string ToLas(WellLogData data)
    {
        var sb = new StringBuilder();
        var ci = CultureInfo.InvariantCulture;
        sb.AppendLine("~VERSION INFORMATION");
        sb.AppendLine("VERS.   2.0 : CWLS LOG ASCII STANDARD");
        sb.AppendLine("WRAP.   NO  : ONE LINE PER DEPTH STEP");
        sb.AppendLine("~WELL INFORMATION");
        sb.AppendLine(FormattableString.Invariant($"STRT.M   {data.StartDepth:0.0} : START DEPTH"));
        sb.AppendLine(FormattableString.Invariant($"STOP.M   {data.StopDepth:0.0} : STOP DEPTH"));
        sb.AppendLine(FormattableString.Invariant($"NULL.    {data.NullValue} : NULL VALUE"));
        sb.AppendLine($"WELL.    {data.WellName} : WELL");
        sb.AppendLine($"FLD .    {data.Field} : FIELD");
        sb.AppendLine("~CURVE INFORMATION");
        sb.AppendLine("DEPT.M      : DEPTH");
        foreach (var c in data.Curves) sb.AppendLine($"{c.Mnemonic}.{c.Unit}   : {c.Description}");
        sb.AppendLine("~A");
        for (var i = 0; i < data.Depths.Length; i++)
        {
            sb.Append(data.Depths[i].ToString("0.0", ci));
            foreach (var c in data.Curves) sb.Append(' ').Append(double.IsNaN(c.Values[i]) ? data.NullValue.ToString(ci) : c.Values[i].ToString("0.####", ci));
            sb.AppendLine();
        }

        return sb.ToString();
    }

    public static (SeismicSection Section, List<SeismicHorizon> Horizons) CreateSeismic()
    {
        var reflectors = new[] { (400.0, 1.2, 1.0), (620.0, 0.8, -0.8), (780.0, -0.6, 0.9), (1000.0, 0.4, -0.9), (1250.0, 0.0, 0.8), (1450.0, -0.3, -0.7) };
        var section = SeismicSection.Synthetic(140, 500, 4, reflectors.Select(r => (r.Item1, r.Item2, r.Item3)), 26, 0.03);
        var horizons = new List<SeismicHorizon>();
        var picks = new[] { (Name: "Top sand", Index: 2, Color: Argb(0xFFE0A21B)), (Name: "Top reservoir", Index: 3, Color: Argb(0xFF2E9E5B)), (Name: "Base", Index: 4, Color: Argb(0xFF8E44AD)) };
        foreach (var p in picks)
        {
            var values = new double[section.TraceCount];
            for (var t = 0; t < values.Length; t++) values[t] = t is > 60 and < 70 ? double.NaN : reflectors[p.Index].Item1 + reflectors[p.Index].Item2 * t;
            horizons.Add(new SeismicHorizon(p.Name, p.Color, values));
        }

        return (section, horizons);
    }

    public static IEnumerable<double> FractureStrikes(int seed = 3)
    {
        var rng = new Random(seed);
        for (var i = 0; i < 160; i++) yield return (rng.NextDouble() < 0.6 ? 45 + Gauss(rng) * 14 : 120 + Gauss(rng) * 18 + 360) % 360;
    }

    public static (WellboreSchematicModel Model, List<WellTrajectoryItem> Wells) CreateWellbore()
    {
        var model = new WellboreSchematicModel { WellName = "Well A-12 completion", TotalDepth = 3000 };
        model.Components.Add(new WellboreComponent(WellboreComponentKind.Casing, 0, 600, 13.375, "Surface casing"));
        model.Components.Add(new WellboreComponent(WellboreComponentKind.Casing, 0, 2100, 9.625, "Intermediate casing"));
        model.Components.Add(new WellboreComponent(WellboreComponentKind.Liner, 1950, 2900, 7, "Production liner"));
        model.Components.Add(new WellboreComponent(WellboreComponentKind.Tubing, 0, 2650, 3.5, "Production tubing"));
        model.Components.Add(new WellboreComponent(WellboreComponentKind.OpenHole, 2900, 3000, 6.125, "Open hole"));
        model.Components.Add(new WellboreComponent(WellboreComponentKind.Packer, 2620, 2650, 0, "Production packer"));
        model.Components.Add(new WellboreComponent(WellboreComponentKind.Perforations, 2680, 2760, 0, "Perforations"));
        model.Components.Add(new WellboreComponent(WellboreComponentKind.CementPlug, 2820, 2890, 0, "Cement plug"));
        model.Formations.AddRange(new[]
        {
            new WellFormationTop("Alluvium", 0, Argb(0xFFB59A5B)), new WellFormationTop("Upper shale", 600, Argb(0xFF8A8F98)), new WellFormationTop("Gas sand", 1900, Argb(0xFFE0A21B)),
            new WellFormationTop("Reservoir sand", 2600, Argb(0xFF2E9E5B)), new WellFormationTop("Limestone", 2850, Argb(0xFF2E86C1)),
        });

        var wells = new List<WellTrajectoryItem>
        {
            new("A-12 (J profile)", new WellTrajectory(new[]
            {
                new DeviationStation(0, 0, 0), new DeviationStation(600, 0, 0), new DeviationStation(900, 18, 70), new DeviationStation(1200, 38, 76), new DeviationStation(1600, 52, 82),
                new DeviationStation(2100, 54, 84), new DeviationStation(2600, 55, 86), new DeviationStation(3000, 55, 86),
            }, new GeoPoint(29.60, -95.40))),
            new("A-14 (horizontal)", new WellTrajectory(new[]
            {
                new DeviationStation(0, 0, 0), new DeviationStation(500, 0, 0), new DeviationStation(900, 30, 200), new DeviationStation(1300, 62, 205), new DeviationStation(1700, 88, 210),
                new DeviationStation(2300, 90, 212), new DeviationStation(2900, 90, 215), new DeviationStation(3400, 91, 215),
            }, new GeoPoint(29.60, -95.40))) { OffsetEast = 40, OffsetNorth = -30 },
            new("A-15 (S profile)", new WellTrajectory(new[]
            {
                new DeviationStation(0, 0, 0), new DeviationStation(400, 0, 0), new DeviationStation(800, 28, 330), new DeviationStation(1300, 40, 335), new DeviationStation(1700, 22, 335),
                new DeviationStation(2100, 4, 335), new DeviationStation(2500, 2, 335), new DeviationStation(2800, 1, 335),
            }, new GeoPoint(29.60, -95.40))) { OffsetEast = -60, OffsetNorth = 60 },
        };
        return (model, wells);
    }

    public static (GeoGrid Surface, IReadOnlyList<GeoPoint>[] Routes) CreateTerrain()
    {
        var grid = GeoGrid.FromFunction(new GeoBounds(29.30, -95.90, 29.70, -95.30), 81, 81, p =>
        {
            var x = (p.Longitude + 95.6) / 0.22;
            var y = (p.Latitude - 29.5) / 0.14;
            return 120 + 180 * Math.Exp(-(x * x + y * y)) + 60 * Math.Sin(p.Longitude * 40) * Math.Cos(p.Latitude * 33) + (p.Latitude - 29.3) * 260 + 90 * Math.Exp(-(((p.Longitude + 95.75) / 0.08) * ((p.Longitude + 95.75) / 0.08) + ((p.Latitude - 29.35) / 0.1) * ((p.Latitude - 29.35) / 0.1)));
        });
        var rng = new Random(2);
        var routes = new[]
        {
            Route(new GeoPoint(29.34, -95.84), new GeoPoint(29.66, -95.36), rng, 8),
            Route(new GeoPoint(29.66, -95.84), new GeoPoint(29.36, -95.36), rng, 8),
            Route(new GeoPoint(29.50, -95.86), new GeoPoint(29.52, -95.34), rng, 7),
        };
        return (grid, routes);
    }
}
