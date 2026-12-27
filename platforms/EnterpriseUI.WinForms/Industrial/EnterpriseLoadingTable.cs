using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

public sealed class LoadingItemEventArgs : EventArgs
{
    public LoadingItemEventArgs(LoadingItem? item) => Item = item;
    public LoadingItem? Item { get; }
}

public sealed class LoadingScanCompletedEventArgs : EventArgs
{
    public LoadingScanCompletedEventArgs(LoadingScanResult result) => Result = result;
    public LoadingScanResult Result { get; }
}

/// <summary>
/// Plan view of a loading table: loads (parts, panels, pallets) are placed, dragged, resized with their edges, deleted and nudged with the keyboard
/// (arrow keys move 5 mm, Shift 1 mm). The selected load shows its distances to its neighbours and to the table edges and the sensors that detect it.
/// A scan pushes the load toward the sensor line and records which sensors see it; the result is a sensor pattern matrix and a thumbnail.
/// The length of the table runs left to right, the width top to bottom; the sensor strip is at the right end.
/// </summary>
[DefaultEvent("SelectionChanged")]
public class EnterpriseLoadingTableControl : EnterpriseControlBase
{
    private sealed record Flash(int Sensor, int Age);

    private readonly LoadingTableModel _model = new();
    private readonly System.Windows.Forms.Timer _scanTimer = new() { Interval = 20 };
    private readonly List<Flash> _flashes = new();
    private readonly ThemedToolTip _tip;
    private IReadOnlyList<Color> _zoneColors = Array.Empty<Color>();
    private bool _autoScan = true;
    private bool _showSensors = true;
    private bool _showZones = true;
    private LoadingScanSession? _session;
    private double _scanShift;
    private int _scanBatch = 10;
    private LoadingItem? _dragItem;
    private LoadingHandle _dragHandle;
    private double _grabX, _grabY;
    private bool _changed;

    public EnterpriseLoadingTableControl()
    {
        Size = new Size(640, 360);
        AccessibleRole = AccessibleRole.Graphic;
        _tip = new ThemedToolTip(() => Colors, () => Font);
        _model.Changed += (_, _) =>
        {
            Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        };
        _scanTimer.Tick += (_, _) => ScanTick();
    }

    /// <summary>The table geometry, sensors and loads.</summary>
    [Browsable(false)]
    public LoadingTableModel Model => _model;

    /// <summary>Starts a scan automatically when a mouse action leaves a load with its front edge at the end of the table.</summary>
    [DefaultValue(true)]
    public bool AutoScan
    {
        get => _autoScan;
        set => _autoScan = value;
    }

    [DefaultValue(true)]
    public bool ShowSensors
    {
        get => _showSensors;
        set { _showSensors = value; Invalidate(); }
    }

    [DefaultValue(true)]
    public bool ShowZones
    {
        get => _showZones;
        set { _showZones = value; Invalidate(); }
    }

    /// <summary>Colours of the zone segments from the start of the table to the end; empty uses a warm gradient.</summary>
    [Browsable(false)]
    public IReadOnlyList<Color> ZoneColors
    {
        get => _zoneColors;
        set { _zoneColors = value ?? Array.Empty<Color>(); Invalidate(); }
    }

    /// <summary>Scan rows read per timer tick.</summary>
    [DefaultValue(10)]
    public int ScanBatch
    {
        get => _scanBatch;
        set => _scanBatch = Math.Clamp(value, 1, 200);
    }

    [Browsable(false)]
    public bool IsScanning => _session != null;

    /// <summary>Length of the load in millimetres: where the front-most load ends.</summary>
    [Browsable(false)]
    public double LoadLengthMm => _model.LoadLength;

    [Browsable(false)]
    public LoadingItem? SelectedItem => _model.Selected;

    public event EventHandler<LoadingItemEventArgs>? SelectionChanged;
    public event EventHandler<LoadingItemEventArgs>? ItemChanged;
    public event EventHandler<LoadingItemEventArgs>? ItemRemoved;

    /// <summary>True while a scan runs and again false when it ends.</summary>
    public event EventHandler<bool>? ScanInProgressChanged;

    public event EventHandler<LoadingScanCompletedEventArgs>? ScanCompleted;

    public LoadingItem AddItem(double widthMm, double lengthMm)
    {
        if (IsScanning) throw new InvalidOperationException("Items cannot be added during a scan.");
        var item = _model.Add(widthMm, lengthMm);
        SelectionChanged?.Invoke(this, new LoadingItemEventArgs(item));
        ItemChanged?.Invoke(this, new LoadingItemEventArgs(item));
        return item;
    }

    public void ClearItems()
    {
        if (IsScanning) return;
        _model.Clear();
        SelectionChanged?.Invoke(this, new LoadingItemEventArgs(null));
    }

    public void SetMachineSize(double widthMm, double lengthMm) => _model.SetSize(widthMm, lengthMm);

    public void SetSensorCount(int count)
    {
        _model.SensorCount = count;
        Invalidate();
    }

    public void SetTopZoneCount(int count)
    {
        _model.TopZoneCount = Math.Clamp(count, 0, 64);
        Invalidate();
    }

    public void SetBottomZoneCount(int count)
    {
        _model.BottomZoneCount = Math.Clamp(count, 0, 64);
        Invalidate();
    }

    /// <summary>Removes the selected load.</summary>
    public bool RemoveSelected()
    {
        var item = _model.Selected;
        if (item == null || IsScanning) return false;
        _model.Remove(item);
        ItemRemoved?.Invoke(this, new LoadingItemEventArgs(item));
        SelectionChanged?.Invoke(this, new LoadingItemEventArgs(null));
        return true;
    }

    /// <summary>Starts the animated scan; <see cref="ScanCompleted"/> delivers the result.</summary>
    public void ScanSensors()
    {
        if (IsScanning || _model.Items.Count == 0) return;
        _session = _model.BeginScan();
        _flashes.Clear();
        _scanShift = 0;
        ScanInProgressChanged?.Invoke(this, true);
        if (!SystemInformation.UIEffectsEnabled)
        {
            while (_session.Step() != null)
            {
            }

            FinishScan();
            return;
        }

        _scanTimer.Start();
    }

    /// <summary>Sensor pattern as a [sensor, line] matrix of zeros and ones.</summary>
    public int[,] GeneratePatternMatrix(int lineCount) => _model.GeneratePatternMatrix(lineCount);

    /// <summary>A small picture of the load: white rectangles on the table.</summary>
    public Bitmap GeneratePatternThumbnail(Size size)
    {
        var bitmap = new Bitmap(Math.Max(8, size.Width), Math.Max(8, size.Height));
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.FromArgb(20, 22, 26));
        var sx = (bitmap.Width - 2) / (float)_model.Length;
        var sy = (bitmap.Height - 2) / (float)_model.Width;
        using var brush = new SolidBrush(Color.White);
        foreach (var item in _model.Items) g.FillRectangle(brush, 1 + (float)item.Y * sx, 1 + (float)item.X * sy, (float)item.Length * sx, (float)item.Width * sy);
        using var pen = new Pen(Color.Gray);
        g.DrawRectangle(pen, 0, 0, bitmap.Width - 1, bitmap.Height - 1);
        return bitmap;
    }

    private void ScanTick()
    {
        if (_session == null)
        {
            _scanTimer.Stop();
            return;
        }

        for (var i = 0; i < _scanBatch && !_session.IsComplete; i++)
        {
            var row = _session.Step();
            if (row == null) break;
            for (var s = 0; s < row.Length; s++)
                if (row[s]) _flashes.Add(new Flash(s, 0));
        }

        for (var i = _flashes.Count - 1; i >= 0; i--)
        {
            var f = _flashes[i];
            if (f.Age > 14) _flashes.RemoveAt(i);
            else _flashes[i] = f with { Age = f.Age + 1 };
        }

        _scanShift = _session.Offset;
        Invalidate();
        if (_session.IsComplete) FinishScan();
    }

    private void FinishScan()
    {
        _scanTimer.Stop();
        var result = _session?.Result;
        _session = null;
        _scanShift = 0;
        _flashes.Clear();
        Invalidate();
        ScanInProgressChanged?.Invoke(this, false);
        if (result != null) ScanCompleted?.Invoke(this, new LoadingScanCompletedEventArgs(result));
    }

    // ---- geometry ----------------------------------------------------------------------------

    private (Rectangle table, double scale, Rectangle topBand, Rectangle bottomBand, Rectangle strip) Layout()
    {
        var band = ShowZones ? S(14) : 0;
        var strip = S(22);
        var marginX = S(64);
        var area = new Rectangle(marginX, S(10) + band + (_showZones ? S(3) : 0), Width - marginX - S(34) - strip, Height - S(24) - band * 2 - (_showZones ? S(6) : 0) - S(14));
        var scale = Math.Max(0.01, Math.Min(area.Width / _model.Length, area.Height / _model.Width));
        var table = new Rectangle(area.X + (int)((area.Width - _model.Length * scale) / 2), area.Y + (int)((area.Height - _model.Width * scale) / 2), (int)(_model.Length * scale), (int)(_model.Width * scale));
        var top = new Rectangle(table.X, table.Y - band - S(3), table.Width, band);
        var bottom = new Rectangle(table.X, table.Bottom + S(3), table.Width, band);
        return (table, scale, top, bottom, new Rectangle(table.Right, table.Y, strip, table.Height));
    }

    private RectangleF ItemRect(LoadingItem item, bool shifted = true)
    {
        var l = Layout();
        var shift = shifted ? _scanShift : 0;
        return new RectangleF(l.table.X + (float)((item.Y + shift) * l.scale), l.table.Y + (float)(item.X * l.scale), (float)(item.Length * l.scale), (float)(item.Width * l.scale));
    }

    private (double mmAlong, double mmAcross) ToMillimetres(Point p)
    {
        var l = Layout();
        return ((p.X - l.table.X) / l.scale, (p.Y - l.table.Y) / l.scale);
    }

    private (LoadingItem? item, LoadingHandle handle) HitTest(Point p)
    {
        var selected = _model.Selected;
        if (selected != null)
        {
            var r = ItemRect(selected);
            var grip = S(9);
            var mid = new PointF(r.X + r.Width / 2, r.Y + r.Height / 2);
            if (Near(p, mid.X, r.Y, grip)) return (selected, LoadingHandle.Left);
            if (Near(p, mid.X, r.Bottom, grip)) return (selected, LoadingHandle.Right);
            if (Near(p, r.X, mid.Y, grip)) return (selected, LoadingHandle.Rear);
            if (Near(p, r.Right, mid.Y, grip)) return (selected, LoadingHandle.Front);
        }

        var (along, across) = ToMillimetres(p);
        return (_model.ItemAt(across, along), LoadingHandle.None);
    }

    private static bool Near(Point p, float x, float y, int radius) => Math.Abs(p.X - x) <= radius && Math.Abs(p.Y - y) <= radius;

    // ---- mouse and keyboard ------------------------------------------------------------------

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left || IsScanning) return;
        var (item, handle) = HitTest(e.Location);
        var before = _model.Selected;
        if (item == null)
        {
            _model.Select(null);
            if (before != null) SelectionChanged?.Invoke(this, new LoadingItemEventArgs(null));
            return;
        }

        if (!item.Selected)
        {
            _model.Select(item);
            SelectionChanged?.Invoke(this, new LoadingItemEventArgs(item));
        }

        _dragItem = item;
        _dragHandle = handle;
        var (along, across) = ToMillimetres(e.Location);
        _grabX = across - item.X;
        _grabY = along - item.Y;
        _changed = false;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsScanning) return;
        if (_dragItem == null)
        {
            var (item, handle) = HitTest(e.Location);
            Cursor = handle switch
            {
                LoadingHandle.Left or LoadingHandle.Right => Cursors.SizeNS,
                LoadingHandle.Rear or LoadingHandle.Front => Cursors.SizeWE,
                _ => item != null ? Cursors.SizeAll : Cursors.Default
            };
            if (item != null && handle == LoadingHandle.None) _tip.Show(this, $"{item.Width:0} × {item.Length:0} mm", new Point(e.X + S(14), e.Y - S(28)));
            else _tip.Hide();
            return;
        }

        _tip.Hide();
        var (mmAlong, mmAcross) = ToMillimetres(e.Location);
        bool moved;
        switch (_dragHandle)
        {
            case LoadingHandle.Left: moved = _model.Resize(_dragItem, LoadingHandle.Left, mmAcross); break;
            case LoadingHandle.Right: moved = _model.Resize(_dragItem, LoadingHandle.Right, mmAcross); break;
            case LoadingHandle.Rear: moved = _model.Resize(_dragItem, LoadingHandle.Rear, mmAlong); break;
            case LoadingHandle.Front: moved = _model.Resize(_dragItem, LoadingHandle.Front, mmAlong); break;
            default: moved = _model.Move(_dragItem, mmAcross - _grabX, mmAlong - _grabY); break;
        }

        _changed |= moved;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragItem == null) return;
        var item = _dragItem;
        _dragItem = null;
        Capture = false;
        if (_changed) ItemChanged?.Invoke(this, new LoadingItemEventArgs(item));
        if (_changed && _autoScan && _model.ShouldScan) ScanSensors();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _tip.Hide();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Delete or Keys.PageDown:
                return true;
        }

        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (IsScanning) return;
        var item = _model.Selected;
        var step = e.Shift ? 1.0 : 5.0;
        var rtl = RightToLeft == RightToLeft.Yes ? -1 : 1;
        switch (e.KeyCode)
        {
            case Keys.Delete:
                RemoveSelected();
                break;
            case Keys.Left when item != null:
                Nudge(item, 0, -step * rtl);
                break;
            case Keys.Right when item != null:
                Nudge(item, 0, step * rtl);
                break;
            case Keys.Up when item != null:
                Nudge(item, -step, 0);
                break;
            case Keys.Down when item != null:
                Nudge(item, step, 0);
                break;
            case Keys.PageDown when _model.Items.Count > 0:
            {
                var index = item == null ? 0 : (_model.Items.ToList().IndexOf(item) + 1) % _model.Items.Count;
                _model.Select(_model.Items[index]);
                SelectionChanged?.Invoke(this, new LoadingItemEventArgs(_model.Items[index]));
                break;
            }
            default:
                return;
        }

        e.Handled = true;
    }

    private void Nudge(LoadingItem item, double acrossMm, double alongMm)
    {
        if (!_model.Move(item, item.X + acrossMm, item.Y + alongMm)) return;
        ItemChanged?.Invoke(this, new LoadingItemEventArgs(item));
        if (_autoScan && _model.ShouldScan) ScanSensors();
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () =>
        {
            var selected = _model.Selected;
            var text = $"{_model.Items.Count} loads on a {_model.Width:0} by {_model.Length:0} mm table";
            return selected == null ? text : $"{text}; selected {selected.Width:0} by {selected.Length:0} mm at {selected.X:0}, {selected.Y:0}";
        }, name: () => "Loading table");

    // ---- painting ----------------------------------------------------------------------------

    private Color ZoneColor(int index, int count)
    {
        if (_zoneColors.Count > 0) return _zoneColors[Math.Min(_zoneColors.Count - 1, index * _zoneColors.Count / Math.Max(1, count))];
        var c = Colors;
        return Chrome.Blend(c.Warning, c.Danger, count <= 1 ? 0.5 : index / (double)(count - 1));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var surface = Parent?.BackColor ?? c.Surface;
        g.Clear(surface);
        var l = Layout();
        if (l.table.Width < 20 || l.table.Height < 20) return;
        var tableBack = Color.FromArgb(22, 24, 28);
        using (var brush = new SolidBrush(tableBack)) g.FillRectangle(brush, l.table);

        if (_showZones)
        {
            DrawZones(g, l.topBand, _model.TopZoneCount, "Top", c, surface);
            DrawZones(g, l.bottomBand, _model.BottomZoneCount, "Bottom", c, surface);
        }

        // Sensor strip: a column of grey dots at the end of the table.
        using (var stripBrush = new SolidBrush(Chrome.Blend(tableBack, c.Border, 0.35))) g.FillRectangle(stripBrush, l.strip);
        var sensorHit = new bool[_model.SensorCount];
        var selected = _model.Selected;
        var hitting = selected == null ? Array.Empty<int>() : _model.SensorsHitting(selected).ToArray();
        foreach (var s in hitting) sensorHit[s] = true;
        if (_showSensors)
        {
            for (var s = 0; s < _model.SensorCount; s++)
            {
                var y = l.table.Y + (float)(_model.SensorX(s) * l.scale);
                var d = S(7);
                var rect = new RectangleF(l.strip.X + (l.strip.Width - d) / 2f, y - d / 2f, d, d);
                using var dot = new SolidBrush(sensorHit[s] ? Color.FromArgb(235, 40, 40) : Color.FromArgb(150, 155, 160));
                g.FillEllipse(dot, rect);
            }

            foreach (var f in _flashes)
            {
                var y = l.table.Y + (float)(_model.SensorX(f.Sensor) * l.scale);
                var alpha = Math.Max(0, 230 - f.Age * 16);
                using var line = new Pen(Color.FromArgb(alpha, 235, 40, 40), Math.Max(2f, S(3)));
                g.DrawLine(line, l.table.Right - S(26) + f.Age * S(1), y, l.strip.Right - S(4), y);
            }
        }

        var state = g.Save();
        g.IntersectClip(Rectangle.Inflate(l.table, 0, 0));
        foreach (var item in _model.Items.Where(i => !i.Selected)) DrawItem(g, item, false, c);
        g.Restore(state);
        if (selected != null)
        {
            g.IntersectClip(Rectangle.Union(l.table, l.strip));
            DrawItem(g, selected, true, c);
            g.ResetClip();
            DrawSelectionDecorations(g, selected, l, hitting, c, surface);
        }

        using var border = new Pen(c.Border);
        g.DrawRectangle(border, l.table.X, l.table.Y, l.table.Width - 1, l.table.Height - 1);
        if (Focused) Chrome.DrawFocusRing(g, new Rectangle(0, 0, Width, Height), c, 2);
        if (IsScanning) Chrome.DrawText(g, "Scanning…", BoldFont, new Rectangle(l.table.X, l.table.Y + S(4), l.table.Width - l.strip.Width, S(20)), Color.White, ContentAlignment.MiddleCenter);
    }

    private void DrawZones(Graphics g, Rectangle band, int count, string name, ControlColors c, Color surface)
    {
        if (count <= 0) return;
        var w = band.Width / (float)count;
        for (var i = 0; i < count; i++)
        {
            var r = new RectangleF(band.X + i * w + 1, band.Y, Math.Max(2f, w - 2), band.Height);
            using var brush = new SolidBrush(ZoneColor(i, count));
            g.FillRectangle(brush, r);
        }

        Chrome.DrawText(g, name, Font, new Rectangle(0, band.Y - S(2), band.X - S(6), band.Height + S(4)), c.Muted, ContentAlignment.MiddleRight, back: surface);
    }

    private void DrawItem(Graphics g, LoadingItem item, bool selected, ControlColors c)
    {
        var r = ItemRect(item);
        var blue = selected ? Color.FromArgb(185, 80, 150, 235) : Color.FromArgb(110, 60, 110, 200);
        using (var fill = new SolidBrush(blue)) g.FillRectangle(fill, r);
        using (var pen = new Pen(selected ? Color.White : Color.FromArgb(200, 140, 170, 230), selected ? Math.Max(2f, S(2)) : 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
        if (r.Width > S(60) && r.Height > S(18))
            Chrome.DrawText(g, $"{item.Width:0} × {item.Length:0}", Font, Rectangle.Round(r), Color.White, ContentAlignment.MiddleCenter);
    }

    private void DrawSelectionDecorations(Graphics g, LoadingItem item, (Rectangle table, double scale, Rectangle topBand, Rectangle bottomBand, Rectangle strip) l, int[] hitting, ControlColors c, Color surface)
    {
        var r = ItemRect(item);
        var d = _model.Distances(item);
        var small = Font;
        void Label(string text, float cx, float cy, int anchor = 0)
        {
            var w = Chrome.MeasureText(text, small) + S(6);
            var left = anchor < 0 ? cx - w : anchor > 0 ? cx : cx - w / 2f;
            var box = new Rectangle((int)left, (int)(cy - small.Height / 2), w, small.Height);
            using var back = new SolidBrush(Color.FromArgb(18, 20, 24));
            g.FillRectangle(back, box);
            Chrome.DrawText(g, text, small, box, Color.White, ContentAlignment.MiddleCenter, back: Color.FromArgb(18, 20, 24));
        }

        Label($"{d.Left:0}", r.X + r.Width / 2, r.Y - small.Height / 2f - S(9));
        Label($"{d.Right:0}", r.X + r.Width / 2, r.Bottom + small.Height / 2f + S(9));
        Label($"{d.Rear:0}", r.X - S(11), r.Y + r.Height / 2, -1);
        Label($"{d.Front:0}", r.Right + S(11), r.Y + r.Height / 2, 1);

        // Resize handles: four small arrows at the middle of each edge.
        var grip = S(6);
        using var arrow = new SolidBrush(Color.White);
        var mid = new PointF(r.X + r.Width / 2, r.Y + r.Height / 2);
        g.FillPolygon(arrow, new[] { new PointF(mid.X - grip, r.Y), new PointF(mid.X + grip, r.Y), new PointF(mid.X, r.Y - grip) });
        g.FillPolygon(arrow, new[] { new PointF(mid.X - grip, r.Bottom), new PointF(mid.X + grip, r.Bottom), new PointF(mid.X, r.Bottom + grip) });
        g.FillPolygon(arrow, new[] { new PointF(r.X, mid.Y - grip), new PointF(r.X, mid.Y + grip), new PointF(r.X - grip, mid.Y) });
        g.FillPolygon(arrow, new[] { new PointF(r.Right, mid.Y - grip), new PointF(r.Right, mid.Y + grip), new PointF(r.Right + grip, mid.Y) });

        if (hitting.Length > 0 && _showSensors)
        {
            var first = hitting[0];
            var last = hitting[^1];
            var x = l.strip.Right + S(4);
            var y0 = l.table.Y + (float)(_model.SensorX(first) * l.scale);
            var y1 = l.table.Y + (float)(_model.SensorX(last) * l.scale);
            Chrome.DrawText(g, (first + 1).ToString(CultureInfo.CurrentCulture), small, new Rectangle(x, (int)y0 - small.Height / 2, S(30), small.Height), Color.FromArgb(235, 40, 40), back: surface);
            if (last != first) Chrome.DrawText(g, (last + 1).ToString(CultureInfo.CurrentCulture), small, new Rectangle(x, (int)y1 - small.Height / 2, S(30), small.Height), Color.FromArgb(235, 40, 40), back: surface);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _scanTimer.Dispose();
            _tip.Dispose();
        }

        base.Dispose(disposing);
    }
}
