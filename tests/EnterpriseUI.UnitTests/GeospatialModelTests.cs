using EnterpriseUI.Editors.Industrial;
using Xunit;

namespace EnterpriseUI.UnitTests;

public class GeodesyTests
{
    private static readonly GeoPoint Paris = new(48.8566, 2.3522);
    private static readonly GeoPoint London = new(51.5074, -0.1278);

    [Fact]
    public void DistanceBetweenKnownCitiesIsCorrect()
    {
        var km = Geodesy.Distance(Paris, London) / 1000;
        Assert.InRange(km, 340, 348);
        Assert.Equal(0, Geodesy.Distance(Paris, Paris), 6);
    }

    [Fact]
    public void BearingAndDestinationAreInverse()
    {
        var bearing = Geodesy.Bearing(Paris, London);
        var dist = Geodesy.Distance(Paris, London);
        var reached = Geodesy.Destination(Paris, bearing, dist);
        Assert.Equal(London.Latitude, reached.Latitude, 4);
        Assert.Equal(London.Longitude, reached.Longitude, 4);
        Assert.InRange(Geodesy.Bearing(new GeoPoint(0, 0), new GeoPoint(1, 0)), -0.001, 0.001);
        Assert.Equal(90, Geodesy.Bearing(new GeoPoint(0, 0), new GeoPoint(0, 1)), 3);
    }

    [Fact]
    public void RingAreaMatchesOneDegreeSquareAtTheEquator()
    {
        var ring = new[] { new GeoPoint(0, 0), new GeoPoint(0, 1), new GeoPoint(1, 1), new GeoPoint(1, 0) };
        var km2 = Geodesy.RingArea(ring) / 1e6;
        Assert.InRange(km2, 12_300, 12_400);
        Assert.Equal(Geodesy.RingArea(ring), Geodesy.RingArea(ring.Concat(new[] { ring[0] }).ToArray()), 3);
    }

    [Fact]
    public void DistanceToPathReportsNearestPointAndAlongDistance()
    {
        var path = new[] { new GeoPoint(0, 0), new GeoPoint(0, 0.1) };
        var d = Geodesy.DistanceToPath(new GeoPoint(0.01, 0.05), path, out var nearest, out var along);
        Assert.InRange(d, 1100, 1120);
        Assert.Equal(0.05, nearest.Longitude, 4);
        Assert.InRange(along, 5500, 5600);
    }

    [Fact]
    public void BoundsUnionContainsAndFits()
    {
        var b = GeoBounds.Empty.Union(new GeoPoint(10, 20)).Union(new GeoPoint(12, 25));
        Assert.True(b.Contains(new GeoPoint(11, 22)));
        Assert.False(b.Contains(new GeoPoint(13, 22)));
        Assert.Equal(11, b.Center.Latitude, 6);
        Assert.False(GeoBounds.Empty.Contains(new GeoPoint(0, 0)));
        Assert.True(b.Expand(0.5).Contains(new GeoPoint(13, 22)));
    }

    [Fact]
    public void UnitFormattingPicksSensibleUnits()
    {
        Assert.EndsWith("m", GeoUnits.FormatLength(250, GeoUnitSystem.Metric));
        Assert.EndsWith("km", GeoUnits.FormatLength(4200, GeoUnitSystem.Metric));
        Assert.EndsWith("ft", GeoUnits.FormatLength(100, GeoUnitSystem.Imperial));
        Assert.EndsWith("mi", GeoUnits.FormatLength(10_000, GeoUnitSystem.Imperial));
        Assert.EndsWith("nmi", GeoUnits.FormatLength(3704, GeoUnitSystem.Nautical));
        Assert.EndsWith("ha", GeoUnits.FormatArea(50_000, GeoUnitSystem.Metric));
        Assert.Equal(500, GeoUnits.NiceLength(730, GeoUnitSystem.Metric));
        Assert.Equal(2000, GeoUnits.NiceLength(2500, GeoUnitSystem.Metric));
    }
}

public class GeoProjectionTests
{
    [Theory]
    [InlineData(40.446195, -79.982195)]
    [InlineData(-33.8688, 151.2093)]
    [InlineData(60.1699, 24.9384)]
    [InlineData(0.5, 6.1)]
    public void UtmRoundTripsWithinAMillimetre(double lat, double lon)
    {
        var utm = GeoProjection.ToUtm(new GeoPoint(lat, lon));
        var back = GeoProjection.FromUtm(utm);
        Assert.Equal(lat, back.Latitude, 7);
        Assert.Equal(lon, back.Longitude, 7);
    }

    [Fact]
    public void UtmMatchesPublishedReferenceValues()
    {
        var utm = GeoProjection.ToUtm(new GeoPoint(40.689247, -74.044502));
        Assert.Equal(18, utm.Zone);
        Assert.True(utm.IsNorth);
        Assert.InRange(utm.Easting, 580_000, 582_000);
        Assert.InRange(utm.Northing, 4_503_000, 4_506_000);
        var south = GeoProjection.ToUtm(new GeoPoint(-33.8688, 151.2093));
        Assert.Equal(56, south.Zone);
        Assert.False(south.IsNorth);
        Assert.InRange(south.Northing, 6_200_000, 6_300_000);
    }

    [Fact]
    public void WebMercatorRoundTripsAndClampsPoles()
    {
        var (x, y) = GeoProjection.ToWebMercator(new GeoPoint(51.5, -0.12));
        var back = GeoProjection.FromWebMercator(x, y);
        Assert.Equal(51.5, back.Latitude, 8);
        Assert.Equal(-0.12, back.Longitude, 8);
        var (_, pole) = GeoProjection.ToWebMercator(new GeoPoint(90, 0));
        Assert.True(double.IsFinite(pole));
    }

    [Fact]
    public void ViewportRoundTripsAndKeepsAnchorWhenZooming()
    {
        var vp = new GeoViewport { Width = 800, Height = 600, Zoom = 8, Center = new GeoPoint(29.76, -95.37) };
        var (x, y) = vp.ToScreen(new GeoPoint(29.9, -95.1));
        var back = vp.FromScreen(x, y);
        Assert.Equal(29.9, back.Latitude, 6);
        Assert.Equal(-95.1, back.Longitude, 6);
        var anchor = vp.FromScreen(200, 150);
        vp.ZoomAt(2, 200, 150);
        var after = vp.FromScreen(200, 150);
        Assert.Equal(anchor.Latitude, after.Latitude, 6);
        Assert.Equal(anchor.Longitude, after.Longitude, 6);
    }

    [Fact]
    public void ViewportRotationAndFitBehave()
    {
        var vp = new GeoViewport { Width = 400, Height = 400, Zoom = 10, Center = new GeoPoint(10, 10) };
        vp.Rotation = 90;
        var east = Geodesy.Destination(vp.Center, 90, 2000);
        var (x, y) = vp.ToScreen(east);
        Assert.True(y < 200 - 10, "with bearing 90 at the top, east is up");
        Assert.InRange(x, 190, 210);
        vp.Rotation = 0;
        vp.Fit(new GeoBounds(0, 0, 1, 1), 10);
        var b = vp.VisibleBounds;
        Assert.True(b.Contains(new GeoPoint(0.02, 0.02)) && b.Contains(new GeoPoint(0.98, 0.98)));
        Assert.InRange(vp.ScaleDenominator(), 100, 10_000_000);
    }
}

public class GeoCoordinateTests
{
    [Fact]
    public void FormatsAllNotations()
    {
        var p = new GeoPoint(40.446195, -79.982195);
        Assert.Equal("40.44621, -79.98222", GeoCoordinates.Format(new GeoPoint(40.44621, -79.98222), GeoCoordinateFormat.DecimalDegrees));
        Assert.Contains("40° 26.772′ N", GeoCoordinates.Format(p, GeoCoordinateFormat.DegreesDecimalMinutes, 3));
        var dms = GeoCoordinates.Format(p, GeoCoordinateFormat.DegreesMinutesSeconds, 3);
        Assert.Contains("40° 26′ 46.3", dms);
        Assert.Contains("W", dms);
        Assert.StartsWith("17T", GeoCoordinates.Format(p, GeoCoordinateFormat.Utm));
    }

    [Theory]
    [InlineData("40.446195, -79.982195", 40.446195, -79.982195)]
    [InlineData("40.446195 -79.982195", 40.446195, -79.982195)]
    [InlineData("40.446195N 79.982195W", 40.446195, -79.982195)]
    [InlineData("40°26'46.302\"N 79°58'56.502\"W", 40.446195, -79.982362)]
    [InlineData("N 40 26.772, W 79 58.932", 40.4462, -79.9822)]
    [InlineData("79.982195W, 40.446195N", 40.446195, -79.982195)]
    [InlineData("-33.8688, 151.2093", -33.8688, 151.2093)]
    public void ParsesCommonNotations(string text, double lat, double lon)
    {
        Assert.True(GeoCoordinates.TryParse(text, out var p), text);
        Assert.Equal(lat, p.Latitude, 3);
        Assert.Equal(lon, p.Longitude, 3);
    }

    [Fact]
    public void ParsesUtmAndRejectsGarbage()
    {
        var utm = GeoProjection.ToUtm(new GeoPoint(40.446195, -79.982195));
        Assert.True(GeoCoordinates.TryParse($"{utm.Zone}N {utm.Easting:0} {utm.Northing:0}", out var p));
        Assert.Equal(40.446195, p.Latitude, 4);
        Assert.False(GeoCoordinates.TryParse("", out _));
        Assert.False(GeoCoordinates.TryParse("hello", out _));
        Assert.False(GeoCoordinates.TryParse("95, 10", out _));
        Assert.False(GeoCoordinates.TryParse("12", out _));
    }
}

public class GeoGeometryTests
{
    private static GeoGeometry Square() => GeoGeometry.Polygon(
        new[] { new GeoPoint(0, 0), new GeoPoint(0, 2), new GeoPoint(2, 2), new GeoPoint(2, 0) },
        new[] { new GeoPoint(0.5, 0.5), new GeoPoint(0.5, 1.5), new GeoPoint(1.5, 1.5), new GeoPoint(1.5, 0.5) });

    [Fact]
    public void PolygonContainmentHonoursHoles()
    {
        var g = Square();
        Assert.True(g.Contains(new GeoPoint(0.25, 0.25)));
        Assert.False(g.Contains(new GeoPoint(1, 1)));
        Assert.False(g.Contains(new GeoPoint(3, 3)));
        Assert.Equal(0, g.DistanceTo(new GeoPoint(0.25, 0.25)));
        Assert.True(g.DistanceTo(new GeoPoint(3, 1)) > 100_000);
    }

    [Fact]
    public void AreaSubtractsHolesAndLengthCoversRings()
    {
        var g = Square();
        var outer = Geodesy.RingArea(new[] { new GeoPoint(0, 0), new GeoPoint(0, 2), new GeoPoint(2, 2), new GeoPoint(2, 0) });
        Assert.True(g.Area < outer && g.Area > outer * 0.7);
        Assert.True(g.Length > 800_000);
    }

    [Fact]
    public void CentroidOfEachKindIsInsideItsBounds()
    {
        var line = GeoGeometry.Line(new[] { new GeoPoint(0, 0), new GeoPoint(0, 1), new GeoPoint(0, 4) });
        Assert.InRange(line.Centroid.Longitude, 1.9, 2.1);
        Assert.Equal(1, Square().Centroid.Latitude, 6);
        var points = GeoGeometry.MultiPoint(new[] { new GeoPoint(0, 0), new GeoPoint(2, 4) });
        Assert.Equal(1, points.Centroid.Latitude, 6);
        Assert.Equal(2, points.Centroid.Longitude, 6);
    }

    [Fact]
    public void SimplifyDropsNearlyStraightVerticesAndKeepsCorners()
    {
        var path = new[] { new GeoPoint(0, 0), new GeoPoint(0.0000001, 0.5), new GeoPoint(0, 1), new GeoPoint(1, 1) };
        var simple = GeoGeometryOps.Simplify(path, 50);
        Assert.Equal(3, simple.Count);
        Assert.Equal(new GeoPoint(0, 1), simple[1]);
    }

    [Fact]
    public void ResampleProducesEvenSpacingAndKeepsEndPoints()
    {
        var path = new[] { new GeoPoint(0, 0), new GeoPoint(0, 0.1) };
        var total = Geodesy.PathLength(path);
        var points = GeoGeometryOps.Resample(path, total / 4);
        Assert.Equal(5, points.Count);
        Assert.Equal(path[1].Longitude, points[^1].Longitude, 6);
        Assert.Equal(total / 4, Geodesy.Distance(points[1], points[2]), 0);
    }

    [Fact]
    public void CircleHasRequestedRadius()
    {
        var c = new GeoPoint(30, 10);
        var circle = GeoGeometryOps.Circle(c, 5000);
        Assert.All(circle.Polygons[0][0], p => Assert.InRange(Geodesy.Distance(c, p), 4990, 5010));
        Assert.True(circle.Contains(c));
    }

    [Fact]
    public void GeoJsonRoundTripsGeometriesAndProperties()
    {
        var json = """
        {"type":"FeatureCollection","features":[
          {"type":"Feature","id":"w1","geometry":{"type":"Point","coordinates":[10.5,59.9]},"properties":{"name":"Well A","depth":3200.5,"active":true,"note":null}},
          {"type":"Feature","geometry":{"type":"LineString","coordinates":[[10,59],[11,60],[12,60.5]]},"properties":{"name":"Pipeline"}},
          {"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[0,0],[0,2],[2,2],[2,0],[0,0]],[[0.5,0.5],[0.5,1],[1,1],[1,0.5],[0.5,0.5]]]},"properties":{"name":"Block"}},
          {"type":"Feature","geometry":{"type":"MultiPolygon","coordinates":[[[[0,0],[1,0],[1,1],[0,0]]],[[[5,5],[6,5],[6,6],[5,5]]]]},"properties":{}}
        ]}
        """;
        var features = GeoJson.Parse(json);
        Assert.Equal(4, features.Count);
        Assert.Equal("w1", features[0].Id);
        Assert.Equal(59.9, features[0].Geometry.Points[0].Latitude, 6);
        Assert.True(features[0].TryGetNumber("depth", out var depth) && depth == 3200.5);
        Assert.Equal("Well A", features[0].Name);
        Assert.Equal(3, features[1].Geometry.Lines[0].Count);
        Assert.Equal(2, features[2].Geometry.Polygons[0].Count);
        Assert.Equal(2, features[3].Geometry.Polygons.Count);

        var again = GeoJson.Parse(GeoJson.ToJson(features));
        Assert.Equal(4, again.Count);
        Assert.Equal(features[2].Geometry.Area, again[2].Geometry.Area, 0);
        Assert.Equal("Pipeline", again[1].Name);
    }

    [Fact]
    public void GeoJsonIgnoresUnsupportedContent()
    {
        Assert.Empty(GeoJson.Parse("{\"type\":\"Feature\",\"geometry\":null,\"properties\":{}}"));
        Assert.Empty(GeoJson.Parse("[]"));
        Assert.Single(GeoJson.Parse("{\"type\":\"Point\",\"coordinates\":[1,2]}"));
    }
}

public class GeoSurfaceTests
{
    private static GeoGrid Cone() => GeoGrid.FromFunction(new GeoBounds(0, 0, 1, 1), 41, 41, p => 100 - 200 * Math.Sqrt((p.Latitude - 0.5) * (p.Latitude - 0.5) + (p.Longitude - 0.5) * (p.Longitude - 0.5)));

    [Fact]
    public void GridSamplesBilinearlyAndReportsGaps()
    {
        var grid = GeoGrid.FromFunction(new GeoBounds(0, 0, 10, 10), 11, 11, p => p.Latitude + 2 * p.Longitude);
        Assert.Equal(5 + 2 * 3.5, grid.Sample(new GeoPoint(5, 3.5))!.Value, 6);
        Assert.Null(grid.Sample(new GeoPoint(11, 3)));
        grid[2, 2] = double.NaN;
        Assert.Null(grid.Sample(new GeoPoint(2.5, 2.5)));
        Assert.True(grid.TryGetRange(out var min, out var max));
        Assert.Equal(0, min);
        Assert.Equal(30, max);
    }

    [Fact]
    public void InverseDistanceWeightingReproducesSamplesAndStaysInRange()
    {
        var samples = new[] { (new GeoPoint(0, 0), 10.0), (new GeoPoint(1, 1), 30.0), (new GeoPoint(0, 1), 20.0) };
        var grid = GeoGrid.FromSamples(samples, new GeoBounds(0, 0, 1, 1), 11, 11);
        Assert.Equal(10, grid[0, 0], 6);
        Assert.Equal(30, grid[10, 10], 6);
        Assert.True(grid.TryGetRange(out var min, out var max) && min >= 10 && max <= 30);
    }

    [Fact]
    public void NiceLevelsAreRoundAndInsideTheRange()
    {
        var levels = GeoContourGenerator.NiceLevels(12.3, 97.9, 8);
        Assert.All(levels, l => Assert.InRange(l, 12.3, 97.9));
        Assert.Equal(0, levels[0] % 10);
        Assert.InRange(levels.Count, 4, 10);
        Assert.Empty(GeoContourGenerator.NiceLevels(5, 5));
    }

    [Fact]
    public void ContoursOfACircularHillAreClosedRingsAtTheRightRadius()
    {
        var lines = GeoContourGenerator.Generate(Cone(), new[] { 50.0 });
        Assert.Single(lines);
        Assert.True(lines[0].IsClosed);
        var center = new GeoPoint(0.5, 0.5);
        foreach (var p in lines[0].Points)
        {
            var r = Math.Sqrt((p.Latitude - 0.5) * (p.Latitude - 0.5) + (p.Longitude - 0.5) * (p.Longitude - 0.5));
            Assert.InRange(r, 0.24, 0.26);
        }

        Assert.True(lines[0].Points.Count > 20);
        Assert.Empty(GeoContourGenerator.Generate(Cone(), new[] { 500.0 }));
    }

    [Fact]
    public void ContoursOfASlopeAreOpenAndOnePerLevel()
    {
        var grid = GeoGrid.FromFunction(new GeoBounds(0, 0, 1, 1), 21, 21, p => p.Latitude * 100);
        var lines = GeoContourGenerator.Generate(grid, new[] { 25.0, 50.0, 75.0 });
        Assert.Equal(3, lines.Count);
        Assert.All(lines, l => Assert.False(l.IsClosed));
        Assert.All(lines, l => Assert.All(l.Points, p => Assert.Equal(l.Level / 100, p.Latitude, 6)));
    }

    [Fact]
    public void SaddleCellsProduceTwoSegmentsWithoutCrossing()
    {
        var grid = new GeoGrid(new GeoBounds(0, 0, 1, 1), 2, 2);
        grid[0, 0] = 10; grid[1, 1] = 10; grid[1, 0] = 0; grid[0, 1] = 0;
        var lines = GeoContourGenerator.Generate(grid, new[] { 5.0 });
        Assert.Equal(2, lines.Count);
    }

    [Fact]
    public void RampsAndClassifiersCoverTheirRange()
    {
        var ramp = GeoColorRamps.Create(GeoColorRampKind.Spectrum, 0, 100);
        Assert.NotEqual(ramp.ColorAt(0), ramp.ColorAt(100));
        Assert.Equal(0, ramp.Minimum);
        Assert.Equal(100, ramp.Maximum);
        var eq = GeoClassifier.EqualInterval(0, 100, 4);
        Assert.Equal(new[] { 0.0, 25, 50, 75, 100 }, eq);
        Assert.Equal(0, GeoClassifier.ClassOf(0, eq));
        Assert.Equal(1, GeoClassifier.ClassOf(25.1, eq));
        Assert.Equal(3, GeoClassifier.ClassOf(500, eq));
        var q = GeoClassifier.Quantile(new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, 2);
        Assert.Equal(new[] { 1.0, 5, 9 }, q);
    }
}

public class GeoMapModelTests
{
    private static GeoVectorLayer Wells()
    {
        var layer = new GeoVectorLayer { Name = "Wells" };
        layer.Add(new GeoFeature(GeoGeometry.Point(29.0, -95.0)).With("name", "Alpha-1").With("status", "producing").With("rate", 120.0));
        layer.Add(new GeoFeature(GeoGeometry.Point(29.1, -95.1)).With("name", "Beta-2").With("status", "shut-in").With("rate", 0.0));
        layer.Add(new GeoFeature(GeoGeometry.Point(29.2, -95.2)).With("name", "Gamma-3").With("status", "producing").With("rate", 340.0));
        return layer;
    }

    [Fact]
    public void RenderersChooseSymbolsAndDescribeThemForTheLegend()
    {
        var layer = Wells();
        var unique = new GeoUniqueValueRenderer("status").Add("producing", new GeoSymbol(1, 2), "Producing").Add("shut-in", new GeoSymbol(3, 4));
        Assert.Equal(1, unique.GetSymbol(layer.Features[0]).FillArgb);
        Assert.Equal(3, unique.GetSymbol(layer.Features[1]).FillArgb);
        Assert.Equal(2, unique.LegendEntries.Count);
        Assert.Equal("Producing", unique.LegendEntries[0].Label);

        var grad = new GeoGraduatedRenderer("rate", GeoClassifier.EqualInterval(0, 400, 4), GeoColorRamps.Create(GeoColorRampKind.Heat, 0, 1), unit: "bbl/d");
        Assert.Equal(4, grad.LegendEntries.Count);
        Assert.NotEqual(grad.GetSymbol(layer.Features[0]).FillArgb, grad.GetSymbol(layer.Features[2]).FillArgb);
        Assert.Contains("bbl/d", grad.LegendEntries[0].Label);
        Assert.Equal(grad.MissingSymbol.FillArgb, grad.GetSymbol(new GeoFeature(GeoGeometry.Point(0, 0))).FillArgb);
    }

    [Fact]
    public void ModelKeepsLayerOrderExtentAndNotifies()
    {
        var model = new GeoMapModel();
        var changes = 0;
        model.Changed += (_, _) => changes++;
        var a = Wells();
        var b = new GeoVectorLayer { Name = "Roads" };
        b.Add(new GeoFeature(GeoGeometry.Line(new[] { new GeoPoint(28, -96), new GeoPoint(30, -94) })));
        model.AddLayer(a);
        model.AddLayer(b);
        model.MoveLayer(b, -1);
        Assert.Same(b, model.Layers[0]);
        var before = changes;
        a.IsVisible = false;
        a.Opacity = 0.5;
        Assert.Equal(before + 2, changes);
        Assert.True(model.Extent.Contains(new GeoPoint(29.5, -95)));
        Assert.True(model.RemoveLayer(a));
        Assert.False(model.RemoveLayer(a));
    }

    [Fact]
    public void HitTestAndSearchFindFeatures()
    {
        var model = new GeoMapModel();
        model.AddLayer(Wells());
        var hits = model.HitTest(new GeoPoint(29.1002, -95.1001), 100, 10);
        Assert.Single(hits);
        Assert.Equal("Beta-2", hits[0].Feature.Name);
        Assert.Empty(model.HitTest(new GeoPoint(40, -80), 1000, 10));
        model.Layers[0].IsVisible = false;
        Assert.Empty(model.HitTest(new GeoPoint(29.1, -95.1), 100, 10));
        Assert.Equal(2, model.Search("PRODUC").Count);
        Assert.Empty(model.Search(" "));
    }

    [Fact]
    public void LayersHideOutsideTheirZoomRange()
    {
        var layer = new GeoVectorLayer { MinZoom = 5, MaxZoom = 12 };
        Assert.False(layer.IsVisibleAtZoom(4));
        Assert.True(layer.IsVisibleAtZoom(8));
        Assert.False(layer.IsVisibleAtZoom(13));
    }

    [Fact]
    public void ClustersGroupNearbyPositions()
    {
        var pos = new[] { (10.0, 10.0), (12.0, 14.0), (200.0, 200.0), (15.0, 12.0) };
        var clusters = GeoClusterer.Cluster(pos, 40);
        Assert.Equal(2, clusters.Count);
        Assert.Equal(3, clusters.Max(c => c.Indices.Count));
    }

    [Fact]
    public void MeasureSessionTracksDistanceAndArea()
    {
        var s = new GeoMeasureSession();
        Assert.Contains("Click", s.Summary);
        s.Add(new GeoPoint(0, 0));
        s.Add(new GeoPoint(0, 0.01));
        Assert.InRange(s.Length, 1100, 1120);
        Assert.Equal(90, s.LastBearing!.Value, 3);
        Assert.StartsWith("Distance", s.Summary);
        s.Mode = GeoMeasureMode.Area;
        Assert.Contains("three", s.Summary);
        s.Add(new GeoPoint(0.01, 0.01));
        Assert.True(s.Area > 500_000);
        Assert.True(s.Perimeter > s.Length);
        Assert.StartsWith("Area", s.Summary);
        s.Undo();
        Assert.Equal(2, s.Points.Count);
        s.Clear();
        Assert.Empty(s.Points);
    }

    [Fact]
    public void SurfaceLayerProvidesContoursAndLegend()
    {
        var grid = GeoGrid.FromFunction(new GeoBounds(0, 0, 1, 1), 21, 21, p => p.Latitude * 100);
        var layer = new GeoSurfaceLayer(grid) { Unit = "m" };
        Assert.NotEmpty(layer.Contours);
        layer.ContourInterval = 25;
        Assert.Equal(5, layer.Levels.Count);
        Assert.True(layer.Contours.Count >= 3);
        Assert.Equal(6, layer.LegendEntries.Count);
        Assert.Contains("m", layer.LegendEntries[0].Label);
    }
}

public class WellModelTests
{
    private const string Las = """
        ~VERSION INFORMATION
        VERS.   2.0 : CWLS LOG ASCII STANDARD
        WRAP.   NO  : ONE LINE PER DEPTH STEP
        ~WELL INFORMATION
        STRT.M   1000.0 : START DEPTH
        STOP.M   1002.0 : STOP DEPTH
        STEP.M      0.5 : STEP
        NULL.    -999.25 : NULL VALUE
        WELL.    ALPHA-1 : WELL
        FLD .    NORTH   : FIELD
        ~CURVE INFORMATION
        DEPT.M           : DEPTH
        GR  .GAPI        : GAMMA RAY
        RT  .OHMM        : RESISTIVITY
        ~PARAMETER INFORMATION
        MUD .  WATER     : MUD TYPE
        ~A
        1000.0  45.0   2.0
        1000.5  50.0   3.0
        1001.0  -999.25 4.0
        1001.5  60.0  10.0
        1002.0  70.0  20.0
        """;

    [Fact]
    public void LasReaderParsesHeaderCurvesAndNulls()
    {
        var data = LasReader.Parse(Las);
        Assert.Equal("ALPHA-1", data.WellName);
        Assert.Equal("NORTH", data.Field);
        Assert.Equal(-999.25, data.NullValue);
        Assert.Equal(5, data.Depths.Length);
        Assert.Equal(2, data.Curves.Count);
        Assert.Equal("GAPI", data.Find("gr")!.Unit);
        Assert.True(double.IsNaN(data.Find("GR")!.Values[2]));
        Assert.Equal(1002, data.StopDepth);
        Assert.Equal(47.5, data.ValueAt(data.Find("GR")!, 1000.25), 6);
        Assert.True(double.IsNaN(data.ValueAt(data.Find("GR")!, 1000.75)));
        Assert.True(double.IsNaN(data.ValueAt(data.Find("GR")!, 900)));
        Assert.Empty(LasReader.Parse("nothing here").Curves);
    }

    [Fact]
    public void CurveStyleNormalizesLinearAndLogarithmicScales()
    {
        var lin = new WellLogCurveStyle("GR", 0, 0, 150);
        Assert.Equal(0.5, lin.Normalize(75), 6);
        var log = new WellLogCurveStyle("RT", 0, 0.2, 2000, true);
        Assert.Equal(0.0, log.Normalize(0.2), 6);
        Assert.Equal(1.0, log.Normalize(2000), 6);
        Assert.Equal(0.25, log.Normalize(2), 6);
        Assert.True(double.IsNaN(log.Normalize(-1)));
    }

    [Fact]
    public void MinimumCurvatureReproducesVerticalAndBuildSections()
    {
        var vertical = new WellTrajectory(new[] { new DeviationStation(0, 0, 0), new DeviationStation(1000, 0, 0) });
        Assert.Equal(1000, vertical.TotalVerticalDepth, 6);
        Assert.Equal(0, vertical.MaxDisplacement, 6);

        var tangent = new WellTrajectory(new[] { new DeviationStation(0, 90, 90), new DeviationStation(500, 90, 90) });
        Assert.Equal(500, tangent.Points[1].East, 6);
        Assert.Equal(0, tangent.Points[1].North, 6);
        Assert.Equal(0, tangent.TotalVerticalDepth, 6);

        // A 30 degrees per 100 m build to horizontal: radius = 180/pi/0.3 m.
        var build = new WellTrajectory(new[] { new DeviationStation(0, 0, 0), new DeviationStation(300, 90, 0) });
        var radius = 100 / (30 * Math.PI / 180);
        Assert.Equal(radius, build.TotalVerticalDepth, 2);
        Assert.Equal(radius, build.Points[1].North, 2);
        Assert.Equal(9, build.MaxDoglegSeverity, 6);
    }

    [Fact]
    public void TrajectoryInterpolatesAndProjectsToTheMap()
    {
        var well = new WellTrajectory(new[] { new DeviationStation(0, 0, 0), new DeviationStation(1000, 0, 0), new DeviationStation(2000, 60, 45) }, new GeoPoint(29, -95));
        var mid = well.At(1500)!;
        Assert.Equal(30, mid.InclinationDegrees, 6);
        Assert.InRange(mid.TrueVerticalDepth, 1000, 1500);
        Assert.True(well.MaxDisplacement > 0);
        var path = well.ToGeoPath();
        Assert.Equal(well.Points.Count, path.Count);
        Assert.Equal(29, path[0].Latitude, 8);
        Assert.True(path[^1].Latitude > 29 && path[^1].Longitude > -95);
        Assert.InRange(Geodesy.Distance(path[0], path[^1]), well.MaxDisplacement - 2, well.MaxDisplacement + 2);
        Assert.Equal(well.Points[^1].North, well.Points[^1].VerticalSection(0), 6);
        Assert.Empty(new WellTrajectory(Array.Empty<DeviationStation>()).Points);
    }

    [Fact]
    public void SchematicValidationFindsProblems()
    {
        var model = new WellboreSchematicModel { TotalDepth = 3000 };
        model.Components.Add(new WellboreComponent(WellboreComponentKind.Casing, 0, 500, 13.375, "Surface casing"));
        model.Components.Add(new WellboreComponent(WellboreComponentKind.Casing, 0, 3200, 9.625, "Production casing"));
        model.Components.Add(new WellboreComponent(WellboreComponentKind.Tubing, 0, 2800, 9.625, "Tubing"));
        model.Components.Add(new WellboreComponent(WellboreComponentKind.Perforations, 2900, 2700, 0));
        var issues = model.Validate();
        Assert.Contains(issues, i => i.Contains("below total depth"));
        Assert.Contains(issues, i => i.Contains("base is above top"));
        Assert.Equal(3, model.Strings.Count());
    }

    [Fact]
    public void ProfileSamplerFollowsRouteAndSummarisesClimb()
    {
        var grid = GeoGrid.FromFunction(new GeoBounds(0, 0, 1, 1), 21, 21, p => p.Latitude * 1000);
        var route = new[] { new GeoPoint(0.1, 0.5), new GeoPoint(0.5, 0.5), new GeoPoint(0.3, 0.5) };
        var samples = GeoProfileSampler.Along(route, grid, 40);
        Assert.InRange(samples.Count, 39, 42);
        Assert.Equal(0, samples[0].Distance);
        Assert.InRange(samples[^1].Distance, Geodesy.PathLength(route) - 5, Geodesy.PathLength(route) + 5);
        var (gain, loss, grade) = GeoProfileSampler.Statistics(samples);
        Assert.InRange(gain, 380, 420);
        Assert.InRange(loss, 180, 220);
        Assert.InRange(grade, 0.8, 1.2);
    }

    [Fact]
    public void OrientationStatsBinAndAverage()
    {
        var bins = GeoOrientationStats.Bin(new[] { 5.0, 355.0, 10.0, 90.0 }, 8, false);
        Assert.Equal(3, bins[0]);
        Assert.Equal(1, bins[2]);
        var both = GeoOrientationStats.Bin(new[] { 0.0 }, 8, true);
        Assert.Equal(1, both[0]);
        Assert.Equal(1, both[4]);
        var (mean, r) = GeoOrientationStats.Mean(new[] { 350.0, 10.0 });
        Assert.True(Math.Min(mean, 360 - mean) < 0.5);
        Assert.InRange(r, 0.98, 1.0);
        Assert.Equal(0, GeoOrientationStats.Mean(Array.Empty<double>()).Concentration);
    }

    [Fact]
    public void StandardLayoutBuildsTracksForTheCurvesFound()
    {
        var data = LasReader.Parse(Las);
        var tracks = WellLogLayouts.Standard(data);
        Assert.Equal(WellLogTrackKind.Depth, tracks[0].Kind);
        Assert.Contains(tracks, t => t.Curves.Any(c => c.Mnemonic == "GR"));
        Assert.Contains(tracks, t => t.Curves.Any(c => c.Mnemonic == "RT" && c.IsLogarithmic));
        Assert.Equal(3, tracks.Count);

        var full = new WellLogData { Depths = new[] { 1000.0, 1001.0 } };
        full.AddCurve("GR", "GAPI", new[] { 40.0, 50.0 });
        full.AddCurve("NPHI", "v/v", new[] { 0.2, 0.25 });
        full.AddCurve("RHOB", "g/cc", new[] { 2.3, 2.4 });
        var porosity = WellLogLayouts.Standard(full).Single(t => t.Title.StartsWith("Porosity"));
        var neutron = porosity.Curves.Single(c => c.Mnemonic == "NPHI");
        Assert.Equal(WellLogFill.BetweenCurves, neutron.Fill);
        Assert.Equal("RHOB", neutron.FillAgainst);
        Assert.True(neutron.Minimum > neutron.Maximum, "neutron porosity is drawn on a reversed scale");
        Assert.Empty(WellLogLayouts.Standard(new WellLogData()).Skip(1));
    }
    [Fact]
    public void SyntheticSeismicHasEnergyAtTheReflectorTimes()
    {
        var section = SeismicSection.Synthetic(20, 300, 4, new[] { (400.0, 2.0, 1.0), (800.0, 0.0, -0.8) }, noise: 0);
        Assert.Equal(20, section.TraceCount);
        Assert.Equal(300, section.SampleCount);
        Assert.True(section.MaxAbsolute > 0.5f);
        var trace0 = section.Traces[0];
        var atReflector = Math.Abs(trace0[100]);
        var away = Math.Abs(trace0[40]);
        Assert.True(atReflector > away * 5);
        Assert.Equal(4 * 299, section.EndValue, 6);
    }
}
