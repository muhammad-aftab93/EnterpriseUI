using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using EnterpriseUI.Editors.Interactivity;
using EnterpriseUI.Editors.Industrial;
using EnterpriseUI.WinForms;

namespace EnterpriseUI.WinFormsDemo.Modules;

/// <summary>Workshop pages for the industrial controls: process values, profiles, matrices, loading table, thermal image, indicators, selectors and operator dialogs.</summary>
public static class IndustrialControlScenarios
{
    public static IReadOnlyList<GridScenario> All { get; } = new List<GridScenario>
    {
        Overview(), Values(), Profiles(), Matrices(), ProfileGrid(), LoadingTable(), ThermalImage(), Indicators(), Selectors(), Dialogs(), ParameterEditor()
    }.Concat(GeospatialControlScenarios.All).ToList();

    private static FlowLayoutPanel Flow() => new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16), WrapContents = true };

    private static T Put<T>(FlowLayoutPanel panel, T control, bool breakAfter = false) where T : Control
    {
        control.Margin = new Padding(0, 0, 18, 14);
        panel.Controls.Add(control);
        if (breakAfter) panel.SetFlowBreak(control, true);
        return control;
    }

    private static Label Caption(FlowLayoutPanel panel, string text)
    {
        var label = new Label { Text = text, AutoSize = true, UseMnemonic = false, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Margin = new Padding(0, 8, 0, 6) };
        panel.Controls.Add(label);
        panel.SetFlowBreak(label, true);
        return label;
    }

    private static string Fmt(double v) => v.ToString("0.##", CultureInfo.CurrentCulture);

    // ---- 0. overview --------------------------------------------------------------------------

    private static GridScenario Overview() => new()
    {
        Id = "industrial-overview",
        Title = "Industrial Controls - Overview and Equivalents",
        Description = "Everything a process-control or machine operator screen needs, built from the existing EnterpriseUI controls plus the new industrial controls: value entry with units and ranges, editable profiles, coefficient matrices, a loading table with sensors, a thermal image, lamps, bars and selectors, and operator dialogs.",
        Features = new[] { "Existing controls reused where they fit", "New controls for profiles, matrices, loading table and thermal image", "Value entry with unit, range, undo and modified marker", "Operator dialogs with acknowledge", "Every control themed, DPI aware and keyboard operable" },
        Documentation = "Industrial screens combine a few dozen building blocks. This page lists each block and the EnterpriseUI control that covers it; the following pages show the new controls working. Controls that already existed (buttons, check boxes, tabs, trees, grids, date and time pickers, message boxes, overlays, waiting bars) are not duplicated.",
        Usage = "using EnterpriseUI.WinForms;\nusing EnterpriseUI.Editors.Industrial;\n\nvar field = new EnterpriseValueBoxControl { Caption = \"Top temperature\", Unit = \"°C\", Minimum = 400, Maximum = 750 };",
        Api = "Industrial controls -> EnterpriseValueBoxControl, EnterpriseValueComparisonControl, EnterpriseProfileEditorControl, EnterpriseCoefficientGridControl, EnterpriseProfileGridControl, EnterpriseLoadingTableControl, EnterpriseThermalImageControl, EnterprisePaletteScaleControl, EnterpriseConveyorViewControl, EnterpriseCountdownBarControl, EnterpriseStatusLampControl, EnterpriseDirectionIndicatorControl, EnterpriseColorStripControl, EnterpriseDigitalClockControl, EnterpriseScalarValueControl, EnterpriseVisualizationGridControl, EnterpriseInfoGroupControl, EnterpriseItemSliderControl, EnterpriseValueStripControl, EnterpriseSpanSliderControl, EnterpriseTimeFilterControl, EnterpriseAlarmDialog",
        Accessibility = "Every control exposes a name and value to screen readers, can be used with the keyboard alone and follows high contrast colors. Lamps and bars also expose their state as text, so color is never the only signal.",
        Architecture = "Models live in EnterpriseUI.Editors.Industrial (no UI dependency, unit tested); the WinForms controls only paint and handle input.",
        Build = host =>
        {
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var label = new EnterpriseLabelControl { Location = new Point(0, 0), Size = new Size(1180, 1000), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, MarkupMode = LabelMarkupMode.Markdown, WordWrap = true, AutoEllipsis = false, Padding = new Padding(16) };
            scroll.Controls.Add(label);
            label.Text =
                "**Existing controls**\n\n" +
                "- Push, toggle, split and browse buttons: `EnterpriseButtonControl`, `EnterpriseToggleButtonControl`, `EnterpriseSplitButtonControl`, `EnterpriseBrowseBox`\n" +
                "- Check box and radio button: `EnterpriseCheckControl`\n" +
                "- Formatted labels and bullet lists: `EnterpriseLabelControl` (Markdown)\n" +
                "- Collapsible sections and group panels: `EnterpriseCollapsiblePanelControl`, `EnterpriseGroupPanel`, `EnterpriseSurfacePanel`, `EnterpriseScrollPanel`\n" +
                "- Tabs, trees, suggestions, grids and paging: `EnterprisePageViewControl`, `EnterpriseTreeViewControl`, `EnterpriseAutoCompleteBoxControl`, `EnterpriseDataGrid<T>` (paging, filter, master detail)\n" +
                "- Date and time entry: `EnterpriseDateOnlyPickerControl`, `EnterpriseTimeOnlyPickerControl`, `EnterpriseTimeSpanPickerControl`\n" +
                "- Message, task and markup dialogs, overlays, splash screen: `EnterpriseMessageBox`, `EnterpriseTaskDialogForm`, `EnterpriseOverlay`, `EnterpriseSplashScreen`\n" +
                "- Busy indicators and sliders: `EnterpriseWaitingBarControl`, `EnterpriseTrackBarControl`\n\n" +
                "**New industrial controls**\n\n" +
                "- Value entry with unit, range, undo, drag to change and modified marker: `EnterpriseValueBoxControl`, `EnterpriseValueComparisonControl`\n" +
                "- Editable curves and discrete profiles with help grid: `EnterpriseProfileEditorControl`\n" +
                "- Coefficient matrices with rubber-band selection and a set bar: `EnterpriseCoefficientGridControl`\n" +
                "- Matrix of profiles with copy mode: `EnterpriseProfileGridControl`\n" +
                "- Loading table with draggable loads, distances, sensors and scan: `EnterpriseLoadingTableControl`\n" +
                "- Thermal image with palettes, layers and statistics, plus colour scale: `EnterpriseThermalImageControl`, `EnterprisePaletteScaleControl`\n" +
                "- Plant graphics and status: `EnterpriseConveyorViewControl`, `EnterpriseCountdownBarControl`, `EnterpriseStatusLampControl`, `EnterpriseDirectionIndicatorControl`, `EnterpriseColorStripControl`, `EnterpriseDigitalClockControl`, `EnterpriseScalarValueControl`, `EnterpriseInfoGroupControl`, `EnterpriseVisualizationGridControl`\n" +
                "- Selectors: `EnterpriseItemSliderControl`, `EnterpriseValueStripControl`, `EnterpriseSpanSliderControl`, `EnterpriseTimeFilterControl`\n" +
                "- Operator messages with acknowledge: `EnterpriseAlarmDialog`";
            host.Metric("Use the pages below the Industrial Controls node to try each control.");
            return scroll;
        }
    };

    // ---- 1. values ----------------------------------------------------------------------------

    private static GridScenario Values() => new()
    {
        Id = "industrial-values",
        Title = "ValueBox - Value Entry, Before/After and Info Groups",
        Description = "Numeric and text entry for process values: unit text, range with clamping, precision, arrow keys, mouse wheel and drag-to-change, Escape to undo, a modified marker against a reference value, a range graph, read-only and live measurement modes, before and after values, and titled groups of facts.",
        Features = new[] { "Unit, range, precision and step", "Clamp or reject out-of-range input", "Drag up or down to change", "Escape undoes, Enter commits", "Modified color against a reference", "Measurement and read-only modes", "Before and after values", "Info groups" },
        Documentation = "EnterpriseValueBoxControl paints its own text surface so that it looks the same in every theme. In Numeric mode every keystroke that forms a valid number inside the range is applied at once unless CommitOnEnterOnly is set; leaving the field or pressing Enter applies the final value and clamps it. ReferenceValue is the value that counts as unmodified, so a changed field is easy to spot.",
        Usage = "var temp = new EnterpriseValueBoxControl { Caption = \"Top temperature\", Unit = \"°C\", Minimum = 400, Maximum = 750, ReferenceValue = 650, Value = 680, GrabChange = true, ShowRangeGraph = true };\ntemp.ValueChanged += (_, _) => Save(temp.Value);",
        Api = "EnterpriseValueBoxControl -> Mode, Value, Text, Caption, Unit, Minimum, Maximum, Precision, Step, ClampToRange, PromptText, CommitOnEnterOnly, GrabChange, ShowRangeGraph, ReferenceValue, IsModified, BeforeValueChanged, ValueChanged, EnterPressed, InputRejected, Undo(), Nudge(); EnterpriseValueComparisonControl -> BeforeValue, AfterValue, UnitText, ReadOnlyMode; EnterpriseInfoGroupControl -> Title, Layout, Init, SetValue",
        Accessibility = "The field reports its caption, value and unit to screen readers and is read-only for assistive technology in the read-only modes. Arrow keys step the value; Ctrl or Page keys step by ten.",
        Build = host =>
        {
            var panel = Flow();
            Caption(panel, "Editable values - type, press Up or Down, use the wheel, or drag up and down over the number");
            var top = Put(panel, new EnterpriseValueBoxControl { Caption = "Top temperature", CaptionWidth = 130, Unit = "°C", Minimum = 400, Maximum = 750, ReferenceValue = 650, Value = 680, GrabChange = true, ShowRangeGraph = true, Width = 300 });
            top.ValueChanged += (_, _) => host.Log("ValueBox.ValueChanged", $"Top temperature = {Fmt(top.Value)} (modified: {top.IsModified})");
            var time = Put(panel, new EnterpriseValueBoxControl { Caption = "Heating time", CaptionWidth = 130, Unit = "s", Minimum = 0, Maximum = 300, Precision = 1, Step = 0.5, CommitOnEnterOnly = true, Value = 62.5, Width = 300 }, true);
            time.EnterPressed += (_, _) => host.Log("ValueBox.EnterPressed", Fmt(time.Value));
            var factor = Put(panel, new EnterpriseValueBoxControl { Caption = "Correction factor", CaptionWidth = 130, Minimum = 0, Maximum = 1, Precision = 2, Value = 0.85, TextAlign = HorizontalAlignment.Right, Width = 300 });
            factor.InputRejected += (_, _) => host.Log("ValueBox.InputRejected", "Not a number");
            var strict = Put(panel, new EnterpriseValueBoxControl { Caption = "Strict (reject)", CaptionWidth = 130, Minimum = 10, Maximum = 20, ClampToRange = false, Value = 15, Unit = "bar", Width = 300 }, true);
            strict.InputRejected += (_, _) => host.Log("ValueBox.InputRejected", "Outside 10..20, value restored");
            Put(panel, new EnterpriseValueBoxControl { Mode = ValueBoxMode.Text, Caption = "Parameter set name", CaptionWidth = 130, PromptText = "Enter a name", Width = 300 });
            Put(panel, new EnterpriseValueBoxControl { Mode = ValueBoxMode.Text, Caption = "Password", CaptionWidth = 90, PasswordChar = '•', Text = "secret", Width = 220 }, true);
            var live = Put(panel, new EnterpriseValueBoxControl { Mode = ValueBoxMode.Measurement, Caption = "Line 1 temperature", CaptionWidth = 150, Unit = "°C", Precision = 1, Value = 652.4, Width = 300 });
            Put(panel, new EnterpriseValueBoxControl { Mode = ValueBoxMode.ReadOnly, Caption = "Batch", CaptionWidth = 60, Value = 4711, Width = 160 }, true);
            Put(panel, new EnterpriseValueBoxControl { Caption = "Caption above", CaptionPosition = ValueBoxCaptionPosition.Top, Unit = "mm", Minimum = 0, Maximum = 5000, Value = 2400, Width = 220, Height = 52 }, true);

            Caption(panel, "Before and after");
            var distribution = Put(panel, new EnterpriseValueComparisonControl { Caption = "Distribution", UnitText = "%", Minimum = 0, Maximum = 100, BeforeValue = 40, AfterValue = 40, Width = 420 }, true);
            distribution.AfterValueChanged += (_, _) => host.Log("BeforeAfter.AfterValueChanged", $"{Fmt(distribution.BeforeValue)} -> {Fmt(distribution.AfterValue)}");

            Caption(panel, "Info groups");
            var info = Put(panel, new EnterpriseInfoGroupControl { Width = 300, Height = 170 });
            info.Init("Parameter set", "Parameter set ID", "Thickness", "Material", "Mode");
            info.SetValue(0, "1042");
            info.SetValue(1, "6", unit: "mm");
            info.SetValue(2, "Low-E");
            info.SetValue(3, "Automatic", modified: true);
            var inline = Put(panel, new EnterpriseInfoGroupControl { Layout = InfoGroupLayout.Inline, Width = 420, Height = 90 });
            inline.Init("Batch", "Load", "Items", "Coverage");
            inline.SetValue(0, "2 / 4");
            inline.SetValue(1, "7");
            inline.SetValue(2, "64", unit: "%");
            var scalar = Put(panel, new EnterpriseScalarValueControl { Width = 300, Height = 110 }, true);
            scalar.SetValues(new[] { new KeyValuePair<string, string>("Heating time", "62 s") });

            var rng = new Random(7);
            var timer = new System.Windows.Forms.Timer { Interval = 700 };
            timer.Tick += (_, _) => live.Value = Math.Round(Math.Clamp(live.Value + (rng.NextDouble() - 0.5) * 4, 600, 700), 1);
            timer.Start();
            panel.Disposed += (_, _) => timer.Dispose();

            host.Button("Mark all as saved", () => { top.AcceptAsReference(); time.AcceptAsReference(); factor.AcceptAsReference(); host.Metric("Reference values updated; the modified marker is cleared."); });
            host.Button("Change top temperature", () => top.Value = 700);
            host.Button("Undo edit in top field", () => top.Undo());
            host.Toggle("Read-only distribution", false, v => distribution.ReadOnlyMode = v);
            host.Metric("Top temperature starts modified (680 against a reference of 650).");
            return panel;
        }
    };

    // ---- 2. profiles --------------------------------------------------------------------------

    private static ProfileCurve OutputCurve(string name, params (double x, double y)[] points)
    {
        var curve = new ProfileCurve(name) { MinX = 0, MaxX = 100, MinY = 0, MaxY = 100, MinPoints = 2, MaxPoints = 12, MinSpacing = 2, SnapX = 1, SnapY = 1 };
        curve.SetPoints(points.Select(p => new ProfilePoint(p.x, p.y)));
        return curve;
    }

    private static GridScenario Profiles() => new()
    {
        Id = "industrial-profile-editor",
        Title = "ProfileEditor - Curves and Discrete Profiles",
        Description = "Editable profiles: curves over time or position with movable points, and discrete profiles with one value per zone. Several curves share the axes, the active one can be switched, shifted up and down in steps and extended or reduced within the point limits.",
        Features = new[] { "Drag points, double-click to add or remove", "Keyboard editing", "Add and remove within limits", "Level shift by a step", "Several curves, one active", "Discrete bar profiles", "Help grid with labels and units", "Invalid curves get a red border", "Compact preview mode" },
        Documentation = "EnterpriseProfileEditorControl edits a ProfileSet. The model (ProfileCurve) keeps points ordered and apart, pins the first and last point, enforces the minimum and maximum point count and clamps values to the axis range, so the control cannot produce an invalid curve by mouse alone; a curve built in code can still be invalid and is then shown with a red border. In Preview mode the control is a small thumbnail that raises Activated, which a form can use to open the full editor.",
        Usage = "var editor = new EnterpriseProfileEditorControl();\nvar top = new ProfileCurve(\"Top\") { MinPoints = 2, MaxPoints = 12 };\ntop.SetPoints(new[] { new ProfilePoint(0, 20), new ProfilePoint(100, 40) });\neditor.Profiles.Add(top);\neditor.CurveEdited += (_, e) => Save(editor.ActiveCurve);",
        Api = "EnterpriseProfileEditorControl -> Profiles (XAxis, YAxis, Curves, ActiveIndex), Editable, Preview, ShowGrid, LevelStep, SelectedPoint, AddPoint(), RemoveSelectedPoint(), ShiftActiveCurve(), GetBitmap(), SetStyle(), CurveEdited, SelectedPointChanged, ActiveCurveChanged, Activated; ProfileCurve -> Points, MinPoints, MaxPoints, TryAdd, TryRemove, TryMove, Shift, ValueAt, Validate",
        Accessibility = "Left and Right select points, Up and Down change the value (Shift for 5), Ctrl+Left and Ctrl+Right move a point in time, Insert and Delete add and remove points, Page Up and Page Down shift the whole curve, Ctrl+Tab switches the curve. The selected point and the curve state are announced as the control value.",
        Build = host =>
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(12) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 42));

            var output = new EnterpriseProfileEditorControl { Dock = DockStyle.Fill, Title = "Output over time" };
            output.Profiles.XAxis.Title = "Heating time";
            output.Profiles.YAxis.Title = "Output";
            var top = output.Profiles.Add(OutputCurve("Top", (0, 20), (25, 70), (60, 90), (100, 40)));
            var bottom = output.Profiles.Add(OutputCurve("Bottom", (0, 10), (30, 50), (70, 60), (100, 30)));
            output.SetStyle(1, new ProfileCurveStyle { LineColor = Color.FromArgb(230, 170, 30), Dash = DashStyle.Dash });
            output.SetStyle(0, new ProfileCurveStyle { Fill = true });
            output.CurveEdited += (_, e) => host.Metric($"{output.ActiveCurve?.Name}: {output.ActiveCurve?.Count} points | {(output.Profiles.IsValid ? "valid" : "INVALID")}");
            output.ActiveCurveChanged += (_, _) => host.Log("ProfileEditor.ActiveCurve", output.ActiveCurve?.Name ?? string.Empty);
            root.Controls.Add(output, 0, 0);

            var offsets = new EnterpriseProfileEditorControl { Dock = DockStyle.Fill, Title = "Position offset (discrete)" };
            var offset = new ProfileCurve("Offset") { MinY = -20, MaxY = 20, MinPoints = 2, MaxPoints = 12, SnapY = 1 };
            offset.SetValues(new double[] { 0, 4, 8, 6, 2, -3, -6, -2 });
            offsets.Profiles.Add(offset);
            offsets.Profiles.XAxis.Title = "Zone";
            offsets.Profiles.XAxis.Unit = string.Empty;
            offsets.Profiles.YAxis.Title = "Offset";
            offsets.Profiles.YAxis.Unit = "°C";
            offsets.Profiles.YAxis.Minimum = -20;
            offsets.Profiles.YAxis.Maximum = 20;
            offsets.Profiles.YAxis.LabelStep = 10;
            offsets.Profiles.YAxis.MinorStep = 2;
            offsets.LevelStep = 2;
            root.Controls.Add(offsets, 1, 0);

            var previews = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoScroll = true };
            for (var i = 0; i < 4; i++)
            {
                var preview = new EnterpriseProfileEditorControl { Preview = true, Size = new Size(180, 100), Margin = new Padding(6) };
                preview.Profiles.Add(OutputCurve($"Line {i + 1}", (0, 10 + i * 5), (30 + i * 5, 60 + i * 8), (70, 80 - i * 5), (100, 20 + i * 10)));
                preview.SetStyle(0, new ProfileCurveStyle { Fill = true });
                var number = i + 1;
                preview.Activated += (_, _) => host.Log("ProfileEditor.PreviewActivated", $"Line {number} opened");
                previews.Controls.Add(preview);
            }

            root.Controls.Add(previews, 0, 1);
            var invalid = new EnterpriseProfileEditorControl { Dock = DockStyle.Fill, Title = "Invalid curve", Preview = false, Editable = false };
            var bad = new ProfileCurve("Broken") { MinPoints = 3, MaxPoints = 6 };
            bad.SetPoints(new[] { new ProfilePoint(0, 20), new ProfilePoint(100, 80) });
            invalid.Profiles.Add(bad);
            root.Controls.Add(invalid, 1, 1);

            host.Button("Use top curve", () => output.Profiles.ActiveIndex = 0);
            host.Button("Use bottom curve", () => output.Profiles.ActiveIndex = 1);
            host.Button("Add point", () => host.Metric(output.AddPoint() ? $"Point added ({output.ActiveCurve?.Count})" : "Point limit reached"));
            host.Button("Remove selected point", () => host.Metric(output.RemoveSelectedPoint() ? $"Point removed ({output.ActiveCurve?.Count})" : "Select a removable point first (the end points are fixed)"));
            host.Button("Level +5", () => output.ShiftActiveCurve(1));
            host.Button("Level -5", () => output.ShiftActiveCurve(-1));
            host.Button("Offsets: add zone", () => offsets.AddPoint());
            host.Toggle("Fill top curve", true, v => { output.GetStyle(0).Fill = v; output.Invalidate(); });
            host.Metric("Drag a point, double-click to add or remove one, or use the keyboard.");
            _ = top;
            _ = bottom;
            return root;
        }
    };

    // ---- 3. matrices ---------------------------------------------------------------------------

    private static CoefficientGridModel BuildMatrix(string kind)
    {
        var rng = new Random(11);
        CoefficientGridModel m;
        switch (kind)
        {
            case "Control coefficients (10 x 7)":
                m = new CoefficientGridModel(10, 7) { MinValue = 0, MaxValue = 100 };
                for (var r = 0; r < 10; r++) m.RowLabels[r] = $"{(r + 1) * 10}%";
                for (var c = 0; c < 7; c++) m.ColumnLabels[c] = $"V{c + 1}";
                for (var r = 0; r < 10; r++) for (var c = 0; c < 7; c++) m[r, c] = Math.Clamp(30 + r * 5 + c * 4 + rng.Next(-5, 6), 0, 100);
                return m;
            case "Zone pattern (14 x 24)":
                m = new CoefficientGridModel(14, 24) { MinValue = 0, MaxValue = 1 };
                for (var r = 0; r < 14; r++) m.RowLabels[r] = r % 2 == 0 ? $"{r * 50}" : string.Empty;
                for (var c = 0; c < 24; c++) m.ColumnLabels[c] = c % 4 == 0 ? $"{c * 25}" : string.Empty;
                for (var r = 0; r < 14; r++) for (var c = 0; c < 24; c++)
                    {
                        if (r == 6 || r == 7 || c == 11 || c == 12) { m.SetFixed(r, c, true); continue; }
                        m[r, c] = (r + c) % 3 == 0 ? 1 : 0;
                    }
                return m;
            case "Sensor offsets (7 x 12)":
                m = new CoefficientGridModel(7, 12) { MinValue = -20, MaxValue = 20 };
                for (var r = 0; r < 7; r++) m.RowLabels[r] = $"TC{r + 1}";
                for (var c = 0; c < 12; c++) m.ColumnLabels[c] = $"{(c + 1) * 200}";
                for (var r = 0; r < 7; r++) for (var c = 0; c < 12; c++) m[r, c] = rng.Next(-8, 9);
                return m;
            default:
                m = new CoefficientGridModel(7, 12) { MinValue = 0, MaxValue = 100 };
                for (var r = 0; r < 7; r++) m.RowLabels[r] = $"H{r + 1}";
                for (var c = 0; c < 12; c++) m.ColumnLabels[c] = $"{(c + 1) * 200}";
                for (var r = 0; r < 7; r++) for (var c = 0; c < 12; c++) m[r, c] = Math.Clamp(40 + (int)(40 * Math.Sin((c + r) / 3.0)) + rng.Next(-5, 6), 0, 100);
                return m;
        }
    }

    private static GridScenario Matrices() => new()
    {
        Id = "industrial-matrix",
        Title = "CoefficientGrid - Coefficient Matrices",
        Description = "A grid of integer coefficients with heat colors, edge labels, fixed cells, rubber-band, Shift and Ctrl selection and a set bar that writes one value into all selected cells. Used for output, temperature offset, control and zone-pattern patterns.",
        Features = new[] { "Rubber-band, Shift and Ctrl selection", "Keyboard navigation and Ctrl+A", "Set bar and typing a digit jumps to it", "Fixed cells", "Edge labels", "Invert toggle", "Range clamping", "Serialization to text" },
        Documentation = "EnterpriseCoefficientGridControl edits a CoefficientGridModel. The model owns the values, the selection, the value range and the fixed cells; the control paints them and turns mouse and keyboard input into model calls. Typing a digit anywhere in the control focuses the set bar, Enter applies the value to the selection and PageUp or PageDown step the selected cells.",
        Usage = "var model = new CoefficientGridModel(7, 12) { MinValue = 0, MaxValue = 100 };\nvar matrix = new EnterpriseCoefficientGridControl(model) { ShowInvertToggle = true };\nmatrix.ValueChanged += (_, e) => Save(e.Row, e.Column, e.Value);\nvar text = model.Serialize();",
        Api = "EnterpriseCoefficientGridControl -> Model, ShowSetBar, ShowInvertToggle, ShowValues, CellSize, LowColor, HighColor, ApplySetValue(), ValueChanged, SelectionChanged; CoefficientGridModel -> Rows, Columns, MinValue, MaxValue, RowLabels, ColumnLabels, SetFixed, SelectRange, SetSelected, AdjustSelected, Serialize, Deserialize",
        Accessibility = "Arrow keys move the cell cursor, Shift extends the selection, Space toggles a cell, Ctrl+A selects all and Escape clears. The state is announced as rows, columns and selected cells.",
        Build = host =>
        {
            var matrix = new EnterpriseCoefficientGridControl(BuildMatrix("Output (7 x 12)")) { Dock = DockStyle.Fill, ShowInvertToggle = true };
            void Wire()
            {
                matrix.Model.SelectionChanged += (_, _) => host.Metric($"{matrix.Model.Selection.Count} cells selected");
            }

            Wire();
            matrix.ValueChanged += (_, e) => host.Log("CoefficientGrid.ValueChanged", $"[{e.Row},{e.Column}] = {e.Value}");
            host.Combo("Data:", new[] { "Output (7 x 12)", "Sensor offsets (7 x 12)", "Control coefficients (10 x 7)", "Zone pattern (14 x 24)" }, "Output (7 x 12)", v =>
            {
                matrix.Model = BuildMatrix(v);
                matrix.SetValueBox.Minimum = matrix.Model.MinValue;
                matrix.SetValueBox.Maximum = matrix.Model.MaxValue;
                Wire();
            });
            host.Button("Select all", () => matrix.Model.SelectAll());
            host.Button("Clear selection", () => matrix.Model.ClearSelection());
            host.Button("Fill with minimum", () => matrix.Model.Fill(matrix.Model.MinValue));
            host.Button("Show as text", () => host.Metric(matrix.Model.Serialize().Replace(";", " | ")));
            host.Toggle("Show values", true, v => matrix.ShowValues = v);
            host.Metric("Drag over cells to select, type a number and press Enter to set them.");
            return matrix;
        }
    };

    // ---- 4. profile matrix --------------------------------------------------------------------

    private static GridScenario ProfileGrid() => new()
    {
        Id = "industrial-profile-matrix",
        Title = "ProfileGrid - Profiles per Load Size",
        Description = "A matrix of profiles: columns are length categories, rows are width categories. Click a cell to edit its profile points, edge areas, edge output and automatic mode. Hold a cell for 1.5 seconds to copy its settings to other cells.",
        Features = new[] { "Mini profile per cell", "Inline editor with add and remove points", "Edge area and output values", "Automatic mode", "Copy mode by long press", "Keyboard operation" },
        Documentation = "EnterpriseProfileGridControl keeps one ProfileGridCell per category pair. Each cell starts with the default profile (0,0), (20,100), (80,100), (100,0) and edge areas of 10. Opening a cell shows an editor panel with an EnterpriseProfileEditorControl and four value boxes; copy mode dims every cell except the source so a click on a dimmed cell pastes the settings.",
        Usage = "var matrix = new EnterpriseProfileGridControl();\nmatrix.Init(new[] { \"<= 1000 mm\", \"> 1000 mm\" }, new[] { \"<= 1600 mm\", \"> 1600 mm\" });\nmatrix.CellChanged += (_, e) => Save(e.Row, e.Column, e.Cell);",
        Api = "EnterpriseProfileGridControl -> Init, CreateDefaults, this[row, column], BeginEdit, EndEdit, IsEditing, IsCopyMode, CellChanged, EditingChanged, CopyModeChanged, CellCopied; ProfileGridCell -> Center, LeadingEdgeArea, TrailingEdgeArea, LeadingEdgeOutput, TrailingEdgeOutput, AutoMode",
        Accessibility = "Arrow keys move between cells, Enter or Space opens the editor, Ctrl+Space starts copy mode and Escape leaves editing or copy mode.",
        Build = host =>
        {
            var matrix = new EnterpriseProfileGridControl { Dock = DockStyle.Fill };
            matrix.CellChanged += (_, e) => host.Metric($"Cell {matrix.RowLabels[e.Row]} × {matrix.ColumnLabels[e.Column]}: {e.Cell.Center.Count} points, lead {Fmt(e.Cell.LeadingEdgeArea)}%, trail {Fmt(e.Cell.TrailingEdgeArea)}%{(e.Cell.AutoMode ? ", auto" : string.Empty)}");
            matrix.EditingChanged += (_, editing) => host.Log("ProfileGrid.Editing", editing ? "opened" : "closed");
            matrix.CopyModeChanged += (_, on) => host.Log("ProfileGrid.CopyMode", on ? "on" : "off");
            matrix.CellCopied += (_, e) => host.Log("ProfileGrid.Copied", $"to row {e.Row + 1}, column {e.Column + 1}");
            host.Button("Reset all to defaults", () => matrix.CreateDefaults());
            host.Button("Edit first cell", () => matrix.BeginEdit(0, 0));
            host.Button("Close editor", () => matrix.EndEdit());
            host.Metric("Click a cell to edit it; hold a cell for 1.5 s to copy it.");
            return matrix;
        }
    };

    // ---- 5. loading table ---------------------------------------------------------------------

    private static GridScenario LoadingTable() => new()
    {
        Id = "industrial-loading-table",
        Title = "LoadingTable - Loads, Sensors and Scan",
        Description = "A plan view of a loading table: add loads, drag them, resize them by their edges, delete them and nudge them with the keyboard. The selected load shows its distances to the neighbours and table edges and the sensors that detect it. A scan pushes the load toward the sensor line and produces a sensor pattern and a thumbnail.",
        Features = new[] { "Drag, resize, delete and nudge loads", "Distances to neighbours and edges", "Sensor line with detecting sensors highlighted", "Top and bottom zone segments", "Automatic scan at the end of the table", "Animated scan with fading hits", "Pattern matrix and thumbnail output" },
        Documentation = "EnterpriseLoadingTableControl paints a LoadingTableModel: width across the table, length along it, all in millimetres. Moving or resizing keeps the load on the table. When a load's front edge reaches the end of the table and AutoScan is on, the scan starts by itself; ScanCompleted delivers the sensor rows, which GeneratePatternMatrix turns into a sensors-by-lines matrix.",
        Usage = "var table = new EnterpriseLoadingTableControl();\ntable.SetMachineSize(2400, 4800);\ntable.SetSensorCount(10);\ntable.AddItem(1200, 1600);\ntable.ScanCompleted += (_, e) => Use(table.GeneratePatternMatrix(30));",
        Api = "EnterpriseLoadingTableControl -> Model, AddItem, ClearItems, RemoveSelected, SetMachineSize, SetSensorCount, SetTopZoneCount, SetBottomZoneCount, ScanSensors, GeneratePatternMatrix, GeneratePatternThumbnail, AutoScan, LoadLengthMm, SelectionChanged, ItemChanged, ItemRemoved, ScanInProgressChanged, ScanCompleted",
        Accessibility = "Arrow keys move the selected load by 5 mm (Shift: 1 mm), Delete removes it and Page Down selects the next load. The loads and the selected one are announced as the control value.",
        Build = host =>
        {
            var root = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
            var table = new EnterpriseLoadingTableControl { Dock = DockStyle.Fill };
            var thumb = new PictureBox { Dock = DockStyle.Right, Width = 220, SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(8) };
            root.Controls.Add(table);
            root.Controls.Add(thumb);
            var counter = 0;
            var sizes = new (double w, double l)[] { (1200, 1800), (800, 1400), (1000, 2200), (600, 900) };
            table.AddItem(1000, 1600);
            table.Model.Move(table.Model.Items[0], 200, 400);
            table.SelectionChanged += (_, e) => host.Metric(e.Item == null ? "No load selected" : $"Selected {e.Item.Width:0} × {e.Item.Length:0} mm, sensors {string.Join(", ", table.Model.SensorsHitting(e.Item).Select(s => s + 1))}");
            table.ItemChanged += (_, e) => host.Log("LoadingTable.ItemChanged", e.Item == null ? string.Empty : $"x {e.Item.X:0}, y {e.Item.Y:0}, {e.Item.Width:0} × {e.Item.Length:0}");
            table.ScanInProgressChanged += (_, on) => host.Log("LoadingTable.Scan", on ? "started" : "finished");
            table.ScanCompleted += (_, e) =>
            {
                var matrix = table.GeneratePatternMatrix(24);
                var lines = Enumerable.Range(0, matrix.GetLength(0)).Select(s => string.Concat(Enumerable.Range(0, matrix.GetLength(1)).Select(l => matrix[s, l] == 1 ? '#' : '.')));
                host.Log("LoadingTable.Pattern", string.Join(" | ", lines));
                thumb.Image?.Dispose();
                thumb.Image = table.GeneratePatternThumbnail(new Size(200, 120));
                host.Metric($"Scan finished: {e.Result.Rows.Length} rows, load length {table.LoadLengthMm:0} mm");
            };
            host.Button("Add load", () => { var s = sizes[counter++ % sizes.Length]; table.AddItem(s.w, s.l); });
            host.Button("Delete selected", () => table.RemoveSelected());
            host.Button("Clear", () => table.ClearItems());
            host.Button("Scan sensors", () => table.ScanSensors());
            host.Button("Push to end", () =>
            {
                var item = table.SelectedItem ?? table.Model.Items.FirstOrDefault();
                if (item != null) table.Model.Move(item, item.X, table.Model.Length);
            });
            host.Combo("Sensors:", new[] { "6", "10", "16", "24" }, "10", v => table.SetSensorCount(int.Parse(v, CultureInfo.InvariantCulture)));
            host.Combo("Top zones:", new[] { "0", "4", "6", "8", "12" }, "6", v => table.SetTopZoneCount(int.Parse(v, CultureInfo.InvariantCulture)));
            host.Combo("Bottom zones:", new[] { "0", "4", "6", "8", "12" }, "6", v => table.SetBottomZoneCount(int.Parse(v, CultureInfo.InvariantCulture)));
            host.Combo("Table:", new[] { "2400 × 4800", "3300 × 6000", "1800 × 3600" }, "2400 × 4800", v =>
            {
                var parts = v.Split('×');
                table.SetMachineSize(double.Parse(parts[0].Trim(), CultureInfo.InvariantCulture), double.Parse(parts[1].Trim(), CultureInfo.InvariantCulture));
            });
            host.Toggle("Automatic scan", true, v => table.AutoScan = v);
            host.Toggle("Zones", true, v => table.ShowZones = v);
            host.Toggle("Sensors", true, v => table.ShowSensors = v);
            host.Metric("Drag a load, drag its edge arrows to resize, or select it and use the arrow keys.");
            root.Disposed += (_, _) => thumb.Image?.Dispose();
            return root;
        }
    };

    // ---- 6. thermal image ---------------------------------------------------------------------

    private static short[,] ThermalData(int rows, int columns, int seed)
    {
        var rng = new Random(seed);
        var data = new short[rows, columns];
        void Sheet(int r0, int r1, int c0, int c1, double mean)
        {
            for (var r = r0; r < r1; r++)
                for (var c = c0; c < c1; c++)
                {
                    var edge = Math.Min(Math.Min(r - r0, r1 - 1 - r), Math.Min(c - c0, c1 - 1 - c));
                    var rim = edge < 3 ? -(3 - edge) * 6 : 0;
                    var wave = 12 * Math.Sin(c / 6.0) + 8 * Math.Cos(r / 9.0);
                    data[r, c] = (short)Math.Round(mean + wave + rim + rng.NextDouble() * 4 - 2);
                }
        }

        Sheet((int)(rows * 0.06), (int)(rows * 0.42), (int)(columns * 0.08), (int)(columns * 0.55), 632);
        Sheet((int)(rows * 0.50), (int)(rows * 0.92), (int)(columns * 0.30), (int)(columns * 0.94), 648);
        return data;
    }

    private static GridScenario ThermalImage() => new()
    {
        Id = "industrial-thermal",
        Title = "ThermalImage - Scanner Image, Layers and Colour Scale",
        Description = "A thermal image from a line scanner: bilinear scaling, viewing-angle correction, edge filter and palette, with layers for rollers, arrows, a measurement grid, reference lines, analysis results and a calibration factor, statistics, and a colour scale that follows the pointer.",
        Features = new[] { "Normal and high dynamic palettes", "Geometric correction and edge filter", "Background and foreground layers", "Min, max, average, 75 percent spread and coverage", "Temperature under the pointer", "Linked colour scale with chosen value" },
        Documentation = "ThermalImageProcessor (in EnterpriseUI.Editors.Industrial) holds the temperature matrix and calculates statistics and pixels; EnterpriseThermalImageControl caches the rendered bitmap and draws the layers around it. Zero marks background. The color scale can be linked so it marks the temperature under the pointer.",
        Usage = "var image = new EnterpriseThermalImageControl();\nimage.SetDimensions(2400, 4800);\nimage.SetMeasurement(temperatures);\nimage.AddLayer(new ThermalMeasurementGridLayer(3200, 2400, 4800));\nimage.LinkedScale = scale;",
        Api = "EnterpriseThermalImageControl -> Processor, SetDimensions, SetMeasurement, AddLayer, ClearLayers, GetImage, HighDynamicColorMode, ShowStatistics, LinkedScale, TemperatureHovered; EnterprisePaletteScaleControl -> MinShownValue, MaxShownValue, ChosenValue, HighDynamicColorMode; layers -> ThermalConveyorBackgroundLayer, ThermalArrowsBackgroundLayer, ThermalCalibrationLayer, ThermalMeasurementGridLayer, ThermalReferenceLinesLayer, ThermalAnalysisLayer",
        Accessibility = "The statistics are the accessible value of the image. Hovering shows the temperature in a tooltip; the same value is available through the TemperatureHovered event for custom read-outs.",
        Build = host =>
        {
            var root = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
            var image = new EnterpriseThermalImageControl { Dock = DockStyle.Fill };
            var scale = new EnterprisePaletteScaleControl { Dock = DockStyle.Right, Width = 90, MinShownValue = 560, MaxShownValue = 700 };
            root.Controls.Add(image);
            root.Controls.Add(scale);
            image.LinkedScale = scale;
            image.SetDimensions(2400, 4800);
            image.SetMeasurement(ThermalData(96, 48, 3));
            image.ShowStatistics = true;
            image.AddLayer(new ThermalCalibrationLayer(0.85f));
            image.TemperatureHovered += (_, e) => host.Metric(e.Temperature > 0 ? $"{e.Temperature:0.#} ° at {e.XMm:0}, {e.YMm:0} mm" : "No load here");
            var grid = new ThermalMeasurementGridLayer(3200, 2400, 4800);
            var referenceLines = new ThermalReferenceLinesLayer(240, 2000, 3);
            var analysis = new ThermalAnalysisLayer(new[]
            {
                new ThermalItemBox(1, 200, 290, 1100, 1700, 633, 5.2),
                new ThermalItemBox(2, 720, 2400, 1520, 2000, 649, 4.1)
            });
            void Toggle(IThermalImageLayer layer, bool on)
            {
                if (on && !image.Layers.Contains(layer)) image.AddLayer(layer);
                if (!on) { image.Layers.Remove(layer); image.Invalidate(); }
            }

            host.Button("New scan", () => { image.SetMeasurement(ThermalData(96, 48, new Random().Next())); host.Metric($"Min {image.Processor.Minimum:0}, max {image.Processor.Maximum:0}, average {image.Processor.Average:0.#}, 75% spread {image.Processor.Deviation75:0.#}, coverage {image.Processor.CoveragePercent:0}% ({image.Processor.CoverageAreaSquareMetres:0.00} m²)"); });
            host.Toggle("High dynamic palette", false, v => { image.HighDynamicColorMode = v; scale.MinShownValue = v ? 450 : 560; scale.MaxShownValue = v ? 750 : 700; });
            host.Toggle("Geometric correction", true, v => { image.Processor.GeometricCorrection = v; image.RefreshImage(); });
            host.Toggle("Edge filter", true, v => { image.Processor.EdgeFilter = v; image.RefreshImage(); });
            host.Toggle("Statistics", true, v => image.ShowStatistics = v);
            host.Toggle("Grid", false, v => Toggle(grid, v));
            host.Toggle("Reference lines", false, v => Toggle(referenceLines, v));
            host.Toggle("Analysis boxes", false, v => Toggle(analysis, v));
            host.Toggle("Arrows", false, v => { Toggle(new ThermalArrowsBackgroundLayer(), v); });
            host.Metric("Move the pointer over the image to read the temperature.");
            return root;
        }
    };

    // ---- 7. indicators ------------------------------------------------------------------------

    private static GridScenario Indicators() => new()
    {
        Id = "industrial-indicators",
        Title = "Indicators - Lamps, Bars, Clocks and Plant Graphics",
        Description = "Status and plant graphics: mode lamps, a direction arrow, a remaining-time bar, color strips, a roller table with loads, a digital clock with a flashing separator and a single large figure.",
        Features = new[] { "Mode lamp with blinking and custom colors", "Direction arrow with smooth start and stop", "Remaining time bar with alarm color", "Color strip indicator", "Roller table plan view", "Digital clock and scalar value" },
        Documentation = "These controls are display-only. They follow the theme, expose their state as text for screen readers and stop their timers when disposed. The time bar changes to the alarm color at or below AlarmSeconds; the direction arrow keeps travelling for a moment after Stop so it leaves the control cleanly.",
        Usage = "var lamp = new EnterpriseStatusLampControl { Text = \"Automatic\", Blink = true };\nlamp.IsLit = true;\nvar bar = new EnterpriseCountdownBarControl { Seconds = 66, AlarmSeconds = 20 };",
        Api = "EnterpriseStatusLampControl -> IsLit, ActiveColor, InactiveColor, LampSize, Blink, Text; EnterpriseDirectionIndicatorControl -> ArrowDirection, Speed, Start, Stop; EnterpriseCountdownBarControl -> Seconds, BlockCount, SecondsPerBlock, AlarmSeconds; EnterpriseColorStripControl -> IndicatorColor, LineWidth, LineAlignment; EnterpriseConveyorViewControl -> Mode, ItemPositions, ItemSizes, ItemColors; EnterpriseDigitalClockControl -> Time, FlickSeparator, ShowSeconds, DateChanged",
        Accessibility = "Lamps report On or Off, the time bar reports the remaining seconds and an alarm state, and the clock reports the time. None of them relies on color alone.",
        Build = host =>
        {
            var panel = Flow();
            Caption(panel, "Mode lamps");
            var automatic = Put(panel, new EnterpriseStatusLampControl { Text = "Automatic", IsLit = true, Width = 150 });
            var blinking = Put(panel, new EnterpriseStatusLampControl { Text = "Alarm", ActiveColor = Color.FromArgb(220, 40, 40), Blink = true, IsLit = true, Width = 130 });
            Put(panel, new EnterpriseStatusLampControl { Text = "Manual", Width = 190 });
            Put(panel, new EnterpriseStatusLampControl { Text = "Ready", ActiveColor = Color.FromArgb(40, 180, 90), IsLit = true, TextOnLeft = true, Width = 130 }, true);

            Caption(panel, "Direction, remaining time and color strips");
            var direction = Put(panel, new EnterpriseDirectionIndicatorControl { Width = 160, Height = 40 });
            Put(panel, new EnterpriseDirectionIndicatorControl { ArrowDirection = IndicatorDirection.Backward, Width = 160, Height = 40 }).Start();
            var bar = Put(panel, new EnterpriseCountdownBarControl { Seconds = 66, Width = 260, Height = 64 }, true);
            Put(panel, new EnterpriseColorStripControl { IndicatorColor = Color.FromArgb(0, 120, 212), Width = 200, Height = 10 });
            Put(panel, new EnterpriseColorStripControl { IndicatorColor = Color.FromArgb(230, 170, 30), LineAlignment = ColorStripAlignment.CenterHorizontal, LineWidth = 6, Width = 200, Height = 10 });
            Put(panel, new EnterpriseColorStripControl { IndicatorColor = Color.FromArgb(200, 40, 60), LineAlignment = ColorStripAlignment.Left, LineWidth = 8, Width = 40, Height = 30 }, true);

            Caption(panel, "Roller table and clock");
            var rollers = Put(panel, new EnterpriseConveyorViewControl
            {
                Width = 300,
                Height = 170,
                ItemPositions = new[] { 0.05, 0.40 },
                ItemSizes = new[] { 0.30, 0.50 },
                ItemColors = new[] { Color.FromArgb(150, 60, 120, 220), Color.FromArgb(150, 40, 170, 120) }
            });
            Put(panel, new EnterpriseConveyorViewControl { Mode = ConveyorViewMode.LeftToRight, Width = 170, Height = 170, ItemPositions = new[] { 0.1, 0.55 }, ItemSizes = new[] { 0.35, 0.30 } });
            Put(panel, new EnterpriseDigitalClockControl { ShowDate = true, Width = 300, Height = 100 }, true);

            var seconds = 66;
            var timer = new System.Windows.Forms.Timer { Interval = 1000 };
            timer.Tick += (_, _) =>
            {
                seconds = seconds <= 0 ? 66 : seconds - 1;
                bar.Seconds = seconds;
            };
            timer.Start();
            panel.Disposed += (_, _) => timer.Dispose();

            host.Toggle("Direction arrow running", false, v => { if (v) direction.Start(); else direction.Stop(); });
            host.Button("Reverse direction", () => direction.ArrowDirection = direction.ArrowDirection == IndicatorDirection.Forward ? IndicatorDirection.Backward : IndicatorDirection.Forward);
            host.Toggle("Automatic lamp", true, v => automatic.IsLit = v);
            host.Toggle("Alarm blinks", true, v => blinking.Blink = v);
            host.Button("Restart countdown", () => { seconds = 66; bar.Seconds = 66; });
            host.Combo("Roller width:", new[] { "1%", "3%", "5%" }, "3%", v => rollers.RollerWidth = double.Parse(v.TrimEnd('%'), CultureInfo.InvariantCulture) / 100);
            host.Metric("The time bar counts down from 66 s and changes color at 20 s.");
            return panel;
        }
    };

    // ---- 8. selectors -------------------------------------------------------------------------

    private static GridScenario Selectors() => new()
    {
        Id = "industrial-selectors",
        Title = "Selectors - Item Slider, Value Strip, Time Scale and Time Filter",
        Description = "Touch-friendly selection: a slider of choices with an animated selector, a ruler for choosing a setpoint, a scale with two handles for a time span, and a time filter with day, week, month, year and custom windows.",
        Features = new[] { "Animated selector and cancelable selection", "First-letter search", "Scrolling when items do not fit", "Setpoint ruler with target and pending value", "Two-handle time scale", "Day, week, month, year and custom time windows" },
        Documentation = "EnterpriseItemSliderControl is a row of choices rather than a drop-down: the chosen item stays visible, a click moves the selector and SelectedIndexChanging can veto the change. EnterpriseValueStripControl is a ruler from the highest to the lowest value whose current value is centred under a red line. EnterpriseTimeFilterControl never moves into the future; the Custom choice opens a dialog for the start and length.",
        Usage = "var filter = new EnterpriseItemSliderControl();\nfilter.SetItems(new[] { \"All\", \"3 mm\", \"4 mm\", \"6 mm\" });\nfilter.SelectedIndexChanged += (_, _) => Apply(filter.SelectedItem);\nvar time = new EnterpriseTimeFilterControl();\ntime.TimeFilterChanged += (_, e) => Load(e.Start, e.End);",
        Api = "EnterpriseItemSliderControl -> SetItems, SelectedIndex, Orientation, ItemSize, SliderStyle, ContentSearchByKeypress, SelectedIndexChanging, SelectedIndexChanged; EnterpriseValueStripControl -> Minimum, Maximum, Step, CurrentValue, TargetValue, NewValue, ValueRequested; EnterpriseSpanSliderControl -> Minimum, Maximum, StartValue, EndValue, StartPointChanged, EndPointChanged, ScaleZero; EnterpriseTimeFilterControl -> SelectedTimeSpan, RangeStart, RangeEnd, RangeStartLimit, TimeFilterChanged",
        Accessibility = "Left and Right (Up and Down when vertical) move the selection, Home and End jump to the ends and typing a letter selects the next item that starts with it. The time scale switches the active handle with Up and Down.",
        Build = host =>
        {
            var panel = Flow();
            Caption(panel, "Item slider (try typing a letter; the 12 mm choice is vetoed in the handler)");
            var thickness = Put(panel, new EnterpriseItemSliderControl { Width = 520, Height = 42 }, true);
            thickness.SetItems(new[] { "All", "3 mm", "4 mm", "5 mm", "6 mm", "8 mm", "10 mm", "12 mm" }, 0);
            thickness.SelectedIndexChanging += (_, e) => { if (e.NewIndex == 7) { e.Cancel = true; host.Metric("12 mm is not available on this line"); } };
            thickness.SelectedIndexChanged += (_, _) => host.Log("ItemSlider.Selected", thickness.SelectedItem ?? string.Empty);
            var narrow = Put(panel, new EnterpriseItemSliderControl { Width = 260, Height = 42, SliderStyle = ItemSliderStyle.ScrollBar }, true);
            narrow.SetItems(new[] { "Clear", "Low-E", "Tinted", "Coated", "Mirror", "Laminated" }, 1);

            Caption(panel, "Setpoint ruler (click an entry, use the wheel or the arrow keys)");
            var strip = Put(panel, new EnterpriseValueStripControl { Minimum = -20, Maximum = 20, Step = 1, CurrentValue = 4, TargetValue = 7, Width = 520, Height = 56 }, true);
            strip.ValueRequested += (_, v) => host.Log("ValueStrip.ValueRequested", strip.Step == 0 ? v.ToString(CultureInfo.CurrentCulture) : $"{v:+0.##;-0.##;0}");
            var vertical = Put(panel, new EnterpriseValueStripControl { Orientation = Orientation.Vertical, Minimum = 0, Maximum = 100, Step = 5, ShowSign = false, CurrentValue = 40, Width = 70, Height = 200 }, true);

            Caption(panel, "Time scale");
            var scale = Put(panel, new EnterpriseSpanSliderControl { Minimum = 0, Maximum = 120, StartValue = 20, EndValue = 90, Unit = "s", Width = 520, Height = 70 }, true);
            scale.StartPointChanged += (_, e) => host.Metric($"Start {e.Value:0.#} s ({e.Relative:P0})");
            scale.EndPointChanged += (_, e) => host.Metric($"End {e.Value:0.#} s ({e.Relative:P0})");
            scale.ScaleZero += (_, _) => host.Log("SpanSlider.ScaleZero", "Start and end meet");

            Caption(panel, "Time filter");
            var filter = Put(panel, new EnterpriseTimeFilterControl { Width = 780, Height = 40 }, true);
            filter.RangeStartLimit = DateTime.Now.AddYears(-2);
            filter.TimeFilterChanged += (_, e) => host.Metric($"{e.Span}: {e.Start:g} - {e.End:g} ({e.Granularity})");
            var narrowFilter = Put(panel, new EnterpriseTimeFilterControl { Width = 420, Height = 80 });
            _ = vertical;
            _ = narrowFilter;

            host.Button("Select 6 mm", () => thickness.SelectedIndex = 4);
            host.Button("Request +10", () => strip.NewValue = 10);
            host.Button("Move current to target", () => strip.CurrentValue = strip.TargetValue ?? 0);
            host.Button("Select week", () => filter.SelectedTimeSpan = TimeFilterSpan.Week);
            host.Button("Select month", () => filter.SelectedTimeSpan = TimeFilterSpan.Month);
            host.Toggle("Right to left", false, v => { var d = v ? RightToLeft.Yes : RightToLeft.No; thickness.RightToLeft = d; strip.RightToLeft = d; scale.RightToLeft = d; });
            host.Metric("Choose an item, a setpoint, a span or a period.");
            return panel;
        }
    };

    // ---- 9. dialogs ---------------------------------------------------------------------------

    private static GridScenario Dialogs() => new()
    {
        Id = "industrial-dialogs",
        Title = "AlarmDialog - Operator Messages and Acknowledge",
        Description = "Operator messages with an icon for the severity, the time and error code, a scrollable text, a counter with previous and next buttons, and an acknowledge button with explanatory text. The existing message box, task dialog and overlay cover questions, notifications and busy states.",
        Features = new[] { "Notification, warning and alarm styles", "Counter with previous and next", "Scrolls long messages", "Acknowledge removes the message", "Acknowledge text and info text", "Closes when the queue is empty" },
        Documentation = "EnterpriseAlarmDialog shows an AlarmQueue. The queue is the model: it holds the messages, the position and the acknowledged messages. A dialog and a status bar can share one queue, and AcknowledgeClicked is raised before the message is removed so the application can report the acknowledgement to the machine.",
        Usage = "var queue = new AlarmQueue();\nqueue.Add(new AlarmMessage(\"Line 2\", \"Temperature too high.\", AlarmSeverity.Alarm, DateTime.Now, \"E1042\"));\nusing var dialog = new EnterpriseAlarmDialog(queue) { AcknowledgeInfoText = \"Only supervisors may acknowledge.\" };\ndialog.AcknowledgeClicked += (_, m) => Send(m);\ndialog.ShowDialog(this);",
        Api = "EnterpriseAlarmDialog -> Queue, AcknowledgeText, AcknowledgeInfoText, AcknowledgeEnabled, ShowAcknowledge, CloseWhenEmpty, AcknowledgeClicked, ShowMessage(); AlarmQueue -> Add, MoveNext, MovePrevious, Acknowledge, Current, Position, Count, HighestSeverity; AlarmMessage -> Title, Message, Severity, Timestamp, Code",
        Accessibility = "The dialog is a normal window with the acknowledge button as default; the severity is part of the window title and the counter reads, for example, 2 / 3.",
        Build = host =>
        {
            var panel = Flow();
            Caption(panel, "Queue of messages");
            var queue = new AlarmQueue();
            void Fill()
            {
                queue.Add(new AlarmMessage("Line 2 temperature", "The temperature of line 2 is above the limit.\nReduce the heating or open the cover.", AlarmSeverity.Alarm, DateTime.Now.AddMinutes(-3), "E1042"));
                queue.Add(new AlarmMessage("Low air pressure", "The pressure in the cooling section dropped below 4.5 bar.\n\n" + string.Join("\n", Enumerable.Range(1, 18).Select(i => $"Step {i}: check unit {i} and the supply line."))  , AlarmSeverity.Warning, DateTime.Now.AddMinutes(-1), "W2210"));
                queue.Add(new AlarmMessage("Batch finished", "Batch 4711 finished without errors.", AlarmSeverity.Notification, DateTime.Now, string.Empty));
            }

            Fill();
            var status = new EnterpriseStatusLampControl { Text = "Messages waiting", Width = 220 };
            Put(panel, status, true);
            void Sync() => status.IsLit = queue.Count > 0;
            queue.Changed += (_, _) => { Sync(); host.Metric($"{queue.Count} messages, highest severity {queue.HighestSeverity}"); };
            Sync();
            Put(panel, new EnterpriseButtonControl { Text = "Show queue", Width = 150, Height = 36 }).Click += (_, _) =>
            {
                if (queue.Count == 0) { Fill(); return; }
                using var dialog = new EnterpriseAlarmDialog(queue) { AcknowledgeInfoText = "Only supervisors may acknowledge alarms." };
                dialog.AcknowledgeClicked += (_, m) => host.Log("AlarmDialog.Acknowledged", $"{m.Severity}: {m.Title}");
                dialog.ShowDialog(panel.FindForm());
            };
            Put(panel, new EnterpriseButtonControl { Text = "Refill queue", Width = 150, Height = 36, Variant = EnterpriseButtonVariant.Outline }).Click += (_, _) => { queue.Add(new AlarmMessage("Test alarm", "A test alarm was raised.", AlarmSeverity.Alarm, DateTime.Now, "T1")); };
            Put(panel, new EnterpriseButtonControl { Text = "Single notification", Width = 170, Height = 36, Variant = EnterpriseButtonVariant.Outline }).Click += (_, _) =>
                EnterpriseAlarmDialog.ShowMessage(panel.FindForm(), new AlarmMessage("Parameter set saved", "Parameter set 1042 was saved.", AlarmSeverity.Notification, DateTime.Now), "&OK");
            Put(panel, new EnterpriseButtonControl { Text = "Ask a question", Width = 150, Height = 36, Variant = EnterpriseButtonVariant.Outline }).Click += (_, _) =>
            {
                var result = EnterpriseMessageBox.ShowMessage("Discard the changes to this parameter set?", "Question", MessageBoxButtons.YesNo, MessageBoxIcon.Question, owner: panel.FindForm());
                host.Log("MessageBox.Result", result.ToString());
            };
            host.Metric("Open the queue, step through the messages and acknowledge them.");
            return panel;
        }
    };

    // ---- 10. parameter editor --------------------------------------------------------------------

    private static EnterpriseCollapsiblePanelControl Section(FlowLayoutPanel host, string title, int height)
    {
        var section = new EnterpriseCollapsiblePanelControl { HeaderTitle = title, Width = 430, Height = height, Margin = new Padding(0, 0, 12, 12) };
        host.Controls.Add(section);
        return section;
    }

    private static EnterpriseValueBoxControl Field(Control parent, string caption, string unit, double min, double max, double value, int precision, int y, int width = 380)
    {
        var box = new EnterpriseValueBoxControl { Caption = caption, CaptionWidth = 150, Unit = unit, Minimum = min, Maximum = max, Precision = precision, ReferenceValue = value, Value = value, GrabChange = true, Location = new Point(0, y), Width = width };
        parent.Controls.Add(box);
        return box;
    }

    private static GridScenario ParameterEditor() => new()
    {
        Id = "industrial-parameter-editor",
        Title = "Parameter Editor - Industrial Controls Working Together",
        Description = "A parameter editor assembled from the existing and the new controls: collapsible sections with value boxes, profile previews that open an editor dialog, a loading pattern, and a grid of calculated visualizations.",
        Features = new[] { "Collapsible sections with value boxes", "Modified markers against the saved parameter set", "Profile preview opens the editor dialog", "Mode toggle enables and disables fields", "Loading table for the pattern", "Visualization grid for calculated results" },
        Documentation = "Nothing on this page is special: every part is one of the controls from the other pages. The output preview is an EnterpriseProfileEditorControl in Preview mode; its Activated event opens a dialog with the full editor and Use and Cancel buttons, and the changes are only applied when Use is chosen. The Calculate button fills an EnterpriseVisualizationGridControl with a scalar value, profile previews and matrices.",
        Usage = "var section = new EnterpriseCollapsiblePanelControl { HeaderTitle = \"Heating\" };\nsection.ContentPanel.Controls.Add(new EnterpriseValueBoxControl { Caption = \"Top temperature\", Unit = \"°C\" });\nvar preview = new EnterpriseProfileEditorControl { Preview = true };\npreview.Activated += (_, _) => OpenEditorDialog();",
        Api = "EnterpriseCollapsiblePanelControl, EnterpriseValueBoxControl, EnterpriseProfileEditorControl (Preview, Activated), EnterpriseToggleButtonControl, EnterpriseLoadingTableControl, EnterpriseVisualizationGridControl -> SetVisualizations, EnterpriseScalarValueControl, EnterpriseCoefficientGridControl",
        Accessibility = "Sections are keyboard operable (Enter or Space on the header), fields can be reached with Tab and the profile previews open with Enter or Space.",
        Build = host =>
        {
            var root = new SplitContainer { Dock = DockStyle.Fill };
            var splitSet = false;
            root.SizeChanged += (_, _) =>
            {
                if (splitSet || root.Width < 700) return;
                splitSet = true;
                root.SplitterDistance = 480;
            };
            var left = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12) };
            root.Panel1.Controls.Add(left);

            var loading = Section(left, "Loading", 130);
            Field(loading.ContentPanel, "Loading delay", "s", 0, 60, 4, 1, 0);
            Field(loading.ContentPanel, "Loading speed", "mm/s", 50, 600, 300, 0, 40);

            var heating = Section(left, "Heating - line 1", 430);
            Field(heating.ContentPanel, "Top temperature", "°C", 400, 750, 680, 0, 0);
            Field(heating.ContentPanel, "Bottom temperature", "°C", 400, 750, 665, 0, 38);
            Field(heating.ContentPanel, "First speed", "mm/s", 50, 600, 280, 0, 76);
            Field(heating.ContentPanel, "Last speed", "mm/s", 50, 600, 280, 0, 114);
            var output = new EnterpriseProfileEditorControl { Preview = true, Location = new Point(0, 156), Size = new Size(380, 150), Title = "Output" };
            var outputTop = output.Profiles.Add(OutputCurve("Top", (0, 20), (25, 70), (60, 90), (100, 40)));
            var outputBottom = output.Profiles.Add(OutputCurve("Bottom", (0, 10), (30, 50), (70, 60), (100, 30)));
            output.SetStyle(1, new ProfileCurveStyle { LineColor = Color.FromArgb(230, 170, 30), Dash = DashStyle.Dash });
            output.Activated += (_, _) =>
            {
                using var dialog = new EnterpriseForm { Text = "Output over time", AllowResize = true, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(640, 430), ShowInTaskbar = false };
                var editor = new EnterpriseProfileEditorControl { Dock = DockStyle.Fill, Title = "Output over time" };
                editor.Profiles.XAxis.Title = "Heating time";
                editor.Profiles.YAxis.Title = "Output";
                editor.Profiles.Add(outputTop.Clone());
                editor.Profiles.Add(outputBottom.Clone());
                editor.SetStyle(1, new ProfileCurveStyle { LineColor = Color.FromArgb(230, 170, 30), Dash = DashStyle.Dash });
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
                var use = new EnterpriseButtonControl { Text = "&Use", Width = 90, Height = 34, DialogResult = DialogResult.OK };
                var cancel = new EnterpriseButtonControl { Text = "&Cancel", Width = 90, Height = 34, Variant = EnterpriseButtonVariant.Outline, DialogResult = DialogResult.Cancel };
                var which = new EnterpriseToggleButtonControl { Text = "Bottom", Width = 90, Height = 34 };
                which.CheckedChanged += (_, _) => editor.Profiles.ActiveIndex = which.Checked ? 1 : 0;
                var add = new EnterpriseButtonControl { Text = "+ Point", Width = 90, Height = 34, Variant = EnterpriseButtonVariant.Secondary };
                add.Click += (_, _) => editor.AddPoint();
                var up = new EnterpriseButtonControl { Text = "+5", Width = 56, Height = 34, Variant = EnterpriseButtonVariant.Secondary };
                up.Click += (_, _) => editor.ShiftActiveCurve(1);
                var down = new EnterpriseButtonControl { Text = "−5", Width = 56, Height = 34, Variant = EnterpriseButtonVariant.Secondary };
                down.Click += (_, _) => editor.ShiftActiveCurve(-1);
                bar.Controls.AddRange(new Control[] { use, cancel, which, add, up, down });
                dialog.Controls.Add(editor);
                dialog.Controls.Add(bar);
                editor.BringToFront();
                dialog.AcceptButton = use;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog(root.FindForm()) != DialogResult.OK) return;
                outputTop.SetPoints(editor.Profiles.Curves[0].Points);
                outputBottom.SetPoints(editor.Profiles.Curves[1].Points);
                output.Invalidate();
                host.Log("ParameterEditor.Output", "Applied");
            };
            heating.ContentPanel.Controls.Add(output);
            var offsetPreview = new EnterpriseProfileEditorControl { Preview = true, Location = new Point(0, 312), Size = new Size(380, 80), Title = string.Empty };
            var offsetCurve = new ProfileCurve("Offset") { MinY = -20, MaxY = 20 };
            offsetCurve.SetValues(new double[] { 0, 4, 8, 6, 2, -3, -6, -2 });
            offsetPreview.Profiles.Add(offsetCurve);
            offsetPreview.Profiles.YAxis.Minimum = -20;
            offsetPreview.Profiles.YAxis.Maximum = 20;
            heating.ContentPanel.Controls.Add(offsetPreview);

            var cooling = Section(left, "Cooling", 380);
            var automatic = new EnterpriseToggleButtonControl { Text = "Automatic", Checked = false, Width = 120, Height = 32, Location = new Point(0, 0) };
            cooling.ContentPanel.Controls.Add(automatic);
            var p0 = Field(cooling.ContentPanel, "P0", "bar", 0, 10, 3.5, 1, 40);
            var p1 = Field(cooling.ContentPanel, "P1", "bar", 0, 10, 4.0, 1, 78);
            var p2 = Field(cooling.ContentPanel, "P2", "bar", 0, 10, 2.5, 1, 116);
            var t0 = Field(cooling.ContentPanel, "T0", "s", 0, 120, 12, 0, 154);
            var t1 = Field(cooling.ContentPanel, "T1", "s", 0, 120, 30, 0, 192);
            automatic.CheckedChanged += (_, _) =>
            {
                p2.Enabled = t0.Enabled = t1.Enabled = !automatic.Checked;
                host.Metric(automatic.Checked ? "Automatic: P2 and the T values are disabled" : "Manual: all values are enabled");
            };
            _ = p0;
            _ = p1;

            var unloading = Section(left, "Unloading", 130);
            Field(unloading.ContentPanel, "Unloading speed", "mm/s", 50, 600, 300, 0, 0);
            Field(unloading.ContentPanel, "Unloading temperature", "°C", 20, 200, 80, 0, 40);

            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
            root.Panel2.Controls.Add(right);
            var grid = new EnterpriseVisualizationGridControl { Dock = DockStyle.Fill };
            var table = new EnterpriseLoadingTableControl { Dock = DockStyle.Top, Height = 220, AutoScan = false };
            table.AddItem(1000, 1500);
            right.Controls.Add(grid);
            right.Controls.Add(table);
            table.BringToFront();
            table.Dock = DockStyle.Top;
            grid.BringToFront();

            void Calculate()
            {
                var rng = new Random();
                var scalar = new EnterpriseScalarValueControl();
                scalar.SetValues(new[] { new KeyValuePair<string, string>("Heating time", $"{60 + rng.Next(0, 12)} s") });
                var curve = new EnterpriseProfileEditorControl { Preview = true };
                curve.Profiles.Add(OutputCurve("Output", (0, 10), (30, 60 + rng.Next(0, 20)), (70, 80), (100, 20)));
                curve.SetStyle(0, new ProfileCurveStyle { Fill = true });
                var matrix = new EnterpriseCoefficientGridControl(BuildMatrix("Output (7 x 12)")) { ShowSetBar = false };
                var thermal = new EnterpriseThermalImageControl();
                thermal.SetDimensions(2400, 4800);
                thermal.SetMeasurement(ThermalData(64, 32, rng.Next()));
                grid.SetVisualizations(new (string, Control)[] { ("Heating time", scalar), ("Output line 1", curve), ("Temperature offsets", matrix), ("Predicted thermal image", thermal) });
                host.Metric("Calculated visualizations updated.");
            }

            host.Button("Calculate", Calculate);
            host.Button("Add load to pattern", () => table.AddItem(800, 1200));
            host.Button("Expand all", () => { foreach (var s in new[] { loading, heating, cooling, unloading }) s.IsExpanded = true; });
            host.Button("Collapse all", () => { foreach (var s in new[] { loading, heating, cooling, unloading }) s.IsExpanded = false; });
            Calculate();
            host.Metric("Change values (the modified color shows), open a profile preview, press Calculate.");
            return root;
        }
    };
}
