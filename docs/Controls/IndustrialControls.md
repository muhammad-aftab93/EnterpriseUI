# Industrial Controls

Controls for process-control and machine-operator screens: line and line parameter sets, loading tables, scanners, alarms. They are built on the shared `Chrome` / `EnterpriseControlBase` visual language, follow the active theme (light, dark and Windows high contrast), scale with DPI, and honor the system "animation effects" setting.

All logic (curves, matrices, loading geometry, thermal statistics, time windows, alarm queues, value parsing) lives in `EnterpriseUI.Editors.Industrial`. It has no UI dependency and is covered by unit tests. The controls are in `EnterpriseUI.WinForms` and only paint and handle input.

The runnable pages are under **Industrial & Geospatial** in the WinForms demo application (search for "industrial"). The Control Explorer in the TestDataGrid sample lists the controls too.

## Geospatial and subsurface controls

Maps with layers and contours, coordinates and measuring, well logs, wellbore diagrams, trajectories, seismic sections and rose diagrams for oil, gas, mining and utility work are part of this family and documented in [Geospatial and Subsurface Controls](GeospatialControls.md).

## What already existed

Operator screens also need ordinary building blocks. These were not duplicated; use the existing controls:

| Need | Control |
|---|---|
| Push, toggle, split and browse buttons | `EnterpriseButtonControl`, `EnterpriseToggleButtonControl`, `EnterpriseSplitButtonControl`, `EnterpriseBrowseBox` |
| Check box, radio button | `EnterpriseCheckControl` |
| Formatted labels and bullet lists | `EnterpriseLabelControl` (Markdown) |
| Collapsible sections, group and surface panels, scrolling | `EnterpriseCollapsiblePanelControl`, `EnterpriseGroupPanel`, `EnterpriseSurfacePanel`, `EnterpriseScrollPanel` |
| Tabs, trees, suggestion box | `EnterprisePageViewControl`, `EnterpriseTreeViewControl`, `EnterpriseAutoCompleteBoxControl` |
| Grids with paging, filter, master/detail | `EnterpriseDataGrid<T>` |
| Date and time entry | `EnterpriseDateOnlyPickerControl`, `EnterpriseTimeOnlyPickerControl`, `EnterpriseTimeSpanPickerControl` |
| Message, task and markup dialogs, overlays, splash screen | `EnterpriseMessageBox`, `EnterpriseTaskDialogForm`, `EnterpriseMarkupDialog`, `EnterpriseOverlay`, `EnterpriseSplashScreen` |
| Busy indicator, slider and range slider | `EnterpriseWaitingBarControl`, `EnterpriseTrackBarControl` |

## New controls

| Control | Summary |
|---|---|
| `EnterpriseValueBoxControl` | Value or text field: caption, unit, range with clamping, precision, arrow keys, wheel, drag to change, Escape to undo, modified marker, range graph, measurement mode |
| `EnterpriseValueComparisonControl` | Before and after value with an arrow; the after value is highlighted when it differs |
| `EnterpriseInfoGroupControl` | Titled group of description and value rows with units and a modified marker; rows or inline layout |
| `EnterpriseScalarValueControl` | One large auto-shrinking figure, or a list of key and value lines |
| `EnterpriseProfileEditorControl` | Editable curves and discrete profiles over labelled axes; preview mode; bitmap export |
| `EnterpriseCoefficientGridControl` | Coefficient matrix with heat colors, rubber-band selection, fixed cells, set bar, invert |
| `EnterpriseProfileGridControl` | Matrix of profiles by length and width category with per-cell editor and long-press copy |
| `EnterpriseLoadingTableControl` | Loading table with sensors and zones: drag, resize, nudge, distances, scan |
| `EnterpriseThermalImageControl` | Thermal image with palettes, geometric correction, layers, statistics, hover temperature |
| `EnterprisePaletteScaleControl` | Vertical palette scale with labels and a marker |
| `EnterpriseConveyorViewControl` | Plan view of rollers with loads |
| `EnterpriseCountdownBarControl` | Remaining-time number over a row of blocks, alarm color near the end |
| `EnterpriseStatusLampControl` | Lamp with caption, optional blinking |
| `EnterpriseDirectionIndicatorControl` | Animated arrow for the direction of a movement |
| `EnterpriseColorStripControl` | Colored strip along an edge or through the center |
| `EnterpriseDigitalClockControl` | Digital time with flashing separator and a date-changed event |
| `EnterpriseVisualizationGridControl` | Tiles of calculated visualizations in a row or a near-square grid |
| `EnterpriseItemSliderControl` | Slider of choices with an animated selector |
| `EnterpriseValueStripControl` | Ruler of numbers with the current value centered and a target mark |
| `EnterpriseSpanSliderControl` | Scale with two draggable handles |
| `EnterpriseTimeFilterControl` | Day, week, month, year and custom windows with back and forward |
| `EnterpriseAlarmDialog` | Operator dialog for a queue of notifications, warnings and alarms |

### Models

| Type | Purpose |
|---|---|
| `ProfileCurve`, `ProfileSet`, `ProfileAxis` | Points, point-count limits, value range, pinned ends, snapping, shifting, interpolation, validation; shared axes and an active curve |
| `CoefficientGridModel` | Integer grid with range, fixed cells, labels, rectangular selection, set and adjust, serialization |
| `LoadingTableModel`, `LoadingItem`, `LoadingScanSession` | Table geometry, sensors, move and resize with limits, distances, sensor hits, scan rows, pattern matrix |
| `ThermalImageProcessor`, `ThermalPalette` | Temperature matrix, statistics, coverage, bilinear rendering, viewing-angle correction, edge filter |
| `ValueFieldModel` | Parsing, range, precision, steps, undo, modified detection |
| `TimeFilterModel`, `ItemSelectorModel`, `ValueStripModel`, `CountdownBarModel`, `AlarmQueue` | State and rules of the matching controls |

## Value entry

```csharp
var top = new EnterpriseValueBoxControl
{
    Caption = "Top temperature", Unit = "°C", Minimum = 400, Maximum = 750,
    Precision = 0, ReferenceValue = 650, Value = 680, GrabChange = true, ShowRangeGraph = true
};
top.ValueChanged += (_, _) => Recalculate(top.Value);
```

- **Modes**: `Numeric` (editable), `ReadOnly`, `ReadOnlyText`, `Text`, `Measurement` (live reading, never focused).
- **Range**: values outside `Minimum`..`Maximum` are clamped, or rejected when `ClampToRange` is off (`InputRejected` is raised). While typing a value outside the range is only marked invalid; it is applied on Enter or when the field loses focus.
- **Steps**: Up and Down add `Step` (one unit of the last digit when 0), Ctrl or Page Up / Down take ten steps, the mouse wheel steps while the field has focus. With `GrabChange` dragging up or down changes the value: one step per 10 px, ten steps beyond 25 px.
- **Undo**: Escape restores the value from before the edit (`Undo()`).
- **Modified**: the text uses `ModifiedColor` (the warning color by default) while `Value` differs from `ReferenceValue`; `AcceptAsReference()` clears it.
- **Events**: `BeforeValueChanged` (cancel or replace the value), `ValueChanged`, `TextEdited`, `EnterPressed`, `InputRejected`, `EditStarted`, `EditCompleted`.
- **Other**: `PromptText`, `MaxLength`, `PasswordChar`, `SelectAllOnFocus`, `CommitOnEnterOnly`, `TextAlign`, `CaptionPosition` (left or top), `Nudge(steps)` for hardware trackballs.

`EnterpriseValueComparisonControl` pairs two boxes: `BeforeValue`, `AfterValue`, `UnitText`, `ReadOnlyMode`, `IsChanged`, `AfterValueChanged`, `EditStarted`, `EditCompleted`.

`EnterpriseInfoGroupControl` shows facts: `Init(title, descriptions...)`, `AddRow`, `SetValue(index or key, value, modified, unit)`, `Layout` (`Rows` or `Inline`), `UpperCaseTitle`, `AlternateRows`.

## Profiles

```csharp
var editor = new EnterpriseProfileEditorControl { Title = "Output over time" };
editor.Profiles.XAxis.Title = "Heating time"; editor.Profiles.XAxis.Unit = "%";
editor.Profiles.YAxis.Title = "Output";       editor.Profiles.YAxis.Unit = "%";
var top = editor.Profiles.Add(new ProfileCurve("Top") { MinPoints = 4, MaxPoints = 10, SnapX = 1 });
top.SetPoints(new[] { new ProfilePoint(0, 20), new ProfilePoint(30, 70), new ProfilePoint(70, 90), new ProfilePoint(100, 40) });
editor.GetStyle(0).Fill = true;
editor.CurveEdited += (_, e) => Save(e.CurveIndex);
```

- **Continuous curves** keep their points ordered and at least `MinSpacing` apart; the first and last point stay at the axis limits (`PinEnds`). **Discrete curves** (`SetValues`) have one value per slot and are drawn as bars with slot numbers.
- **Mouse**: drag a point, double-click empty space to add one, double-click a point to remove it. Clicking a point of another curve makes that curve active.
- **Keyboard**: Left and Right select a point, Up and Down move it (Shift = 5 steps), Ctrl+Left / Right move it in X, Insert or `+` adds, Delete or `-` removes, Page Up and Down shift the whole curve by `LevelStep`, Ctrl+Tab cycles the curves.
- **Validity**: a curve with too few or too many points, values out of range or unordered points gets a red border (`ProfileCurve.Validate()` lists the reasons).
- **Preview**: with `Preview = true` the control is a thumbnail that raises `Activated` when clicked or on Enter or Space, for opening a full editor. `GetBitmap(size)` renders the profile for reports.
- **Styles**: `GetStyle(i)` sets line color, thickness, dash style and area fill per curve; inactive curves are dimmed.

## Matrices

`EnterpriseCoefficientGridControl` edits a `CoefficientGridModel`: heat-colored cells (`LowColor`, `HighColor`), `RowLabels` and `ColumnLabels` as edge labels, fixed cells (`SetFixed`) for read-only positions, an `Inverted` flag, a set bar (`ShowSetBar`) with an optional Invert toggle (`ShowInvertToggle`). Drag to select a rectangle, Shift extends, Ctrl adds. Arrow keys move the cursor (Shift selects), Ctrl+A selects all, Space toggles a cell, Page Up and Down add or subtract one, Delete writes the minimum. Typing a digit moves to the set bar; Enter writes the value into all selected cells. `Model.Serialize()` and `Deserialize()` store the values as text.

`EnterpriseProfileGridControl` holds one `ProfileGridCell` per length and width category (a center curve, leading and trailing edge areas and output values, and an automatic mode). Click or press Enter on a cell to edit it; hold a cell for 1.5 seconds to enter copy mode, where the other cells are dimmed and clicking one copies the source cell into it; Escape ends copy mode. `Init(columnLabels, rowLabels)`, `CreateDefaults()`, `BeginEdit`, `EndEdit`, events `CellChanged`, `CellCopied`, `EditingChanged`, `CopyModeChanged`.

## Loading table

```csharp
var table = new EnterpriseLoadingTableControl();
table.SetMachineSize(2400, 4800);   // width and length in mm
table.SetSensorCount(10);
table.AddItem(1000, 1600);
table.ScanCompleted += (_, e) => Use(e.Result.ToMatrix(24));
```

- **Mouse**: select and drag a load; drag the edge arrows of the selected load to resize it. The selected load shows its distance to the nearest neighbour or table edge on each side and highlights the sensors that detect it (first and last sensor numbers are written beside the strip).
- **Keyboard**: arrows move the selected load 5 mm (Shift: 1 mm), Delete removes it, Page Down selects the next load.
- **Scan**: `ScanSensors()` pushes the load toward the sensor line and records the sensors that see it row by row (`ScanBatch` rows per tick). With `AutoScan` a scan also starts when a mouse or keyboard action leaves a front edge at the end of the table. `ScanInProgressChanged` and `ScanCompleted` report progress; `GeneratePatternMatrix(lines)` returns a [sensor, line] matrix; `GeneratePatternThumbnail(size)` returns a picture.
- **Options**: `ShowSensors`, `ShowZones` (top and bottom zone bands, `SetTopZoneCount`, `SetBottomZoneCount`, `ZoneColors`). With both off it is a plain layout planner, as in the room planner of the TestDataGrid sample.

## Thermal image

```csharp
var image = new EnterpriseThermalImageControl { ShowStatistics = true };
var scale = new EnterprisePaletteScaleControl { MinShownValue = 560, MaxShownValue = 700 };
image.LinkedScale = scale;
image.SetDimensions(2400, 4800);
image.SetMeasurement(temperatures);   // short[row, column]; 0 is background
image.AddLayer(new ThermalMeasurementGridLayer(3200, 2400, 4800));
```

`ThermalImageProcessor` scales the matrix bilinearly, applies the correction for the opening angle of the line scanner (`GeometricCorrection`, `ScanAngleDegrees`), trims edges next to the background where the temperature jumps more than `EdgeDelta` (`EdgeFilter`), ignores reflections above `RejectAbove` and colors with a `ThermalPalette` (`Normal` 580..680, `HighDynamic` for wide scans; `HighDynamicColorMode`). Statistics: `Minimum`, `Maximum`, `Average`, `Deviation75`, `CoveragePercent`, `CoverageAreaSquareMetres`, `FilteredAverage(rectangle)`, `TemperatureAt(x, y)`.

Layers implement `IThermalImageLayer`: `ThermalConveyorBackgroundLayer`, `ThermalArrowsBackgroundLayer`, `ThermalCalibrationLayer`, `ThermalMeasurementGridLayer` (every 500 mm), `ThermalReferenceLinesLayer`, `ThermalAnalysisLayer` (load boxes with mean and spread). Moving the pointer shows the temperature in a tooltip and on the linked color scale (`TemperatureHovered`).

## Indicators and selectors

| Control | Notes |
|---|---|
| `EnterprisePaletteScaleControl` | `Palette`, `HighDynamicColorMode`, `MinShownValue`, `MaxShownValue`, `ChosenValue` (red line), `LabelCount`, `Unit`; values outside the palette fade to dark |
| `EnterpriseConveyorViewControl` | `Mode` (`FrontToRear`, `LeftToRight`), `RollerWidth`, `RollerGap`, `RollerColor`, `ItemPositions`, `ItemSizes`, `ItemColors` (normalised 0..1) |
| `EnterpriseCountdownBarControl` | `Seconds`, `BlockCount`, `SecondsPerBlock`, `AlarmSeconds`, `NumberGap`; counts in any unit you choose (the lesson widget of the sample counts minutes) |
| `EnterpriseStatusLampControl` | `IsLit`, `ActiveColor`, `InactiveColor`, `LampSize`, `Text`, `TextOnLeft`, `Blink` |
| `EnterpriseDirectionIndicatorControl` | `ArrowDirection`, `Speed`, `Start()`, `Stop()` (the arrow leaves cleanly), `IsRunning` |
| `EnterpriseColorStripControl` | `IndicatorColor`, `LineWidth`, `LineAlignment` |
| `EnterpriseDigitalClockControl` | `Time`, `UseSystemTime`, `OffsetHours`, `ShowSeconds`, `ShowDate`, `FlickSeparator`, `DateChanged` |
| `EnterpriseItemSliderControl` | `SetItems`, `SelectedIndex`, `Orientation`, `ItemSize`, `SliderStyle`, `ShowFocus`, `ContentSearchByKeypress`, `AnimationOnClickEnabled`, cancelable `SelectedIndexChanging`, `SelectedIndexChanged` |
| `EnterpriseValueStripControl` | `Minimum`, `Maximum`, `Step`, `ShowSign`, `CurrentValue`, `TargetValue`, `ItemLength`, `ValueRequested` |
| `EnterpriseSpanSliderControl` | `Minimum`, `Maximum`, `StartValue`, `EndValue`, `DrawValueText`, `StartPointChanged`, `EndPointChanged`, `ScaleZero` |
| `EnterpriseTimeFilterControl` | `SelectedTimeSpan`, `RangeStart`, `RangeEnd`, `RangeStartLimit`, `SetCurrentTime`, `SetCustomRange`, `TimeFilterChanged`; weeks start on Monday, the window never reaches into the future, Custom opens a dialog for the start and the length |
| `EnterpriseScalarValueControl` | `Title`, `Values` or `SetValues`, `AutoShrinkText`, `MinFontSize`, `MaxFontSize` |
| `EnterpriseVisualizationGridControl` | `SetVisualizations(...)`: one row for up to three tiles, a near-square grid for more; `TileGap` |

## Alarms

```csharp
var queue = new AlarmQueue();
queue.Add(new AlarmMessage("Line 2 temperature", "Above the limit.", AlarmSeverity.Alarm, DateTime.Now, "E1042"));
using var dialog = new EnterpriseAlarmDialog(queue) { AcknowledgeInfoText = "Only supervisors may acknowledge." };
dialog.AcknowledgeClicked += (_, message) => Log(message);
dialog.ShowDialog(owner);
```

The dialog shows the severity icon, title, time and code, a scrolling message, `n / total` with previous and next buttons, and the Acknowledge button with an info line. Acknowledging removes the message and moves on; the dialog closes when the queue is empty (`CloseWhenEmpty`). `EnterpriseAlarmDialog.ShowMessage(owner, message)` shows a single message.

## Theming

Colors come from the active `ITheme` through `ControlColors`. Override with the color properties where offered (`ModifiedColor`, `ActiveColor`, `LowColor`, `HighColor`, ...); an empty color follows the theme. The loading table and the thermal image use a dark plate on purpose, as the equipment they show is dark.

## Accessibility

- Every control exposes a role, a name and a value (for example the profile editor reports "Top: 4 points, point 2 at 30 %, 70 %", the loading table reports the number of loads and the selected one, the time bar reports the remaining time and "alarm").
- All controls that take input are keyboard operable (see the sections above). A focus ring is drawn for keyboard focus.
- In Windows high contrast mode the controls use system colors.
- `RightToLeft` mirrors the matrix, profile editor, loading table, direction arrow, time bar and rollers view.
- Only MSAA is implemented; painted parts are not exposed as separate accessible children.

## Where it is used

The TestDataGrid sample uses the controls on real data: a grading policy dialog (value boxes, profile editor and weight matrix, feeding the course results report), a room planner on the loading table with a desk-capacity lamp, the lesson widget (time bar and lamp), an alert review with `EnterpriseAlarmDialog`, a period filter on the reports page and, with the geospatial controls, a campus and transport map (student homes, buildings, catchment rings, bus route).
