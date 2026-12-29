# Geospatial and Subsurface Controls

Maps, layers, contours, coordinates, measuring, well logs, wellbore diagrams, deviation surveys, seismic sections and rose diagrams for oil, gas and petroleum work, mining, utilities, environmental monitoring, forestry, logistics and infrastructure. They belong to the **Industrial Controls** family and share its visual language: the `Chrome` / `EnterpriseControlBase` base, the active theme (light, dark and Windows high contrast), DPI scaling and `RightToLeft` mirroring of the user interface (maps themselves are never mirrored).

The logic is in `EnterpriseUI.Editors.Industrial` (folder `Geo`): projections, geodesy, geometry, GeoJSON, contouring, log reading, minimum curvature. It has no UI dependency and is covered by unit tests. The controls are in `EnterpriseUI.WinForms` (folder `Industrial/Geo`) and only paint and handle input.

The runnable pages are under **Industrial & Geospatial > Geospatial & Subsurface** in the WinForms demo application (pages starting with "Map Workspace", "Surface Map", "Coordinates", "Well Log", "Wellbore", "Seismic"; the first one is "Geospatial Controls - Overview and Equivalents"). The TestDataGrid sample uses them for a campus and transport map.

## What a geospatial application needs, and what covers it

Spatial applications (desktop GIS viewers, field and asset maps, subsurface interpretation tools) are built from the same blocks. This table lists each block and the EnterpriseUI control or type that covers it. Controls that already existed were reused, not duplicated; new controls were added only where a block was missing.

| Building block | EnterpriseUI |
|---|---|
| Map canvas: pan, zoom, rotate, selection, identify callout | `EnterpriseGeoViewControl` (new). The older `EnterpriseMapControl` stays for simple marker maps |
| Vector layers: points, lines, polygons with holes, labels, clustering | `GeoVectorLayer`, `GeoFeature`, `GeoGeometry` |
| Symbology: single, unique value, graduated classes | `GeoSimpleRenderer`, `GeoUniqueValueRenderer`, `GeoGraduatedRenderer`, `GeoClassifier` |
| Surface and contour maps, filled bands, labelled isolines | `GeoSurfaceLayer`, `GeoGrid`, `GeoContourGenerator` |
| Density (heat) layer | `GeoHeatLayer` |
| Basemap tiles (offline) | `IGeoTileSource`, `GeoFolderTileSource` |
| Table of contents: visibility, opacity, order | `EnterpriseGeoLayerListControl` (new) |
| Legend | `EnterpriseGeoLegendControl` (new) |
| Scale bar, north arrow, overview inset | `EnterpriseGeoScaleBarControl`, `EnterpriseGeoCompassControl`, `EnterpriseGeoOverviewControl` (new) |
| Coordinate readout, conversion and go-to | `EnterpriseGeoCoordinateBarControl` (new), `GeoCoordinates`, `GeoProjection` |
| Measure distance and area, units | `EnterpriseGeoToolbarControl` (new), `GeoMeasureSession`, `Geodesy`, `GeoUnits` |
| Attribute table | `EnterpriseGeoFeatureTableControl` (new, built on the existing `EnterpriseListViewControl`) |
| Feature facts and popups | the identify callout, `GeoFeatureInfo`, existing `EnterpriseInfoGroupControl` |
| Search, bookmarks, layer gallery, time slider | `GeoMapModel.Search`, `GeoBookmark`, existing `EnterpriseListViewControl`, `EnterpriseItemSliderControl`, `EnterpriseTimeFilterControl`, `EnterpriseSpanSliderControl` |
| Import and export of vector data | `GeoJson` |
| Routes, catchments, simplification, spatial tests | `GeoGeometryOps`, `GeoGeometry.Contains`, `GeoClusterer` |
| Elevation or pipeline profile | `EnterpriseElevationProfileControl` (new), `GeoProfileSampler` |
| Well log tracks, curves, fills, lithology, formation tops | `EnterpriseWellLogViewControl` (new), `WellLogData`, `LasReader`, `WellLogLayouts` |
| Completion (wellbore) diagram | `EnterpriseWellboreSchematicControl` (new), `WellboreSchematicModel` |
| Deviation survey, plan view and section | `EnterpriseWellTrajectoryControl` (new), `WellTrajectory` |
| Seismic section | `EnterpriseSeismicSectionControl` (new), `SeismicSection`, `SeismicHorizon` |
| Direction statistics (rose diagram) | `EnterpriseRoseDiagramControl` (new), `GeoOrientationStats` |
| Production decline, cross plots, histograms | existing chart controls |

## Controls

| Control | Summary |
|---|---|
| `EnterpriseGeoViewControl` | Interactive map with vector, surface and heat layers, tile basemap, graticule, pan, zoom at the cursor, rotation, selection, hover tooltip, identify callout, measuring, clustering, optional zoom buttons |
| `EnterpriseGeoToolbarControl` | Tool strip: select, measure distance, measure area, clear, zoom to all layers, units, graticule |
| `EnterpriseGeoLayerListControl` | Layers top to bottom with check box, symbol, name and opacity slider; reorder, zoom to layer |
| `EnterpriseGeoLegendControl` | Symbols and value classes of the visible layers |
| `EnterpriseGeoScaleBarControl` | Distance bar and ratio (1:25,000), metric, imperial or nautical |
| `EnterpriseGeoCompassControl` | North arrow that follows the rotation; click or Enter resets north; `Heading` without a map |
| `EnterpriseGeoOverviewControl` | All layers in miniature with the visible area; click or drag to move the map |
| `EnterpriseGeoCoordinateBarControl` | Pointer position in five notations, scale, zoom, measurement summary and a go-to box |
| `EnterpriseGeoFeatureTableControl` | Attribute table of a layer, synchronised with the selection |
| `EnterpriseElevationProfileControl` | Profile along a route with grade colours, stations, summary and a pointer mirrored on the map |
| `EnterpriseWellLogViewControl` | Multi-track log against depth with linear and logarithmic scales, fills, crossover, lithology, formation tops, cursor |
| `EnterpriseWellboreSchematicControl` | Casing, liner, tubing, packers, perforations, plugs and formations to scale |
| `EnterpriseWellTrajectoryControl` | Plan view and vertical section of well paths, dogleg colouring, hover readout |
| `EnterpriseSeismicSectionControl` | Wiggle and variable density display, horizons, gain and clip, cursor |
| `EnterpriseRoseDiagramControl` | Rose diagram with bidirectional binning, mean direction and concentration |

The companions (scale bar, compass, overview, coordinate bar, toolbar, layer list, legend, attribute table, elevation profile) derive from `EnterpriseGeoViewBoundControl`. Set `View` to the map and they follow it; no wiring code is needed. Layer list and legend can also be used with a `GeoMapModel` of their own (`Map` property).

## Map

```csharp
var field = new GeoVectorLayer { Name = "Wells", LabelField = "name", ClusterPoints = true,
    Renderer = new GeoUniqueValueRenderer("status")
        .Add("Producing", new GeoSymbol(unchecked((int)0xFF2E9E5B), unchecked((int)0xFFFFFFFF)), "Producing") };
field.Add(new GeoFeature(GeoGeometry.Point(29.6, -95.4)).With("name", "W-001").With("status", "Producing"));

var view = new EnterpriseGeoViewControl { Dock = DockStyle.Fill, AutoFit = true };
view.Map.AddLayer(field);
view.SelectedFeatureChanged += (_, e) => ShowFacts(e.Feature);
```

Colours in the models are ARGB integers, so the models need no drawing library.

Interaction: drag pans, the wheel zooms at the cursor, Ctrl+drag (or right-drag) rotates, double click zooms in, click selects the feature under the pointer (clusters zoom in). Keyboard: arrows pan (Shift for larger steps), plus and minus zoom, Home fits all layers, N resets north, Page Up and Page Down step through the selectable features, Esc clears the selection or the measurement. `AutoFit` keeps all layers in view while the control is resized or layers are added, until the view is moved by the user or by code. `SelectOnClick = false` turns clicks into pure position picks (`MapClicked`).

Layers are drawn from the bottom of `GeoMapModel.Layers` to the top. Every layer has `IsVisible`, `Opacity` and a zoom range (`MinZoom`, `MaxZoom`); `Changed` notifies the map, which notifies the view and every companion. Call `GeoVectorLayer.Refresh()` after changing `Features` directly (`Add` and `AddRange` do it for you).

### Layers

| Layer | Content |
|---|---|
| `GeoVectorLayer` | `Features` drawn with a renderer; `LabelField`, `ClusterPoints`, `ClusterRadius`, `IsSelectable` |
| `GeoSurfaceLayer` | `GeoGrid` shown as filled bands that follow the contour levels plus contour lines; `Ramp`, `ContourInterval` (0 = round levels), `ShowFill`, `ShowContours`, `LabelContours`, `MajorEvery` |
| `GeoHeatLayer` | Weighted points as a smooth density surface; `RadiusPixels`, `Ramp` |

Renderers: `GeoSimpleRenderer` (one symbol), `GeoUniqueValueRenderer` (one symbol per attribute value), `GeoGraduatedRenderer` (class breaks of a numeric attribute with a colour ramp; `GeoClassifier.EqualInterval` or `Quantile`). A `GeoSymbol` has fill and stroke colour, stroke width, size and a `GeoShape` (circle, square, diamond, triangle, cross). The legend is generated from the renderers.

Colour ramps: `GeoColorRamps.Create(kind, min, max)` with `Spectrum`, `Elevation`, `Heat`, `Depth`, `Gray`, `Diverging`; it returns a `ThermalPalette`, the same ramp type the thermal image uses.

### Tile basemaps

`EnterpriseGeoViewControl.TileSource` takes an `IGeoTileSource` (256 pixel web tiles: zoom, column, row). `GeoFolderTileSource` reads `{zoom}/{column}/{row}.png` from a folder, which covers offline basemaps. The library does not download tiles; implement the interface over any tile cache you license.

### Coordinates, projections and measuring

| Type | Purpose |
|---|---|
| `GeoPoint`, `GeoBounds` | Position in degrees; rectangle with union, expand and contains |
| `GeoViewport` | Centre, zoom (web map convention), rotation; `ToScreen`, `FromScreen`, `ZoomAt`, `Fit`, `MetersPerPixel`, `ScaleDenominator`, `VisibleBounds` |
| `GeoProjection` | Web mercator (`ToWebMercator`, `FromWebMercator`) and UTM (`ToUtm`, `FromUtm`, zone and band) on WGS 84 |
| `GeoCoordinates` | `Format` and `TryParse` for decimal degrees, degrees and decimal minutes, degrees minutes seconds (with N, S, E, W in any order), UTM and web mercator |
| `Geodesy` | Great-circle `Distance`, `Bearing`, `Destination`, `Midpoint`, `Interpolate`, `PathLength`, `RingArea`, `DistanceToPath` (mean earth radius; accuracy about 0.3 %) |
| `GeoUnits` | Metric, imperial and nautical formatting of lengths and areas, round scale bar lengths |
| `GeoMeasureSession` | Vertices, length, area, perimeter, last bearing and a summary text |

`GeoCoordinates.TryParse` accepts `40.4462, -79.9822`, `40.4462N 79.9822W`, `40°26'46.3"N 79°58'56.5"W`, `N 40 26.772, W 79 58.932` and `17N 589000 4477000`.

### Geometry and data

`GeoGeometry` is immutable: `Point`, `MultiPoint`, `Line`, `MultiLine`, `Polygon(outline, holes)`, `MultiPolygon`. It offers `Bounds`, `Centroid`, `Length`, `Area` (holes subtracted), `Contains` and `DistanceTo`. `GeoGeometryOps` adds `Circle` (catchments, exclusion zones), `Simplify` (Douglas-Peucker, tolerance in metres), `Resample` and `PointInRing`. `GeoJson.Parse` and `GeoJson.ToJson` read and write feature collections with points, lines, polygons and their multi-part forms and the feature properties. `GeoMapModel.HitTest` finds features near a position; `Search` finds features by attribute text.

### Surfaces and contours

```csharp
var grid = GeoGrid.FromSamples(samples, extent, 80, 80);   // inverse distance weighting
var layer = new GeoSurfaceLayer(grid) { Unit = "m", ContourInterval = 25 };
var lines = GeoContourGenerator.Generate(grid, GeoContourGenerator.NiceLevels(min, max, 10));
```

`GeoGrid` stores values on a regular lattice (row 0 is the southern edge); `Sample` interpolates bilinearly and reports gaps as `null`. Contours are traced with marching squares with saddle handling and joined into polylines (`GeoContourLine.IsClosed`).

### Elevation profile

`GeoProfileSampler.Along(route, grid, count)` samples a surface along a route; `Statistics` returns climb, descent and the steepest grade. `EnterpriseElevationProfileControl.SetRoute(route, grid)` draws it. With `View` set, hovering the profile marks the matching position on the map (`HighlightedLocation`) and a click centres the map there. `Stations` adds named positions along the route.

## Well log viewer

```csharp
var log = LasReader.Parse(File.ReadAllText(path));
var viewer = new EnterpriseWellLogViewControl { Data = log };          // tracks from WellLogLayouts.Standard
viewer.Formations.Add(new WellFormationTop("Marker A", 1680));
viewer.Lithology.Add(new WellLithologyInterval(1500, 1680, "Shale", unchecked((int)0xFF8A8F98)));
```

`LasReader` reads the common text exchange format (sections `~V`, `~W`, `~C`, `~A`, unwrapped); the null value becomes a gap. `WellLogLayouts.Standard` builds a depth track and gamma ray and caliper, logarithmic resistivity and porosity and density tracks from the mnemonics it finds. Custom layouts use `WellLogTrackSpec` and `WellLogCurveStyle`: scale (also reversed or logarithmic), colour, dash, and a fill: `ToLeftEdge`, `ToRightEdge`, `ToBaseline` or `BetweenCurves` with a colour above and below (neutron-density crossover). Wheel scrolls, Ctrl+wheel zooms around the cursor, dragging pans, arrows and Page Up or Page Down scroll, plus and minus zoom. The cursor line shows the depth and the value of each curve in each track.

## Wellbore schematic and trajectory

`WellboreSchematicModel` lists `WellboreComponent` items (casing, liner, tubing, open hole, packer, perforations, cement plug, bridge plug) with depths and diameters plus formation tops, and `Validate()` reports components below total depth or casing strings of equal size. `EnterpriseWellboreSchematicControl` draws them to scale with labels that do not overlap; click or the arrow keys select a component.

`WellTrajectory` converts a deviation survey (`DeviationStation`: measured depth, inclination, azimuth) with the minimum curvature method into true vertical depth, north and east offsets, dogleg severity per 30 length units and the displacement from the wellhead; `At(md)` interpolates, `ToGeoPath()` converts to map coordinates from the surface location. `EnterpriseWellTrajectoryControl` shows several wells in plan view (north up) and vertical section (the direction of the longest reach by default, or `SectionAzimuth`) with `ColorByDogleg`, hover readout and selection.

## Seismic section and rose diagram

`SeismicSection` holds traces (arrays of samples), the sample interval and the start value; `SeismicSection.Synthetic` builds a test section from reflectors and a Ricker wavelet. `EnterpriseSeismicSectionControl` offers `Wiggle`, `VariableDensity` or `WiggleOverDensity` (variable density only when the traces are too close for wiggles), `Gain`, `ClipLevel`, six colour ramps, `Horizons` (`SeismicHorizon`: one value per trace, `NaN` for gaps), scrolling and zooming in time and a cursor with trace, time and amplitude.

`GeoOrientationStats.Bin` counts directions into bins (optionally also at the opposite direction) and `Mean` returns the circular mean and the concentration R; `EnterpriseRoseDiagramControl.SetValues` draws them with petals whose area is proportional to the count.

## Theming

Colours come from the active `ITheme`. Map data colours (symbols, ramps, curve colours) are your data's colours and do not change with the theme; chrome, labels, plates and axes do. Text on the map sits on opaque plates so that it stays legible on busy content and when a control is rendered into a bitmap.

## Accessibility

- Every control exposes a role, a name and a value: the map reports its centre, scale, number of layers, the selection and the measurement; the layer list exposes each layer as a check button; the toolbar exposes its buttons as parts; the well log reports the depth interval and the cursor values; the elevation profile reports length, climb, descent and steepest grade; the rose diagram reports the number of measurements, mean direction and concentration.
- Everything that takes input works from the keyboard (see the sections above); a focus ring is drawn.
- In Windows high contrast mode the controls use the system colours.
- Information drawn in colour is also available as text: identify callout, legend, coordinate bar, tooltips.
- `RightToLeft` mirrors the user interface (zoom buttons, the layer list, depth and distance axes) and not the geography.
- Only MSAA is implemented; most painted parts are not separate accessible children.

## Performance

Surface fills are rendered into a cached bitmap at half resolution (a quarter while dragging) and rebuilt only when the view, the layer or the size changes. Points are clustered in screen cells. Features outside the visible area are skipped. The well log and seismic displays decimate samples to the pixel height. Heat layers use up to 6,000 points. For very large vector data sets build a spatial index or simplify with `GeoGeometryOps.Simplify` before adding the features.

## Limits

Distances and areas use a sphere; they are suitable for display and planning, not for surveying. Only the WGS 84 geographic, web mercator and UTM systems are built in; other projections have to be converted before the data is added. Maps crossing the antimeridian are not split. The library does not download map tiles and does not include map data.

## Where it is used

The TestDataGrid sample has a **Campus Map** page: the homes of the students, the buildings with today's lessons, catchment rings, a density layer, a rose diagram of the home directions and a bus route planned from the home positions with a k-means grouping (`CampusGeography.PlanRoute`). Home positions are recorded by selecting a student and clicking the map and are saved in the school settings; the campus position is a setting (Campus latitude and longitude).
