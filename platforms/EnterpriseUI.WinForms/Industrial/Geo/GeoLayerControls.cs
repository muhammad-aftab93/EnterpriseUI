using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

/// <summary>Layer list ("table of contents"): switch layers on and off, change opacity, reorder and zoom to a layer. Works with a map view or a map model of its own.</summary>
public class EnterpriseGeoLayerListControl : EnterpriseGeoViewBoundControl
{
    private GeoMapModel _own = new();
    private GeoLayer? _selected;
    private int _scroll;
    private int _hot = -1;
    private int _dragOpacityRow = -1;

    public EnterpriseGeoLayerListControl()
    {
        Size = new Size(260, 220);
        AccessibleRole = AccessibleRole.List;
        _own.Changed += OnOwnChanged;
    }

    /// <summary>The layers shown: those of the attached view, or the model assigned here when no view is attached.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public GeoMapModel Map
    {
        get => View?.Map ?? _own;
        set
        {
            _own.Changed -= OnOwnChanged;
            _own = value ?? new GeoMapModel();
            _own.Changed += OnOwnChanged;
            Invalidate();
        }
    }

    private void OnOwnChanged(object? sender, EventArgs e) => Invalidate();

    [Browsable(false)]
    public GeoLayer? SelectedLayer
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value)) return;
            _selected = value;
            Invalidate();
            SelectedLayerChanged?.Invoke(this, EventArgs.Empty);
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Selection, -1);
        }
    }

    public event EventHandler? SelectedLayerChanged;

    /// <summary>A layer was activated (double click or Enter); the attached view zooms to it.</summary>
    public event EventHandler? LayerActivated;

    private int RowHeight => S(32);

    private IReadOnlyList<GeoLayer> Rows => Map.Layers.AsEnumerable().Reverse().ToList();

    private Rectangle RowBounds(int index) => new(1, 1 + index * RowHeight - _scroll, Width - 2, RowHeight);
    private Rectangle CheckBounds(Rectangle row) => new(RightToLeft == RightToLeft.Yes ? row.Right - S(28) : row.X + S(8), row.Y + (row.Height - S(18)) / 2, S(18), S(18));
    private Rectangle SliderBounds(Rectangle row)
    {
        var w = S(72);
        return new Rectangle(RightToLeft == RightToLeft.Yes ? row.X + S(8) : row.Right - w - S(10), row.Y + row.Height / 2 - S(8), w, S(16));
    }

    private int RowAt(Point p)
    {
        var rows = Rows;
        for (var i = 0; i < rows.Count; i++) if (RowBounds(i).Contains(p)) return i;
        return -1;
    }

    private void ClampScroll()
    {
        var max = Math.Max(0, Rows.Count * RowHeight - (Height - 2));
        _scroll = Math.Clamp(_scroll, 0, max);
    }

    private void SetOpacityFromX(GeoLayer layer, Rectangle slider, int x)
    {
        var t = Math.Clamp((x - slider.X) / (double)Math.Max(1, slider.Width), 0, 1);
        if (RightToLeft == RightToLeft.Yes) t = 1 - t;
        layer.Opacity = Math.Round(t * 20) / 20;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Focused) Focus();
        if (e.Button != MouseButtons.Left) return;
        var index = RowAt(e.Location);
        if (index < 0) return;
        var layer = Rows[index];
        var row = RowBounds(index);
        SelectedLayer = layer;
        if (CheckBounds(row).Contains(e.Location)) layer.IsVisible = !layer.IsVisible;
        else if (Rectangle.Inflate(SliderBounds(row), S(4), S(4)).Contains(e.Location))
        {
            _dragOpacityRow = index;
            Capture = true;
            SetOpacityFromX(layer, SliderBounds(row), e.X);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragOpacityRow >= 0 && _dragOpacityRow < Rows.Count)
        {
            SetOpacityFromX(Rows[_dragOpacityRow], SliderBounds(RowBounds(_dragOpacityRow)), e.X);
            return;
        }

        var hot = RowAt(e.Location);
        if (hot != _hot) { _hot = hot; Invalidate(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragOpacityRow = -1;
        Capture = false;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = -1;
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        var index = RowAt(e.Location);
        if (index < 0 || CheckBounds(RowBounds(index)).Contains(e.Location) || SliderBounds(RowBounds(index)).Contains(e.Location)) return;
        Activate(Rows[index]);
    }

    private void Activate(GeoLayer layer)
    {
        View?.ZoomToLayer(layer);
        LayerActivated?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _scroll -= e.Delta / 120 * RowHeight;
        ClampScroll();
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~(Keys.Shift | Keys.Control)) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var rows = Rows;
        if (rows.Count == 0) return;
        var index = _selected == null ? -1 : rows.ToList().IndexOf(_selected);
        switch (e.KeyCode)
        {
            case Keys.Up when e.Control && _selected != null: Map.MoveLayer(_selected, 1); break;
            case Keys.Down when e.Control && _selected != null: Map.MoveLayer(_selected, -1); break;
            case Keys.Up: SelectedLayer = rows[Math.Max(0, index <= 0 ? 0 : index - 1)]; break;
            case Keys.Down: SelectedLayer = rows[Math.Min(rows.Count - 1, index + 1)]; break;
            case Keys.Home: SelectedLayer = rows[0]; break;
            case Keys.End: SelectedLayer = rows[rows.Count - 1]; break;
            case Keys.Space: if (_selected != null) _selected.IsVisible = !_selected.IsVisible; break;
            case Keys.Left: if (_selected != null) _selected.Opacity -= 0.1; break;
            case Keys.Right: if (_selected != null) _selected.Opacity += 0.1; break;
            case Keys.Enter: if (_selected != null) Activate(_selected); break;
            default: return;
        }

        e.Handled = true;
        EnsureVisible();
    }

    private void EnsureVisible()
    {
        var rows = Rows;
        var index = _selected == null ? -1 : rows.ToList().IndexOf(_selected);
        if (index < 0) return;
        var top = index * RowHeight;
        if (top < _scroll) _scroll = top;
        else if (top + RowHeight > _scroll + Height - 2) _scroll = top + RowHeight - (Height - 2);
        ClampScroll();
        Invalidate();
    }

    protected override void OnViewChangedCore() => ClampScroll();

    protected override AccessibleObject CreateAccessibilityInstance() => new InteractivePartsAccessibleObject(this,
        () => _selected == null ? $"{Rows.Count} layers" : $"{_selected.Name}, {(_selected.IsVisible ? "visible" : "hidden")}, opacity {_selected.Opacity:P0}",
        () => Rows.Select((l, i) => new InteractivePart(l.Name, AccessibleRole.CheckButton, RowBounds(i), "Toggle visibility", () => l.IsVisible = !l.IsVisible,
            (l.IsVisible ? AccessibleStates.Checked : AccessibleStates.None) | (ReferenceEquals(l, _selected) ? AccessibleStates.Selected : AccessibleStates.None))).ToList(),
        name: () => "Layers");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g);
        var c = Colors;
        var rows = Rows;
        ClampScroll();
        var state = g.Save();
        g.SetClip(new Rectangle(1, 1, Width - 2, Height - 2));
        if (rows.Count == 0)
        {
            Chrome.DrawText(g, "No layers", Font, new Rectangle(S(10), S(10), Width - S(20), Font.Height + S(4)), c.Muted, back: c.Surface);
        }

        for (var i = 0; i < rows.Count; i++)
        {
            var row = RowBounds(i);
            if (row.Bottom < 0 || row.Top > Height) continue;
            var layer = rows[i];
            var selected = ReferenceEquals(layer, _selected);
            var back = Chrome.ItemBack(c, selected, i == _hot, i % 2 == 1);
            Chrome.FillItem(g, row, back, c);
            if (selected) Chrome.DrawSelectionBar(g, row, c, S(3));
            var check = CheckBounds(row);
            Chrome.DrawCheckBox(g, c, check, layer.IsVisible ? CheckState.Checked : CheckState.Unchecked, Enabled, i == _hot);
            var slider = SliderBounds(row);
            var glyph = new Rectangle(RightToLeft == RightToLeft.Yes ? check.X - S(24) : check.Right + S(8), row.Y + (row.Height - S(16)) / 2, S(16), S(16));
            DrawGlyph(g, layer, glyph, c);
            var textLeft = RightToLeft == RightToLeft.Yes ? slider.Right + S(8) : glyph.Right + S(8);
            var textRight = RightToLeft == RightToLeft.Yes ? glyph.X - S(8) : slider.X - S(8);
            var fore = !layer.IsVisible ? c.Muted : selected ? c.SelectionText : c.Text;
            Chrome.DrawText(g, layer.Name, Font, new Rectangle(textLeft, row.Y, Math.Max(10, textRight - textLeft), row.Height), fore, ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: back);
            DrawSlider(g, slider, layer.Opacity, c, layer.IsVisible, back);
        }

        g.Restore(state);
        if (Focused) Chrome.DrawFocusRing(g, new Rectangle(0, 0, Width, Height), c);
    }

    private static void DrawSlider(Graphics g, Rectangle r, double value, ControlColors c, bool enabled, Color back)
    {
        var y = r.Y + r.Height / 2;
        using (var track = new Pen(Chrome.Blend(c.Border, back, 0.2), 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(track, r.X + 2, y, r.Right - 2, y);
        var x = r.X + 2 + (int)((r.Width - 4) * value);
        using (var fill = new Pen(enabled ? c.Primary : c.Disabled, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(fill, r.X + 2, y, x, y);
        using var thumb = new SolidBrush(enabled ? c.Primary : c.Disabled);
        g.FillEllipse(thumb, x - 5, y - 5, 10, 10);
    }

    internal static void DrawGlyph(Graphics g, GeoLayer layer, Rectangle r, ControlColors c)
    {
        var entry = layer.LegendEntries.FirstOrDefault();
        var symbol = entry?.Symbol ?? GeoSymbol.Default;
        var fill = GeoDraw.FromArgb(symbol.FillArgb != 0 ? symbol.FillArgb : symbol.StrokeArgb);
        var kind = GeoSwatchKind.Of(layer);
        if (layer is GeoSurfaceLayer surface)
        {
            using var bar = new LinearGradientBrush(r, Color.FromArgb(surface.Ramp.ColorAt(surface.Ramp.Minimum)), Color.FromArgb(surface.Ramp.ColorAt(surface.Ramp.Maximum)), LinearGradientMode.Vertical);
            g.FillRectangle(bar, r);
            using var pen = new Pen(c.Border);
            g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
            return;
        }

        GeoSwatchKind.Draw(g, kind, symbol, r, c);
    }
}

internal static class GeoSwatchKind
{
    public enum Kind { Point, Line, Polygon }

    public static Kind Of(GeoLayer layer)
    {
        if (layer is GeoVectorLayer v)
        {
            var first = v.Features.FirstOrDefault()?.Geometry;
            if (first != null)
            {
                if (first.IsLine) return Kind.Line;
                if (first.IsPolygon) return Kind.Polygon;
            }
        }

        return Kind.Point;
    }

    public static void Draw(Graphics g, Kind kind, GeoSymbol symbol, Rectangle r, ControlColors c)
    {
        var fill = GeoDraw.FromArgb(symbol.FillArgb != 0 ? symbol.FillArgb : symbol.StrokeArgb);
        switch (kind)
        {
            case Kind.Line:
            {
                using var pen = new Pen(fill, Math.Max(2f, symbol.StrokeWidth * 1.4f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(pen, r.X, r.Bottom - r.Height / 4, r.Right, r.Y + r.Height / 4);
                break;
            }

            case Kind.Polygon:
            {
                using var brush = new SolidBrush(Color.FromArgb(110, fill));
                using var pen = new Pen(fill, 1.5f);
                g.FillRectangle(brush, r);
                g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
                break;
            }

            default:
                GeoDraw.Marker(g, symbol.Shape, new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f), Math.Min(r.Width, r.Height) * 0.75f, fill, GeoDraw.FromArgb(symbol.StrokeArgb), 1f);
                break;
        }
    }
}

/// <summary>Legend: the symbols and value classes of every visible layer. Works with a map view or a map model of its own.</summary>
public class EnterpriseGeoLegendControl : EnterpriseGeoViewBoundControl
{
    private GeoMapModel _own = new();
    private string _title = "Legend";
    private bool _onlyVisible = true;

    public EnterpriseGeoLegendControl()
    {
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Size = new Size(220, 240);
        AccessibleRole = AccessibleRole.List;
        _own.Changed += (_, _) => Relayout();
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public GeoMapModel Map
    {
        get => View?.Map ?? _own;
        set
        {
            _own = value ?? new GeoMapModel();
            _own.Changed += (_, _) => Relayout();
            Relayout();
        }
    }

    [DefaultValue("Legend")]
    [Localizable(true)]
    public string Title
    {
        get => _title;
        set { _title = value ?? string.Empty; Relayout(); }
    }

    /// <summary>List hidden layers too.</summary>
    [DefaultValue(true)]
    public bool OnlyVisibleLayers
    {
        get => _onlyVisible;
        set { _onlyVisible = value; Relayout(); }
    }

    /// <summary>Most entries shown for one layer.</summary>
    [DefaultValue(12)]
    public int MaxEntriesPerLayer { get; set; } = 12;

    protected override void OnViewChangedCore() => Relayout();

    private void Relayout()
    {
        if (AutoSize && !IsDisposed) Height = GetPreferredSize(Size.Empty).Height;
        Invalidate();
    }

    private IEnumerable<GeoLayer> Layers() => Map.Layers.AsEnumerable().Reverse().Where(l => !_onlyVisible || l.IsVisibleAtZoom(View?.Zoom ?? 99) || (View == null && l.IsVisible));

    public override Size GetPreferredSize(Size proposedSize)
    {
        var pad = S(10);
        var h = pad + (_title.Length > 0 ? BoldFont.Height + S(8) : 0);
        foreach (var layer in Layers()) h += BoldFont.Height + S(4) + Math.Min(MaxEntriesPerLayer, layer.LegendEntries.Count) * (Font.Height + S(6)) + S(8);
        return new Size(Width, Math.Max(S(40), h + pad));
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ValueAccessibleObject(this, () => string.Join("; ", Layers().Select(l => l.Name)), name: () => _title.Length > 0 ? _title : "Legend");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g, drawFocus: false);
        var c = Colors;
        var pad = S(10);
        var y = pad;
        var rtl = RightToLeft == RightToLeft.Yes;
        var width = Width - pad * 2;
        var state = g.Save();
        g.SetClip(new Rectangle(1, 1, Width - 2, Height - 2));
        if (_title.Length > 0)
        {
            Chrome.DrawText(g, _title, BoldFont, new Rectangle(pad, y, width, BoldFont.Height), c.Text, ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: c.Surface);
            y += BoldFont.Height + S(4);
            using var rule = new Pen(c.Border);
            g.DrawLine(rule, pad, y, Width - pad, y);
            y += S(4);
        }

        foreach (var layer in Layers())
        {
            Chrome.DrawText(g, layer.Name, BoldFont, new Rectangle(pad, y, width, BoldFont.Height), c.Text, ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: c.Surface);
            y += BoldFont.Height + S(4);
            var kind = GeoSwatchKind.Of(layer);
            var swatch = S(16);
            foreach (var entry in layer.LegendEntries.Take(MaxEntriesPerLayer))
            {
                var sw = new Rectangle(rtl ? Width - pad - swatch : pad, y + (Font.Height + S(6) - swatch) / 2, swatch, swatch);
                if (entry.Symbol.Shape == GeoShape.Square && layer is GeoSurfaceLayer or GeoHeatLayer)
                {
                    using var brush = new SolidBrush(GeoDraw.FromArgb(entry.Symbol.FillArgb));
                    g.FillRectangle(brush, sw);
                    using var pen = new Pen(c.Border);
                    g.DrawRectangle(pen, sw.X, sw.Y, sw.Width - 1, sw.Height - 1);
                }
                else
                {
                    GeoSwatchKind.Draw(g, kind, entry.Symbol, sw, c);
                }

                var textX = rtl ? pad : pad + swatch + S(8);
                var label = entry.Label.Length > 0 ? entry.Label : layer.Name;
                Chrome.DrawText(g, label, Font, new Rectangle(textX, y, Math.Max(10, width - swatch - S(8)), Font.Height + S(6)), c.Text, ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: c.Surface);
                y += Font.Height + S(6);
            }

            y += S(8);
        }

        g.Restore(state);
    }
}

/// <summary>Attribute table of a vector layer. Selecting a row selects the feature on the attached map; activating it zooms there.</summary>
public class EnterpriseGeoFeatureTableControl : EnterpriseGeoViewBoundControl
{
    private readonly EnterpriseListViewControl _list = new() { Dock = DockStyle.Fill, AlternateRows = true, SelectionMode = ListSelectionMode.One };
    private GeoVectorLayer? _layer;
    private bool _syncing;

    public EnterpriseGeoFeatureTableControl()
    {
        Size = new Size(520, 260);
        Padding = new Padding(1);
        AccessibleRole = AccessibleRole.Table;
        _list.RowHeight = 28;
        _list.EmptyText = "No features";
        Controls.Add(_list);
        _list.SelectionChanged += (_, _) =>
        {
            if (_syncing) return;
            if (_list.SelectedItem?.Tag is GeoFeature feature && _layer != null) { _syncing = true; View?.SelectFeature(_layer, feature); _syncing = false; }
        };
        _list.ItemActivate += (_, item) =>
        {
            if (item.Tag is GeoFeature feature) View?.ZoomToFeature(feature);
        };
    }

    /// <summary>The layer whose features are listed.</summary>
    [Browsable(false)]
    public GeoVectorLayer? Layer
    {
        get => _layer;
        set
        {
            if (_layer != null) _layer.Changed -= OnLayerChanged;
            _layer = value;
            if (_layer != null) _layer.Changed += OnLayerChanged;
            Reload();
        }
    }

    /// <summary>Most attribute columns shown.</summary>
    [DefaultValue(8)]
    public int MaxColumns { get; set; } = 8;

    /// <summary>Most rows shown.</summary>
    [DefaultValue(5000)]
    public int MaxRows { get; set; } = 5000;

    private void OnLayerChanged(object? sender, EventArgs e) => Reload();

    protected override void OnViewAttached()
    {
        if (_layer == null && View != null) Layer = View.Map.Layers.OfType<GeoVectorLayer>().FirstOrDefault();
    }

    protected override void OnViewChangedCore()
    {
        if (_syncing || View?.SelectedFeature == null || _layer == null) return;
        var item = _list.Items.FirstOrDefault(i => ReferenceEquals(i.Tag, View.SelectedFeature));
        if (item == null) return;
        _syncing = true;
        _list.SelectItem(item);
        _list.EnsureItemVisible(item);
        _syncing = false;
    }

    private void Reload()
    {
        _list.Items.Clear();
        _list.ClearColumns();
        if (_layer == null) return;
        var keys = new List<string>();
        foreach (var f in _layer.Features.Take(500))
        {
            foreach (var k in f.Attributes.Keys)
            {
                if (!keys.Contains(k, StringComparer.OrdinalIgnoreCase) && keys.Count < MaxColumns) keys.Add(k);
            }
        }

        _list.AddColumn("Feature", 170);
        foreach (var k in keys) _list.AddColumn(k, 110, k);
        _list.AddColumn("Geometry", 100);
        var items = new List<EnterpriseListViewItem>();
        foreach (var f in _layer.Features.Take(MaxRows))
        {
            var subs = keys.Select(k => f.Attributes.TryGetValue(k, out var v) && v != null ? (v is double d ? d.ToString("0.###", CultureInfo.CurrentCulture) : Convert.ToString(v, CultureInfo.CurrentCulture) ?? string.Empty) : string.Empty).ToList();
            subs.Add(f.Geometry.Kind.ToString());
            items.Add(new EnterpriseListViewItem(f.Name, subs.ToArray()) { Tag = f });
        }

        _list.Items.AddRange(items);
    }

    protected override void OnPaint(PaintEventArgs e) => PaintFrame(e.Graphics, drawFocus: false);

    protected override void Dispose(bool disposing)
    {
        if (disposing && _layer != null) _layer.Changed -= OnLayerChanged;
        base.Dispose(disposing);
    }
}
