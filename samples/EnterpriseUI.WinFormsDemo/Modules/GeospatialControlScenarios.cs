using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using EnterpriseUI.Editors.Interactivity;
using EnterpriseUI.Editors.Industrial;
using EnterpriseUI.WinForms;

namespace EnterpriseUI.WinFormsDemo.Modules;

/// <summary>Workshop pages for the geospatial and subsurface controls: map workspace, surfaces and profiles, coordinates and measuring, well logs, wellbore and trajectories, seismic and orientation data.</summary>
public static class GeospatialControlScenarios
{
    public static IReadOnlyList<GridScenario> All { get; } = new List<GridScenario>
    {
        Overview(), Workspace(), Surface(), Coordinates(), WellLog(), Wellbore(), Seismic()
    };

    private static Panel Pane(DockStyle dock, int size = 0, int padding = 6)
    {
        var p = new Panel { Dock = dock, Padding = new Padding(padding) };
        if (dock is DockStyle.Left or DockStyle.Right) p.Width = size;
        else if (dock is DockStyle.Top or DockStyle.Bottom) p.Height = size;
        return p;
    }

    private static T Fill<T>(Control parent, T control) where T : Control
    {
        control.Dock = DockStyle.Fill;
        parent.Controls.Add(control);
        return control;
    }

    private static T Dock<T>(Control parent, T control, DockStyle dock, int size = 0) where T : Control
    {
        control.Dock = dock;
        if (size > 0) { if (dock is DockStyle.Left or DockStyle.Right) control.Width = size; else control.Height = size; }
        parent.Controls.Add(control);
        return control;
    }

    private static string Fmt(double v) => v.ToString("0.##", CultureInfo.CurrentCulture);

    // ---- overview ---------------------------------------------------------------------------------

    private static GridScenario Overview() => new()
    {
        Id = "geo-overview",
        Title = "Geospatial Controls - Overview and Equivalents",
        Description = "Maps, layers, contours, coordinates, measuring, well logs, wellbore diagrams, trajectories, seismic sections and rose diagrams for oil, gas, mining, utilities, environmental and infrastructure work. Existing controls are reused wherever they fit; the controls that were missing were added.",
        Features = new[] { "Interactive map with vector, surface and heat layers", "Layer list, legend, scale bar, compass, overview and coordinate bar", "Distance and area measuring, identify and search", "Contour maps from scattered data", "Well log, wellbore, trajectory, seismic and rose diagram controls", "Every control themed, DPI aware, keyboard operable and accessible" },
        Documentation = "Geographic information systems and subsurface tools share a set of building blocks: a map canvas with layers, a table of contents, a legend, scale and north indicators, an overview inset, coordinate readouts and conversion, measuring tools, feature identify, attribute tables, time and bookmark navigation and, in the energy industry, depth-based displays (well logs, wellbore schematics, deviation surveys, seismic sections and orientation plots). This page lists each block and the EnterpriseUI control that covers it. The models behind the controls (projections, geodesy, geometry, GeoJSON, contouring, log reading, minimum curvature) live in EnterpriseUI.Editors.Industrial and have no UI dependency.",
        Usage = "var view = new EnterpriseGeoViewControl { Dock = DockStyle.Fill };\nvar wells = new GeoVectorLayer { Name = \"Wells\", LabelField = \"name\" };\nwells.Add(new GeoFeature(GeoGeometry.Point(29.6, -95.4)).With(\"name\", \"W-001\"));\nview.Map.AddLayer(wells);\nview.ZoomToExtent();\n\nvar scale = new EnterpriseGeoScaleBarControl { View = view };",
        Api = "Geospatial controls -> EnterpriseGeoViewControl, EnterpriseGeoToolbarControl, EnterpriseGeoLayerListControl, EnterpriseGeoLegendControl, EnterpriseGeoScaleBarControl, EnterpriseGeoCompassControl, EnterpriseGeoOverviewControl, EnterpriseGeoCoordinateBarControl, EnterpriseGeoFeatureTableControl, EnterpriseElevationProfileControl, EnterpriseWellLogViewControl, EnterpriseWellboreSchematicControl, EnterpriseWellTrajectoryControl, EnterpriseSeismicSectionControl, EnterpriseRoseDiagramControl",
        Accessibility = "Every control exposes a name and a value, can be used from the keyboard (arrows pan or step, plus and minus zoom, Page Up and Page Down cycle items, Home fits everything) and follows the high contrast colors. Information drawn with color is also available as text in the identify popup, the legend and the coordinate bar.",
        Architecture = "Models: GeoPoint, GeoBounds, Geodesy, GeoProjection, GeoCoordinates, GeoGeometry, GeoFeature, GeoJson, GeoGrid, GeoContourGenerator, GeoMapModel and layers, WellLogData, LasReader, WellTrajectory, WellboreSchematicModel, SeismicSection. Controls only draw and handle input. Layers notify the map, the map notifies the view and every companion control that follows it.",
        Build = host =>
        {
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var label = new EnterpriseLabelControl { Location = new Point(0, 0), Size = new Size(1180, 1250), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, MarkupMode = LabelMarkupMode.Markdown, WordWrap = true, AutoEllipsis = false, Padding = new Padding(16) };
            scroll.Controls.Add(label);
            label.Text =
                "**Map canvas and layers**\n\n" +
                "- Map with pan, zoom, rotate, selection, hover and a callout: `EnterpriseGeoViewControl` (the older `EnterpriseMapControl` remains for simple marker maps)\n" +
                "- Vector layers (points, lines, polygons with holes), unique-value and graduated symbols, labels, clustering: `GeoVectorLayer`, `GeoUniqueValueRenderer`, `GeoGraduatedRenderer`\n" +
                "- Gridded surfaces with filled bands and contour lines, heat (density) layers, offline tile basemaps: `GeoSurfaceLayer`, `GeoHeatLayer`, `GeoFolderTileSource`\n" +
                "- Table of contents with visibility, opacity and order: `EnterpriseGeoLayerListControl`\n" +
                "- Legend: `EnterpriseGeoLegendControl`; attribute table: `EnterpriseGeoFeatureTableControl`; feature facts: existing `EnterpriseInfoGroupControl`\n\n" +
                "**Navigation, coordinates and measuring**\n\n" +
                "- Scale bar and ratio: `EnterpriseGeoScaleBarControl`; north arrow: `EnterpriseGeoCompassControl`; overview inset: `EnterpriseGeoOverviewControl`\n" +
                "- Coordinate readout in decimal degrees, degrees and minutes, degrees minutes seconds, UTM and web mercator, with go-to: `EnterpriseGeoCoordinateBarControl`, `GeoCoordinates`\n" +
                "- Distance and area measuring, units, tool strip: `EnterpriseGeoToolbarControl`, `GeoMeasureSession`\n" +
                "- Bookmarks, search, time filters: `GeoBookmark`, `GeoMapModel.Search`, existing `EnterpriseListViewControl`, `EnterpriseTimeFilterControl`, `EnterpriseSpanSliderControl`\n" +
                "- Basemap or layer gallery: existing `EnterpriseItemSliderControl`\n\n" +
                "**Energy and subsurface**\n\n" +
                "- Well log tracks with linear and logarithmic scales, fills, crossover, lithology, formation tops, cursor: `EnterpriseWellLogViewControl`, `LasReader`\n" +
                "- Wellbore schematic (casing, liner, tubing, packers, perforations, plugs, formations): `EnterpriseWellboreSchematicControl`\n" +
                "- Deviation survey, plan view and vertical section, dogleg colouring: `EnterpriseWellTrajectoryControl`, `WellTrajectory`\n" +
                "- Elevation or pipeline profile along a route, linked to the map: `EnterpriseElevationProfileControl`\n" +
                "- Seismic section with wiggle and variable density display and horizons: `EnterpriseSeismicSectionControl`\n" +
                "- Fracture, flow or wind direction statistics: `EnterpriseRoseDiagramControl`, `GeoOrientationStats`\n" +
                "- Production decline, cross plots and histograms: existing chart controls";
            host.Metric("Use the geospatial pages in this section to try each control.");
            return scroll;
        }
    };

    // ---- workspace --------------------------------------------------------------------------------

    private static GridScenario Workspace() => new()
    {
        Id = "geo-workspace",
        Title = "Map Workspace - Field Map with Layers, Legend and Attributes",
        Description = "A complete GIS workspace for an oil and gas field: licence blocks, pipelines, wells and facilities on a structure map. Switch layers, change opacity, cluster wells, identify features, measure, search and jump to bookmarks.",
        Features = new[] { "Layer list with visibility, opacity and order", "Legend from the layer symbols", "Scale bar, compass and overview inset", "Click to identify; Page Up and Page Down cycle through features", "Distance and area measuring", "Cluster points and heat layer", "Attribute table linked to the map", "Rotate with Ctrl+drag" },
        Documentation = "The map follows the pointer and keyboard: drag to pan, wheel to zoom at the cursor, Ctrl+drag to rotate, double click to zoom in, Home to fit the layers. Clicking a feature selects it and opens a callout with its attributes and geometry (length or area). The companion controls are plain controls whose View property points at the map; they update themselves, so a layout is just a set of docked controls.",
        Usage = "var view = new EnterpriseGeoViewControl { Map = field.Map };\nvar layers = new EnterpriseGeoLayerListControl { View = view };\nvar legend = new EnterpriseGeoLegendControl { View = view };\nvar overview = new EnterpriseGeoOverviewControl { View = view };\nview.SelectedFeatureChanged += (_, e) => ShowFacts(e.Feature);",
        Api = "EnterpriseGeoViewControl -> Map, Center, Zoom, Rotation, Tool, Units, CoordinateFormat, ShowGraticule, TileSource, SelectedFeature, ZoomToExtent(), ZoomToLayer(), ZoomToFeature(), GoTo(), SelectFeature(), AddBookmark(), SelectedFeatureChanged, ViewChanged, PointerMoved, MapClicked; EnterpriseGeoLayerListControl -> Map, SelectedLayer; EnterpriseGeoLegendControl -> Title, OnlyVisibleLayers; EnterpriseGeoFeatureTableControl -> Layer",
        Accessibility = "The map reports its centre, scale and layer count; the layer list exposes each layer as a check button; selection, zoom and measuring are all available from the keyboard.",
        Performance = "Surface fills are rendered into a cached half resolution bitmap that is rebuilt only when the view or layer changes; points are clustered by screen cell; polygons and lines outside the view are skipped.",
        Build = host =>
        {
            var data = GeoSampleData.CreateField();
            var root = new Panel { Dock = DockStyle.Fill };
            var view = new EnterpriseGeoViewControl { Map = data.Map, Name = "FieldMap" };
            var centre = Pane(DockStyle.Fill, padding: 4);
            Fill(centre, view);
            var table = Pane(DockStyle.Bottom, 150, 4);
            var featureTable = Fill(table, new EnterpriseGeoFeatureTableControl { View = view, Layer = data.Wells });
            var coords = Dock(centre, new EnterpriseGeoCoordinateBarControl { View = view }, DockStyle.Bottom, 34);
            var toolbar = Dock(centre, new EnterpriseGeoToolbarControl { View = view }, DockStyle.Top, 42);
            root.Controls.Add(centre);
            root.Controls.Add(table);

            var left = Pane(DockStyle.Left, 276, 4);
            var layers = Dock(left, new EnterpriseGeoLayerListControl { View = view }, DockStyle.Top, 208);
            var legend = Fill(left, new EnterpriseGeoLegendControl { View = view });
            left.Controls.SetChildIndex(legend, 0);
            var right = Pane(DockStyle.Right, 276, 4);
            var info = Fill(right, new EnterpriseInfoGroupControl());
            info.Init("Selection", "Nothing selected");
            var compassRow = Pane(DockStyle.Top, 84, 2);
            Fill(compassRow, new EnterpriseGeoScaleBarControl { View = view, FollowViewUnits = true, ShowPlate = true });
            Dock(compassRow, new EnterpriseGeoCompassControl { View = view }, DockStyle.Left, 82);
            var overview = Dock(right, new EnterpriseGeoOverviewControl { View = view }, DockStyle.Top, 176);
            right.Controls.Add(compassRow);
            right.Controls.SetChildIndex(info, 0);
            root.Controls.Add(right);
            root.Controls.Add(left);
            root.Controls.SetChildIndex(centre, 0);

            layers.SelectedLayerChanged += (_, _) =>
            {
                if (layers.SelectedLayer is GeoVectorLayer vl) featureTable.Layer = vl;
            };
            view.SelectedFeatureChanged += (_, e) =>
            {
                if (e.Feature == null) { info.Init("Selection", "Nothing selected"); return; }
                var rows = GeoFeatureInfo.Describe(e.Feature, view.Units, view.CoordinateFormat).Take(9).ToList();
                info.Init(e.Feature.Name, rows.Select(r => r.Name).ToArray());
                for (var i = 0; i < rows.Count; i++) info.SetValue(i, rows[i].Value);
                host.Log("Map.SelectedFeatureChanged", $"{e.Layer?.Name}: {e.Feature.Name}");
            };
            view.MapClicked += (_, e) => host.Log("Map.MapClicked", GeoCoordinates.Format(e.Location, GeoCoordinateFormat.DecimalDegrees, 4));
            view.AutoFit = true;

            host.Toggle("Graticule", true, v => view.ShowGraticule = v);
            host.Toggle("Cluster wells", false, v => { data.Wells.ClusterPoints = v; data.Wells.Refresh(); });
            host.Toggle("Heat layer", false, v => data.Heat.IsVisible = v);
            host.Toggle("Structure map", true, v => data.Structure.IsVisible = v);
            host.Combo("Bookmark:", data.Map.Bookmarks.Select(b => b.Name), data.Map.Bookmarks[0].Name, name => view.GoToBookmark(data.Map.Bookmarks.First(b => b.Name == name)));
            host.Button("Rotate +30°", () => view.Rotation += 30);
            host.Button("Find producing wells", () =>
            {
                var found = data.Map.Search("producing", 100);
                host.Metric($"{found.Count} features match 'producing'.");
                if (found.Count > 0) view.ZoomToBounds(GeoBounds.FromPoints(found.Select(f => f.Feature.Geometry.Centroid)).Expand(0.15));
            });
            host.Metric("Click a well, pipeline, block or facility; use the toolbar above the map to measure.");
            return root;
        }
    };

    // ---- surface ----------------------------------------------------------------------------------

    private static GridScenario Surface() => new()
    {
        Id = "geo-surface",
        Title = "Surface Map and Route Profile",
        Description = "A terrain surface with filled bands and labelled contour lines, and an elevation profile along a pipeline route. Hover the profile to see the matching spot on the map; click it to centre the map there.",
        Features = new[] { "Filled contour bands and isolines with index lines and labels", "Round contour levels or a fixed interval", "Six colour ramps", "Elevation profile with grade colouring and station markers", "Profile pointer is mirrored on the map", "Climb, descent and steepest grade summary" },
        Documentation = "GeoGrid holds regularly spaced values and can be filled from a function or by interpolating scattered samples (inverse distance weighting). GeoContourGenerator traces the isolines with marching squares and joins them into polylines. A GeoSurfaceLayer shows the grid as bands that follow the contour levels, with every fifth line drawn heavier and labelled. GeoProfileSampler samples a surface along a route; EnterpriseElevationProfileControl draws it and sets HighlightedLocation on the attached map.",
        Usage = "var grid = GeoGrid.FromSamples(samples, extent, 80, 80);\nvar layer = new GeoSurfaceLayer(grid) { Unit = \"m\", ContourInterval = 25 };\nvar profile = new EnterpriseElevationProfileControl { View = view };\nprofile.SetRoute(route, grid, 200);",
        Api = "GeoGrid -> FromFunction(), FromSamples(), Sample(); GeoContourGenerator -> Generate(), NiceLevels(); GeoSurfaceLayer -> Grid, Ramp, ContourInterval, ShowFill, ShowContours, LabelContours, MajorEvery, Unit; EnterpriseElevationProfileControl -> SetRoute(), SetProfile(), Stations, ColorByGrade, Units, LocationHovered",
        Accessibility = "The profile can be read with the arrow keys (Shift steps by ten samples) and exposes its length, climb, descent and steepest grade as text.",
        Build = host =>
        {
            var (grid, routes) = GeoSampleData.CreateTerrain();
            var map = new GeoMapModel();
            var surface = new GeoSurfaceLayer(grid) { Name = "Terrain", Unit = "m", ContourInterval = 25, Ramp = GeoColorRamps.Create(GeoColorRampKind.Elevation, 0, 1) };
            grid.TryGetRange(out var min, out var max);
            surface.Ramp = GeoColorRamps.Create(GeoColorRampKind.Elevation, min, max);
            var routeLayer = new GeoVectorLayer { Name = "Pipeline route", Renderer = new GeoSimpleRenderer(new GeoSymbol(unchecked((int)0xFFC0392B), unchecked((int)0xFFFFFFFF), 2.4f), "Pipeline"), IsSelectable = false };
            map.AddLayer(surface);
            map.AddLayer(routeLayer);
            var root = new Panel { Dock = DockStyle.Fill };
            var view = new EnterpriseGeoViewControl { Map = map, ShowGraticule = true };
            var profile = new EnterpriseElevationProfileControl { View = view, Height = 250 };
            var legend = new EnterpriseGeoLegendControl { View = view, Width = 210 };
            var centre = Pane(DockStyle.Fill, padding: 4);
            Fill(centre, view);
            Dock(centre, new EnterpriseGeoToolbarControl { View = view }, DockStyle.Top, 42);
            var bottom = Pane(DockStyle.Bottom, 258, 4);
            Fill(bottom, profile);
            var side = Pane(DockStyle.Right, 220, 4);
            Fill(side, legend);
            root.Controls.Add(centre);
            root.Controls.Add(bottom);
            root.Controls.Add(side);
            root.Controls.SetChildIndex(centre, 0);

            void ShowRoute(int index)
            {
                routeLayer.Features.Clear();
                var route = routes[index];
                routeLayer.Add(new GeoFeature(GeoGeometry.Line(route)).With("name", "Route " + (index + 1)));
                profile.Stations.Clear();
                var total = Geodesy.PathLength(route);
                for (var km = 10; km * 1000 < total; km += 10) profile.Stations.Add((km * 1000, "KP " + km));
                profile.SetRoute(route, grid, 220);
                var (gain, loss, grade) = GeoProfileSampler.Statistics(profile.Samples);
                host.Metric($"Route {index + 1}: {GeoUnits.FormatLength(total, GeoUnitSystem.Metric)}, climb {Fmt(gain)} m, descent {Fmt(loss)} m, steepest {Fmt(grade)} %");
            }

            ShowRoute(0);
            view.AutoFit = true;
            host.Combo("Route:", new[] { "Route 1", "Route 2", "Route 3" }, "Route 1", s => ShowRoute(int.Parse(s.Substring(6), CultureInfo.InvariantCulture) - 1));
            host.Combo("Colours:", Enum.GetNames(typeof(GeoColorRampKind)), "Elevation", s =>
            {
                var kind = (GeoColorRampKind)Enum.Parse(typeof(GeoColorRampKind), s);
                surface.Ramp = GeoColorRamps.Create(kind, min, max);
                surface.OnChanged();
            });
            host.Combo("Contour interval:", new[] { "Auto", "10", "25", "50", "100" }, "25", s => surface.ContourInterval = s == "Auto" ? 0 : double.Parse(s, CultureInfo.InvariantCulture));
            host.Toggle("Fill", true, v => { surface.ShowFill = v; surface.OnChanged(); });
            host.Toggle("Contours", true, v => { surface.ShowContours = v; surface.OnChanged(); });
            host.Toggle("Grade colours", true, v => profile.ColorByGrade = v);
            host.Button("Map units: next", () => { view.Units = (GeoUnitSystem)(((int)view.Units + 1) % 3); profile.Units = view.Units; });
            profile.LocationHovered += (_, e) => host.Metric("Profile pointer at " + GeoCoordinates.Format(e.Location, GeoCoordinateFormat.DecimalDegrees, 4));
            return root;
        }
    };

    // ---- coordinates ------------------------------------------------------------------------------

    private static GridScenario Coordinates() => new()
    {
        Id = "geo-coordinates",
        Title = "Coordinates, Measuring and Catchments",
        Description = "Read the pointer position in five notations, type any coordinate to jump there, measure distances and areas in metric, imperial or nautical units, save bookmarks and test which wells lie inside a circular catchment.",
        Features = new[] { "Decimal degrees, degrees and minutes, degrees minutes seconds, UTM and web mercator", "Type coordinates in any of those notations", "Great-circle distance, bearing and polygon area", "Bookmarks", "Circle catchment with point-in-polygon test" },
        Documentation = "GeoCoordinates formats and parses coordinates; GeoProjection converts to UTM and web mercator; Geodesy computes distances, bearings, destinations, midpoints and areas on a sphere. Press F2 or click the readout in the coordinate bar to type a position (for example 29.6, -95.4 or 29°36′N 95°24′W or 15R 267000 3275000). The measure tools collect vertices in a GeoMeasureSession; double click or Enter ends the measurement, Backspace removes the last point, Esc clears it.",
        Usage = "var vp = view.Viewport;\nvar utm = GeoProjection.ToUtm(new GeoPoint(29.6, -95.4));\nvar d = Geodesy.Distance(a, b);\nif (GeoCoordinates.TryParse(text, out var point)) view.GoTo(point, 12);\nvar catchment = GeoGeometryOps.Circle(center, 10_000);",
        Api = "GeoCoordinates -> Format(), TryParse(); GeoProjection -> ToUtm(), FromUtm(), ToWebMercator(), FromWebMercator(); Geodesy -> Distance(), Bearing(), Destination(), Midpoint(), RingArea(); GeoMeasureSession -> Mode, Add(), Undo(), Clear(), Length, Area, Perimeter, Summary; GeoGeometryOps -> Circle(), Simplify(), Resample(), PointInRing()",
        Accessibility = "The coordinate bar is a button with a menu: F4 opens the notation menu and F2 opens the go-to box. Measurements are available as text in the bar.",
        Build = host =>
        {
            var data = GeoSampleData.CreateField();
            data.Structure.IsVisible = false;
            data.Blocks.IsVisible = true;
            var catchments = new GeoVectorLayer { Name = "Catchments", IsSelectable = true, Renderer = new GeoSimpleRenderer(new GeoSymbol(unchecked((int)0xFFE74C3C), unchecked((int)0xFFFFFFFF), 2f), "10 km catchment") };
            data.Map.AddLayer(catchments);
            var root = new Panel { Dock = DockStyle.Fill };
            var view = new EnterpriseGeoViewControl { Map = data.Map, Tool = GeoTool.Navigate };
            var centre = Pane(DockStyle.Fill, padding: 4);
            Fill(centre, view);
            Dock(centre, new EnterpriseGeoCoordinateBarControl { View = view }, DockStyle.Bottom, 34);
            Dock(centre, new EnterpriseGeoToolbarControl { View = view }, DockStyle.Top, 42);
            var right = Pane(DockStyle.Right, 380, 4);
            var info = Fill(right, new EnterpriseInfoGroupControl());
            info.Init("Pointer position", "Decimal degrees", "Degrees, decimal minutes", "Degrees, minutes, seconds", "UTM", "Web mercator", "Distance to plant", "Bearing to plant");
            var bookmarks = Dock(right, new EnterpriseListViewControl { SelectionMode = ListSelectionMode.One, RowHeight = 28 }, DockStyle.Bottom, 190);
            bookmarks.AddColumn("Bookmark", 170);
            bookmarks.AddColumn("Zoom", 60);
            void LoadBookmarks()
            {
                bookmarks.Items.Clear();
                foreach (var b in data.Map.Bookmarks) bookmarks.Items.Add(new EnterpriseListViewItem(b.Name, b.Zoom.ToString("0.0", CultureInfo.CurrentCulture)) { Tag = b });
            }

            LoadBookmarks();
            bookmarks.ItemActivate += (_, item) => { if (item.Tag is GeoBookmark b) view.GoToBookmark(b); };
            root.Controls.Add(centre);
            root.Controls.Add(right);
            root.Controls.SetChildIndex(centre, 0);
            right.Controls.SetChildIndex(info, 0);
            view.AutoFit = true;

            var plant = data.Facilities.Features.First().Geometry.Points[0];
            view.PointerMoved += (_, e) =>
            {
                var p = e.Location;
                info.SetValue(0, GeoCoordinates.Format(p, GeoCoordinateFormat.DecimalDegrees));
                info.SetValue(1, GeoCoordinates.Format(p, GeoCoordinateFormat.DegreesDecimalMinutes, 4));
                info.SetValue(2, GeoCoordinates.Format(p, GeoCoordinateFormat.DegreesMinutesSeconds, 4));
                info.SetValue(3, GeoCoordinates.Format(p, GeoCoordinateFormat.Utm));
                info.SetValue(4, GeoCoordinates.Format(p, GeoCoordinateFormat.WebMercator));
                info.SetValue(5, GeoUnits.FormatLength(Geodesy.Distance(p, plant), view.Units));
                info.SetValue(6, Geodesy.Bearing(p, plant).ToString("0.0", CultureInfo.CurrentCulture) + "°");
            };
            view.MeasurementChanged += (_, _) => host.Metric(view.Measurement.Summary);

            host.Button("Add bookmark here", () => { view.AddBookmark("View " + (data.Map.Bookmarks.Count + 1)); LoadBookmarks(); });
            host.Button("10 km catchment at centre", () =>
            {
                var centreGeo = view.Center;
                var circle = GeoGeometryOps.Circle(centreGeo, 10_000);
                catchments.Add(new GeoFeature(circle).With("name", "Catchment " + (catchments.Features.Count + 1)).With("radius_km", 10));
                var inside = data.Wells.Features.Count(f => circle.Contains(f.Geometry.Points[0]));
                var producing = data.Wells.Features.Count(f => circle.Contains(f.Geometry.Points[0]) && f.GetText("status") == "Producing");
                host.Metric($"{inside} wells inside the 10 km catchment, {producing} producing.");
                host.Log("Catchment", $"{inside} wells inside");
            });
            host.Button("Clear catchments", () => { catchments.Features.Clear(); catchments.Refresh(); });
            host.Combo("Units:", Enum.GetNames(typeof(GeoUnitSystem)), "Metric", s => view.Units = (GeoUnitSystem)Enum.Parse(typeof(GeoUnitSystem), s));
            host.Metric("Choose a measure tool in the toolbar, then click the map. Press F2 in the coordinate bar to type a position.");
            return root;
        }
    };

    // ---- well log ---------------------------------------------------------------------------------

    private static GridScenario WellLog() => new()
    {
        Id = "geo-well-log",
        Title = "Well Log Viewer",
        Description = "A multi-track well log against depth: gamma ray and caliper, logarithmic resistivity, neutron and density with crossover shading, lithology and formation tops. Read values at the cursor depth, scroll, zoom and load log data from the common text exchange format.",
        Features = new[] { "Linear and logarithmic scales, reversed scales", "Fill to an edge, a baseline or between two curves with crossover colours", "Lithology track and formation tops", "Cursor with values in every track", "Gaps for missing data", "Reads log files in the common ASCII format" },
        Documentation = "WellLogData holds one depth column and any number of curves; LasReader.Parse reads the common text format (sections ~V, ~W, ~C, ~A) and turns the null value into gaps. WellLogLayouts.Standard builds default tracks from the mnemonics it finds (gamma ray, caliper, resistivity, density, neutron, sonic). The view is configured with tracks, each with curve styles: scale, colour, line, fill. Wheel scrolls, Ctrl+wheel zooms around the cursor, dragging pans, arrow keys scroll, plus and minus zoom.",
        Usage = "var log = LasReader.Parse(File.ReadAllText(path));\nvar view = new EnterpriseWellLogViewControl { Data = log };\nview.Formations.Add(new WellFormationTop(\"Marker A\", 1680));\nview.Lithology.Add(new WellLithologyInterval(1500, 1680, \"Shale\", 0xFF8A8F98));",
        Api = "EnterpriseWellLogViewControl -> Data, Tracks, Formations, Lithology, TopDepth, VisibleDepthSpan, CursorDepth, ShowCursor, ShowDepthRange(), CursorDepthChanged; WellLogTrackSpec -> Title, Kind, Width, ShowGrid, Curves; WellLogCurveStyle -> Mnemonic, ColorArgb, Minimum, Maximum, IsLogarithmic, Fill, FillAgainst, Baseline; LasReader -> Parse(); WellLogLayouts -> Standard()",
        Accessibility = "The cursor depth and the values of every curve at that depth are exposed as the control value; arrow keys move the visible interval.",
        Build = host =>
        {
            var (data, tops, lithology) = GeoSampleData.CreateWellLog();
            var las = GeoSampleData.ToLas(data);
            var parsed = LasReader.Parse(las);
            var view = new EnterpriseWellLogViewControl { Dock = DockStyle.Fill, Data = parsed };
            view.Tracks.Clear();
            view.Tracks.Add(new WellLogTrackSpec("Depth", WellLogTrackKind.Depth) { Width = 0.55, ShowGrid = false });
            var t1 = new WellLogTrackSpec("Gamma ray / caliper");
            t1.Curves.Add(new WellLogCurveStyle("GR", unchecked((int)0xFF2E8B57), 0, 150) { Fill = WellLogFill.ToLeftEdge, FillColorArgb = unchecked((int)0x552E8B57) });
            t1.Curves.Add(new WellLogCurveStyle("CALI", unchecked((int)0xFF7A4B21), 6, 16) { Dashed = true, LineWidth = 1.2f });
            var t2 = new WellLogTrackSpec("Resistivity");
            t2.Curves.Add(new WellLogCurveStyle("RT", unchecked((int)0xFFD42B1E), 0.2, 2000, logarithmic: true));
            var t3 = new WellLogTrackSpec("Neutron / density") { Width = 1.1 };
            t3.Curves.Add(new WellLogCurveStyle("NPHI", unchecked((int)0xFF1B6EC2), 0.45, -0.15) { Dashed = true, Fill = WellLogFill.BetweenCurves, FillAgainst = "RHOB", FillColorArgb = unchecked((int)0x77F2D530), FillColorBelowArgb = unchecked((int)0x66808080) });
            t3.Curves.Add(new WellLogCurveStyle("RHOB", unchecked((int)0xFFD42B1E), 1.95, 2.95));
            var lith = new WellLogTrackSpec("Lithology", WellLogTrackKind.Lithology) { Width = 0.9, ShowGrid = false };
            foreach (var t in new[] { t1, t2, t3, lith }) view.Tracks.Add(t);
            foreach (var l in lithology) view.Lithology.Add(l);
            foreach (var t in tops) view.Formations.Add(t);
            view.ShowDepthRange(1850, 2100);
            view.CursorDepthChanged += (_, _) => { if (view.CursorDepth is { } d) host.Metric($"Depth {Fmt(d)} m  ·  GR {Fmt(parsed.ValueAt(parsed.Find("GR")!, d))}  ·  RT {Fmt(parsed.ValueAt(parsed.Find("RT")!, d))}"); };

            host.Button("Show reservoir", () => view.ShowDepthRange(1880, 2080));
            host.Button("Show all", () => view.ShowDepthRange(parsed.StartDepth, parsed.StopDepth));
            host.Button("Zoom in", () => view.VisibleDepthSpan *= 0.7);
            host.Button("Zoom out", () => view.VisibleDepthSpan *= 1.4);
            host.Toggle("Cursor", true, v => view.ShowCursor = v);
            host.Toggle("Lithology track", true, v => { if (v) { if (!view.Tracks.Contains(lith)) view.Tracks.Add(lith); } else view.Tracks.Remove(lith); });
            host.Button("Auto layout from curves", () =>
            {
                view.Tracks.Clear();
                foreach (var t in WellLogLayouts.Standard(parsed)) view.Tracks.Add(t);
                host.Metric("Tracks built from the mnemonics found in the data.");
            });
            host.Metric($"Read back from the text format: {parsed.Curves.Count} curves, {parsed.Depths.Length} samples, {las.Length / 1024} KB of text. Scroll the wheel; hold Ctrl to zoom.");
            return view;
        }
    };

    // ---- wellbore ---------------------------------------------------------------------------------

    private static GridScenario Wellbore() => new()
    {
        Id = "geo-wellbore",
        Title = "Wellbore Schematic and Trajectory",
        Description = "The completion of a well drawn to scale next to the paths of three wells in plan view and vertical section, optionally coloured by dogleg severity.",
        Features = new[] { "Casing, liner and tubing strings drawn by diameter", "Packers, perforations, cement plugs and open hole", "Formation bands", "Labels that do not overlap", "Minimum curvature trajectories from deviation surveys", "Plan and section with matching scales", "Dogleg colouring and hover readout" },
        Documentation = "WellboreSchematicModel lists the components of a completion and checks them (components below total depth, casing strings of equal size). WellTrajectory converts a deviation survey (measured depth, inclination, azimuth) into true vertical depth, north and east offsets and dogleg severity with the minimum curvature method, and can convert the path to map coordinates.",
        Usage = "var well = new WellTrajectory(survey, wellheadLocation);\ntrajectoryView.Add(\"A-12\", well);\nvar map = well.ToGeoPath();\nvar problems = schematic.Model.Validate();",
        Api = "EnterpriseWellboreSchematicControl -> Model, SelectedComponent, DepthUnit, DiameterUnit; WellboreSchematicModel -> Components, Formations, TotalDepth, Validate(); EnterpriseWellTrajectoryControl -> Wells, Add(), ViewMode, SectionAzimuth, ColorByDogleg, DoglegLimit, EqualScale, SelectedWell; WellTrajectory -> Points, At(), ToGeoPath(), MaxDoglegSeverity, MaxDisplacement",
        Accessibility = "Components can be stepped through with the arrow keys; every component and path point has a text description in the tooltip.",
        Build = host =>
        {
            var (model, wells) = GeoSampleData.CreateWellbore();
            var root = new Panel { Dock = DockStyle.Fill };
            var schematic = new EnterpriseWellboreSchematicControl { Model = model };
            var trajectory = new EnterpriseWellTrajectoryControl();
            foreach (var w in wells) trajectory.Wells.Add(w);
            trajectory.SelectedWell = wells[0];
            var left = Pane(DockStyle.Left, 560, 4);
            Fill(left, schematic);
            var centre = Pane(DockStyle.Fill, padding: 4);
            Fill(centre, trajectory);
            root.Controls.Add(centre);
            root.Controls.Add(left);
            root.Controls.SetChildIndex(centre, 0);

            schematic.SelectedComponentChanged += (_, _) =>
            {
                if (schematic.SelectedComponent is { } c) host.Metric($"{(c.Label.Length > 0 ? c.Label : c.Kind.ToString())}: {c.TopDepth:0}–{c.BaseDepth:0} m, OD {c.OuterDiameter:0.###} in");
            };
            trajectory.SelectedWellChanged += (_, _) =>
            {
                if (trajectory.SelectedWell is { } w) host.Metric($"{w.Name}: total depth {Fmt(w.Trajectory.TotalMeasuredDepth)} m, TVD {Fmt(w.Trajectory.TotalVerticalDepth)} m, reach {Fmt(w.Trajectory.MaxDisplacement)} m, max dogleg {Fmt(w.Trajectory.MaxDoglegSeverity)}°/30 m");
            };
            host.Toggle("Colour by dogleg", false, v => trajectory.ColorByDogleg = v);
            host.Combo("View:", Enum.GetNames(typeof(WellTrajectoryViewMode)), "Both", s => trajectory.ViewMode = (WellTrajectoryViewMode)Enum.Parse(typeof(WellTrajectoryViewMode), s));
            host.Toggle("Equal scale", true, v => trajectory.EqualScale = v);
            host.Button("Check completion", () =>
            {
                var issues = model.Validate();
                host.Metric(issues.Count == 0 ? "No problems found in the completion." : string.Join("  ", issues));
            });
            host.Button("Add an invalid string", () =>
            {
                model.Components.Add(new WellboreComponent(WellboreComponentKind.Casing, 0, 3200, 9.625, "Extra casing"));
                schematic.RefreshModel();
                host.Metric(string.Join("  ", model.Validate()));
            });
            host.Metric("Click a component or a path. Hover the paths for measured depth, inclination, azimuth and dogleg.");
            return root;
        }
    };

    // ---- seismic ----------------------------------------------------------------------------------

    private static GridScenario Seismic() => new()
    {
        Id = "geo-seismic",
        Title = "Seismic Section and Rose Diagram",
        Description = "A synthetic seismic section with wiggle traces, variable density colour and picked horizons, next to a rose diagram of fracture strikes with the mean direction.",
        Features = new[] { "Wiggle, variable density or both", "Gain and clip, six colour ramps", "Horizons drawn over the section", "Cursor with trace, time and amplitude", "Scroll and zoom in time", "Rose diagram with bidirectional data, bin count and area proportional petals" },
        Documentation = "SeismicSection holds traces as arrays of samples with a sample interval; SeismicSection.Synthetic builds a test section from reflectors and a Ricker wavelet. EnterpriseSeismicSectionControl switches to variable density automatically when the traces are too close for wiggles. GeoOrientationStats counts directional data into bins and computes the circular mean and concentration R; EnterpriseRoseDiagramControl draws them.",
        Usage = "var section = new EnterpriseSeismicSectionControl { Section = loadedSection, DisplayMode = SeismicDisplayMode.WiggleOverDensity };\nsection.Horizons.Add(new SeismicHorizon(\"Top reservoir\", 0xFF2E9E5B, picks));\nrose.SetValues(strikes);",
        Api = "EnterpriseSeismicSectionControl -> Section, Horizons, DisplayMode, Palette, Gain, ClipLevel, TopValue; SeismicSection -> Traces, SampleInterval, Synthetic(); EnterpriseRoseDiagramControl -> SetValues(), BinCount, Bidirectional, AreaProportional, PetalColor, Title; GeoOrientationStats -> Bin(), Mean()",
        Accessibility = "The section reports its trace count and time range; the rose diagram reports the number of measurements, the mean direction and the concentration.",
        Build = host =>
        {
            var (section, horizons) = GeoSampleData.CreateSeismic();
            var root = new Panel { Dock = DockStyle.Fill };
            var seismic = new EnterpriseSeismicSectionControl { Section = section };
            foreach (var h in horizons) seismic.Horizons.Add(h);
            var rose = new EnterpriseRoseDiagramControl { Title = "Fracture strikes", Bidirectional = true };
            rose.SetValues(GeoSampleData.FractureStrikes());
            var right = Pane(DockStyle.Right, 360, 4);
            Fill(right, rose);
            var centre = Pane(DockStyle.Fill, padding: 4);
            Fill(centre, seismic);
            root.Controls.Add(centre);
            root.Controls.Add(right);
            root.Controls.SetChildIndex(centre, 0);

            host.Combo("Display:", Enum.GetNames(typeof(SeismicDisplayMode)), nameof(SeismicDisplayMode.WiggleOverDensity), s => seismic.DisplayMode = (SeismicDisplayMode)Enum.Parse(typeof(SeismicDisplayMode), s));
            host.Combo("Colours:", Enum.GetNames(typeof(GeoColorRampKind)), nameof(GeoColorRampKind.Diverging), s => seismic.Palette = (GeoColorRampKind)Enum.Parse(typeof(GeoColorRampKind), s));
            host.Button("Gain +", () => { seismic.Gain *= 1.4; host.Metric("Gain " + Fmt(seismic.Gain)); });
            host.Button("Gain −", () => { seismic.Gain /= 1.4; host.Metric("Gain " + Fmt(seismic.Gain)); });
            host.Toggle("Horizons", true, v => { seismic.Horizons.Clear(); if (v) foreach (var h in horizons) seismic.Horizons.Add(h); });
            host.Separator();
            host.Toggle("Bidirectional", true, v => rose.Bidirectional = v);
            host.Combo("Bins:", new[] { "12", "18", "36" }, "18", s => rose.BinCount = int.Parse(s, CultureInfo.InvariantCulture));
            var (mean, r) = GeoOrientationStats.Mean(GeoSampleData.FractureStrikes());
            host.Metric($"{section.TraceCount} traces, {section.SampleCount} samples at {section.SampleInterval} ms. Strikes: mean {Fmt(mean)}°, concentration {Fmt(r)}.");
            return root;
        }
    };
}
