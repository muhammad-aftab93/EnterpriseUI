using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Theming;
using EnterpriseUI.WinForms;

namespace EnterpriseUI.WinForms;

internal static class SpecializedSupport
{
    public static Color ParseColor(string? html, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(html)) return fallback;
        try { return ColorTranslator.FromHtml(html); }
        catch (Exception) { return fallback; }
    }
}

/// <summary>Accessible object for a painted control that exposes painted items as children.</summary>
internal sealed class SpecializedAccessibleObject : Control.ControlAccessibleObject
{
    private readonly Control _owner;
    private readonly AccessibleRole _role;
    private readonly Func<int>? _count;
    private readonly Func<SpecializedAccessibleObject, int, AccessibleObject?>? _child;
    private readonly Func<int>? _selected;
    private readonly Func<string?>? _value;
    private readonly Func<string?>? _description;

    public SpecializedAccessibleObject(
        Control owner,
        AccessibleRole role,
        Func<int>? count = null,
        Func<SpecializedAccessibleObject, int, AccessibleObject?>? child = null,
        Func<int>? selected = null,
        Func<string?>? value = null,
        Func<string?>? description = null) : base(owner)
    {
        _owner = owner;
        _role = role;
        _count = count;
        _child = child;
        _selected = selected;
        _value = value;
        _description = description;
    }

    public override AccessibleRole Role => _role;
    public override string? Value => _value != null ? _value() : base.Value;
    public override string? Description => _description != null ? _description() : base.Description;

    public override int GetChildCount() => _count != null ? _count() : base.GetChildCount();

    public override AccessibleObject? GetChild(int index)
    {
        if (_child == null) return base.GetChild(index);
        return index < 0 || index >= GetChildCount() ? null : _child(this, index);
    }

    public override AccessibleObject? GetFocused()
    {
        var index = _selected?.Invoke() ?? -1;
        return _owner.Focused && index >= 0 && index < GetChildCount() ? GetChild(index) : base.GetFocused();
    }

    public override AccessibleObject? GetSelected()
    {
        var index = _selected?.Invoke() ?? -1;
        return index >= 0 && index < GetChildCount() ? GetChild(index) : base.GetSelected();
    }

    public override AccessibleObject? HitTest(int x, int y)
    {
        var count = GetChildCount();
        for (var i = 0; i < count; i++)
        {
            var child = GetChild(i);
            if (child != null && child.Bounds.Contains(x, y)) return child;
        }

        return base.HitTest(x, y);
    }

    public override AccessibleObject? Navigate(AccessibleNavigation navdir)
    {
        if (_child == null) return base.Navigate(navdir);
        return navdir switch
        {
            AccessibleNavigation.FirstChild => GetChild(0),
            AccessibleNavigation.LastChild => GetChild(GetChildCount() - 1),
            _ => base.Navigate(navdir)
        };
    }
}

/// <summary>Accessible object for one painted item (task, card, marker, appointment, node, button).</summary>
internal sealed class SpecializedItemAccessibleObject : AccessibleObject
{
    private readonly Control _owner;
    private readonly AccessibleObject _parent;
    private readonly int _index;
    private readonly AccessibleRole _role;
    private readonly Func<string?> _name;
    private readonly Func<Rectangle> _bounds;
    private readonly Func<string?>? _value;
    private readonly Func<string?>? _description;
    private readonly Func<bool>? _selected;
    private readonly Action? _onSelect;
    private readonly Action? _onInvoke;
    private readonly string? _defaultAction;

    public SpecializedItemAccessibleObject(
        Control owner,
        AccessibleObject parent,
        int index,
        AccessibleRole role,
        Func<string?> name,
        Func<Rectangle> bounds,
        Func<string?>? value = null,
        Func<string?>? description = null,
        Func<bool>? selected = null,
        Action? onSelect = null,
        Action? onInvoke = null,
        string? defaultAction = null)
    {
        _owner = owner;
        _parent = parent;
        _index = index;
        _role = role;
        _name = name;
        _bounds = bounds;
        _value = value;
        _description = description;
        _selected = selected;
        _onSelect = onSelect;
        _onInvoke = onInvoke;
        _defaultAction = defaultAction;
    }

    public override AccessibleObject? Parent => _parent;
    public override AccessibleRole Role => _role;
    public override string? Name { get => _name(); set { } }
    public override string? Value { get => _value?.Invoke(); set { } }
    public override string? Description => _description?.Invoke();
    public override string? DefaultAction => _defaultAction;

    public override Rectangle Bounds
    {
        get
        {
            var bounds = _bounds();
            return _owner.IsHandleCreated ? _owner.RectangleToScreen(bounds) : bounds;
        }
    }

    public override AccessibleStates State
    {
        get
        {
            var state = AccessibleStates.Focusable;
            if (_selected != null)
            {
                state |= AccessibleStates.Selectable;
                if (_selected())
                {
                    state |= AccessibleStates.Selected;
                    if (_owner.Focused) state |= AccessibleStates.Focused;
                }
            }

            if (!_owner.ClientRectangle.IntersectsWith(_bounds())) state |= AccessibleStates.Offscreen;
            return state;
        }
    }

    public override void DoDefaultAction() => (_onInvoke ?? _onSelect)?.Invoke();

    public override void Select(AccessibleSelection flags)
    {
        if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.TakeFocus | AccessibleSelection.AddSelection)) == 0) return;
        _owner.Focus();
        _onSelect?.Invoke();
    }

    public override AccessibleObject? Navigate(AccessibleNavigation navdir) => navdir switch
    {
        AccessibleNavigation.Next or AccessibleNavigation.Down or AccessibleNavigation.Right => _parent.GetChild(_index + 1),
        AccessibleNavigation.Previous or AccessibleNavigation.Up or AccessibleNavigation.Left => _parent.GetChild(_index - 1),
        _ => base.Navigate(navdir)
    };
}

public sealed class GanttTaskItem
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int StartDay { get; set; }
    public int DurationDays { get; set; }
    public int ProgressPercent { get; set; }
    public string? DependsOnId { get; set; }
    public bool IsCriticalPath { get; set; }
}

/// <summary>
/// Clean-room GDI+ double-buffered Gantt View control.
/// Renders task hierarchy split, timeline header, progress bars, dependency arrows, and critical path.
/// Up/Down/Home/End/PageUp/PageDown select tasks and the mouse wheel scrolls.
/// </summary>
public class EnterpriseGanttControl : Control, IThemeableControl
{
    private readonly EventHandler<ITheme> _themeHandler;
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private bool _highlightCriticalPath = true;
    private int _totalTimelineDays = 30;
    private int _selectedIndex = -1;
    private int _scrollRow;
    private int _wheelRemainder;

    public string? ThemeOverride { get; set; }

    public bool HighlightCriticalPath
    {
        get => _highlightCriticalPath;
        set
        {
            if (_highlightCriticalPath == value) return;
            _highlightCriticalPath = value;
            Invalidate();
        }
    }

    public int TotalTimelineDays
    {
        get => _totalTimelineDays;
        set
        {
            if (_totalTimelineDays == value) return;
            _totalTimelineDays = value;
            Invalidate();
        }
    }

    public List<GanttTaskItem> Tasks { get; } = new();

    public int SelectedIndex
    {
        get => _selectedIndex;
        set => SelectTask(value);
    }

    public GanttTaskItem? SelectedTask => _selectedIndex >= 0 && _selectedIndex < Tasks.Count ? Tasks[_selectedIndex] : null;

    public event EventHandler? SelectedIndexChanged;

    private readonly struct GanttLayout
    {
        public GanttLayout(int splitX, int headerH, int rowH, int legendH, int bodyH, float dayWidth)
        {
            SplitX = splitX;
            HeaderH = headerH;
            RowH = rowH;
            LegendH = legendH;
            BodyH = bodyH;
            DayWidth = dayWidth;
        }

        public int SplitX { get; }
        public int HeaderH { get; }
        public int RowH { get; }
        public int LegendH { get; }
        public int BodyH { get; }
        public float DayWidth { get; }
        public int VisibleRows => Math.Max(1, BodyH / RowH);
    }

    public EnterpriseGanttControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        DoubleBuffered = true;
        TabStop = true;
        Size = new Size(780, 320);
        AccessibleRole = AccessibleRole.List;
        AccessibleName = "Gantt chart";

        Tasks.AddRange(new[]
        {
            new GanttTaskItem { Id = "T1", Title = "1. Architecture & Token Spec", StartDay = 1, DurationDays = 5, ProgressPercent = 100, IsCriticalPath = true },
            new GanttTaskItem { Id = "T2", Title = "2. Virtualized Grid Engine", StartDay = 6, DurationDays = 8, ProgressPercent = 90, DependsOnId = "T1", IsCriticalPath = true },
            new GanttTaskItem { Id = "T3", Title = "3. Theme & Palette Compiler", StartDay = 5, DurationDays = 6, ProgressPercent = 85, DependsOnId = "T1", IsCriticalPath = false },
            new GanttTaskItem { Id = "T4", Title = "4. Charting & GIS Layers", StartDay = 11, DurationDays = 7, ProgressPercent = 70, DependsOnId = "T3", IsCriticalPath = false },
            new GanttTaskItem { Id = "T5", Title = "5. Live Code Generator Studio", StartDay = 14, DurationDays = 8, ProgressPercent = 80, DependsOnId = "T2", IsCriticalPath = true },
            new GanttTaskItem { Id = "T6", Title = "6. WCAG 2.2 AA & Perf QA Audit", StartDay = 22, DurationDays = 6, ProgressPercent = 65, DependsOnId = "T5", IsCriticalPath = true }
        });

        _themeHandler = (_, t) => OnThemeChanged(t);
        ThemeManager.Instance.ThemeChanged += _themeHandler;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeManager.Instance.ThemeChanged -= _themeHandler;
        base.Dispose(disposing);
    }

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        Invalidate();
    }

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    private GanttLayout GetLayout()
    {
        var rowH = S(38);
        var headerH = S(34);
        var legendH = _highlightCriticalPath ? S(24) : 0;
        var bodyH = Math.Max(rowH, Height - headerH - legendH);
        var splitX = S(240);
        var timelineW = Math.Max(S(100), Width - splitX - S(16));
        return new GanttLayout(splitX, headerH, rowH, legendH, bodyH, (float)timelineW / Math.Max(1, _totalTimelineDays));
    }

    private int MaxScroll(in GanttLayout layout) => Math.Max(0, Tasks.Count - layout.VisibleRows);

    private void ScrollTo(int row)
    {
        var value = Math.Clamp(row, 0, MaxScroll(GetLayout()));
        if (value == _scrollRow) return;
        _scrollRow = value;
        Invalidate();
    }

    private void EnsureVisible(int index)
    {
        var layout = GetLayout();
        if (index < _scrollRow) _scrollRow = index;
        else if (index >= _scrollRow + layout.VisibleRows) _scrollRow = index - layout.VisibleRows + 1;
        _scrollRow = Math.Clamp(_scrollRow, 0, MaxScroll(layout));
    }

    private void SelectTask(int index)
    {
        index = Tasks.Count == 0 ? -1 : Math.Clamp(index, -1, Tasks.Count - 1);
        if (index == _selectedIndex) return;
        _selectedIndex = index;
        if (index >= 0)
        {
            EnsureVisible(index);
            if (IsHandleCreated)
            {
                AccessibilityNotifyClients(AccessibleEvents.Focus, index);
                AccessibilityNotifyClients(AccessibleEvents.Selection, index);
            }
        }

        SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) switch
    {
        Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown => true,
        _ => base.IsInputKey(keyData)
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Tasks.Count == 0) return;
        var page = GetLayout().VisibleRows;
        var current = Math.Clamp(_selectedIndex, 0, Tasks.Count - 1);
        int target;
        switch (e.KeyCode)
        {
            case Keys.Up: target = _selectedIndex < 0 ? 0 : current - 1; break;
            case Keys.Down: target = _selectedIndex < 0 ? 0 : current + 1; break;
            case Keys.PageUp: target = current - page; break;
            case Keys.PageDown: target = current + page; break;
            case Keys.Home: target = 0; break;
            case Keys.End: target = Tasks.Count - 1; break;
            default: return;
        }

        SelectTask(Math.Clamp(target, 0, Tasks.Count - 1));
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        var layout = GetLayout();
        if (e.Y < layout.HeaderH || e.Y >= layout.HeaderH + layout.BodyH) return;
        var row = _scrollRow + (e.Y - layout.HeaderH) / layout.RowH;
        if (row < Tasks.Count) SelectTask(row);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _wheelRemainder += e.Delta;
        var steps = _wheelRemainder / 120;
        if (steps == 0) return;
        _wheelRemainder -= steps * 120;
        ScrollTo(_scrollRow - steps * 3);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new SpecializedAccessibleObject(this, AccessibleRole.List, () => Tasks.Count, CreateTaskAccessible, () => _selectedIndex);

    private AccessibleObject? CreateTaskAccessible(SpecializedAccessibleObject parent, int index)
    {
        var task = Tasks[index];
        return new SpecializedItemAccessibleObject(
            this, parent, index, AccessibleRole.ListItem,
            () => task.Title,
            () => TaskRowBounds(index),
            value: () => $"Day {task.StartDay} to {task.StartDay + Math.Max(1, task.DurationDays) - 1}, {task.ProgressPercent}% complete" + (task.IsCriticalPath ? ", critical path" : string.Empty),
            selected: () => _selectedIndex == index,
            onSelect: () => SelectTask(index),
            defaultAction: "Select");
    }

    private Rectangle TaskRowBounds(int index)
    {
        var layout = GetLayout();
        return new Rectangle(0, layout.HeaderH + (index - _scrollRow) * layout.RowH, Width, layout.RowH);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Chrome.Prepare(g);

        var bg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Surface, Color.White);
        var headerBg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.SurfaceAlt, Color.FromArgb(245, 247, 250));
        var fg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.TextColor, Color.Black);
        var border = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.BorderColor, Color.LightGray);
        var primary = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Primary, Color.FromArgb(0, 120, 212));
        var danger = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Danger, Color.FromArgb(210, 50, 50));

        g.Clear(bg);

        var layout = GetLayout();
        _scrollRow = Math.Clamp(_scrollRow, 0, MaxScroll(layout));
        var splitX = layout.SplitX;
        var headerH = layout.HeaderH;
        var rowH = layout.RowH;
        var dayWidth = layout.DayWidth;
        var bodyBottom = headerH + layout.BodyH;
        var gridBottom = Height - layout.LegendH;

        using var headerBrush = new SolidBrush(headerBg);
        using var borderPen = new Pen(border);
        using var textBrush = new SolidBrush(fg);
        using var boldFont = new Font(Font, FontStyle.Bold);
        using var nameFormat = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

        g.FillRectangle(headerBrush, 0, 0, Width, headerH);
        g.DrawLine(borderPen, 0, headerH, Width, headerH);
        g.DrawLine(borderPen, splitX, 0, splitX, gridBottom);
        g.DrawString("WBS Task Name", boldFont, textBrush, S(10), S(9));

        for (var d = 0; d <= _totalTimelineDays; d += 5)
        {
            var dx = splitX + d * dayWidth;
            g.DrawLine(borderPen, dx, 0, dx, gridBottom);
            if (d < _totalTimelineDays)
            {
                g.DrawString($"Day {d + 1}", Font, textBrush, dx + S(4), S(9));
            }
        }

        var barRects = new Dictionary<string, RectangleF>();
        for (var i = 0; i < Tasks.Count; i++)
        {
            var t = Tasks[i];
            var y = headerH + (i - _scrollRow) * rowH;
            var bx = splitX + (t.StartDay - 1) * dayWidth;
            var bw = Math.Max(S(14), t.DurationDays * dayWidth);
            barRects[t.Id] = new RectangleF(bx, y + S(8), bw, rowH - S(16));
        }

        g.SetClip(new Rectangle(0, headerH + 1, Width, Math.Max(1, layout.BodyH - 1)));
        using var focusPen = new Pen(primary, Chrome.FocusWidthFor(g));
        for (var i = _scrollRow; i < Tasks.Count; i++)
        {
            var t = Tasks[i];
            var y = headerH + (i - _scrollRow) * rowH;
            if (y >= bodyBottom) break;

            if (i == _selectedIndex)
            {
                using var selBrush = new SolidBrush(Color.FromArgb(32, primary));
                g.FillRectangle(selBrush, 0, y, Width, rowH);
                if (Focused) g.DrawRectangle(focusPen, 1, y + 1, Width - 3, rowH - 3);
            }

            g.DrawLine(borderPen, 0, y + rowH, Width, y + rowH);
            g.DrawString($"{t.Title} ({t.ProgressPercent}%)", Font, textBrush, new RectangleF(S(10), y + S(10), splitX - S(16), rowH - S(12)), nameFormat);

            var barRect = barRects[t.Id];
            var critical = _highlightCriticalPath && t.IsCriticalPath;
            var barColor = critical ? danger : primary;
            using var trackBrush = new SolidBrush(Color.FromArgb(55, barColor));
            using var fillBrush = new SolidBrush(barColor);

            g.FillRectangle(trackBrush, barRect);
            g.FillRectangle(fillBrush, barRect.X, barRect.Y, barRect.Width * Math.Clamp(t.ProgressPercent / 100f, 0f, 1f), barRect.Height);
            if (critical)
            {
                using var hatch = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(150, Color.White), Color.Transparent);
                g.FillRectangle(hatch, barRect);
            }

            using var barPen = new Pen(barColor, 1.2f);
            g.DrawRectangle(barPen, barRect.X, barRect.Y, barRect.Width, barRect.Height);
        }

        // Draw dependency connectors
        using (var arrow = new AdjustableArrowCap(4, 4))
        using (var depPen = new Pen(fg, 1.5f) { CustomEndCap = arrow })
        {
            foreach (var t in Tasks)
            {
                if (!string.IsNullOrEmpty(t.DependsOnId) && barRects.TryGetValue(t.DependsOnId!, out var src) && barRects.TryGetValue(t.Id, out var dst))
                {
                    var midY = src.Y + src.Height / 2f;
                    var dstY = dst.Y + dst.Height / 2f;
                    g.DrawLines(depPen, new[]
                    {
                        new PointF(src.Right, midY),
                        new PointF(src.Right + S(8), midY),
                        new PointF(src.Right + S(8), dstY),
                        new PointF(dst.Left, dstY)
                    });
                }
            }
        }

        g.ResetClip();

        if (Tasks.Count > layout.VisibleRows)
        {
            var trackW = S(4);
            var trackX = Width - trackW - S(2);
            var thumbH = Math.Max(S(16), (int)((long)layout.BodyH * layout.VisibleRows / Tasks.Count));
            var thumbY = headerH + (int)((long)(layout.BodyH - thumbH) * _scrollRow / Math.Max(1, MaxScroll(layout)));
            using var thumbBrush = new SolidBrush(Color.FromArgb(140, fg));
            g.FillRectangle(thumbBrush, trackX, thumbY, trackW, thumbH);
        }

        if (layout.LegendH > 0)
        {
            var ly = Height - layout.LegendH;
            g.FillRectangle(headerBrush, 0, ly, Width, layout.LegendH);
            g.DrawLine(borderPen, 0, ly, Width, ly);

            var swatchH = S(14);
            var swatchW = S(28);
            var swatchY = ly + (layout.LegendH - swatchH) / 2;
            var textY = ly + (layout.LegendH - Font.Height) / 2;
            var x = S(10);

            var critRect = new Rectangle(x, swatchY, swatchW, swatchH);
            using (var critTrack = new SolidBrush(Color.FromArgb(55, danger)))
            using (var critFill = new SolidBrush(danger))
            using (var critHatch = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(150, Color.White), Color.Transparent))
            using (var critPen = new Pen(danger, 1.2f))
            {
                g.FillRectangle(critTrack, critRect);
                g.FillRectangle(critFill, critRect.X, critRect.Y, critRect.Width / 2, critRect.Height);
                g.FillRectangle(critHatch, critRect);
                g.DrawRectangle(critPen, critRect);
            }

            const string critText = "Critical path";
            g.DrawString(critText, Font, textBrush, critRect.Right + S(6), textY);
            x = critRect.Right + S(6) + (int)g.MeasureString(critText, Font).Width + S(20);

            var normRect = new Rectangle(x, swatchY, swatchW, swatchH);
            using (var normTrack = new SolidBrush(Color.FromArgb(55, primary)))
            using (var normFill = new SolidBrush(primary))
            using (var normPen = new Pen(primary, 1.2f))
            {
                g.FillRectangle(normTrack, normRect);
                g.FillRectangle(normFill, normRect.X, normRect.Y, normRect.Width / 2, normRect.Height);
                g.DrawRectangle(normPen, normRect);
            }

            g.DrawString("Other task (filled = progress)", Font, textBrush, normRect.Right + S(6), textY);
        }

        g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
    }
}

public enum BarcodeSymbology
{
    QrCode2D,
    Code128Linear,
    DataMatrix2D
}

/// <summary>
/// Clean-room GDI+ Barcode Renderer. Code 128 (subsets B and C), QR Code (ISO 18004, versions 1-40, level M) and
/// Data Matrix ECC200 (ASCII encodation, square 10x10 to 144x144) are encoded to their standards.
/// Payloads that do not fit render an error placeholder.
/// </summary>
public class EnterpriseBarcodeControl : Control, IThemeableControl
{
    private readonly EventHandler<ITheme> _themeHandler;
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private string _payload = "ENTERPRISE-UI-2026-PRO";
    private BarcodeSymbology _symbology = BarcodeSymbology.Code128Linear;
    private int[]? _elements;
    private bool[,]? _matrix;
    private int _matrixQuietZone;
    private string? _encodingError;

    public string? ThemeOverride { get; set; }

    public string Payload
    {
        get => _payload;
        set
        {
            _payload = value ?? string.Empty;
            RefreshEncoding();
        }
    }

    public BarcodeSymbology Symbology
    {
        get => _symbology;
        set
        {
            _symbology = value;
            RefreshEncoding();
        }
    }

    /// <summary>True when the current symbology has an encoder (Code 128, QR Code and Data Matrix are all implemented).</summary>
    public bool IsSymbologySupported => _symbology is BarcodeSymbology.Code128Linear or BarcodeSymbology.QrCode2D or BarcodeSymbology.DataMatrix2D;

    /// <summary>Why the symbol cannot be drawn (unsupported symbology or unencodable payload); null when it renders.</summary>
    public string? EncodingError => _encodingError;

    public EnterpriseBarcodeControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
        Size = new Size(320, 220);
        AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "Barcode";
        _themeHandler = (_, t) => OnThemeChanged(t);
        ThemeManager.Instance.ThemeChanged += _themeHandler;
        RefreshEncoding();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeManager.Instance.ThemeChanged -= _themeHandler;
        base.Dispose(disposing);
    }

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        Invalidate();
    }

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    private void RefreshEncoding()
    {
        _elements = null;
        _matrix = null;
        switch (_symbology)
        {
            case BarcodeSymbology.Code128Linear:
                if (Code128Encoder.TryEncode(_payload, out var elements, out var error))
                {
                    _elements = elements;
                    _encodingError = null;
                }
                else
                {
                    _encodingError = error;
                }

                break;
            case BarcodeSymbology.QrCode2D:
                if (QrCodeEncoder.TryEncode(_payload, out var qr, out var qrError))
                {
                    _matrix = qr;
                    _matrixQuietZone = QrCodeEncoder.QuietZoneModules;
                    _encodingError = null;
                }
                else
                {
                    _encodingError = qrError;
                }

                break;
            case BarcodeSymbology.DataMatrix2D:
                if (DataMatrixEncoder.TryEncode(_payload, out var dm, out var dmError))
                {
                    _matrix = dm;
                    _matrixQuietZone = DataMatrixEncoder.QuietZoneModules;
                    _encodingError = null;
                }
                else
                {
                    _encodingError = dmError;
                }

                break;
            default:
                _encodingError = $"{_symbology} is not supported.";
                break;
        }

        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new SpecializedAccessibleObject(
        this, AccessibleRole.Graphic,
        value: () => _payload,
        description: () => _encodingError ?? $"{_symbology} barcode encoding {_payload}");

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Chrome.Prepare(g);
        var bg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Surface, Color.White);
        var fg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.TextColor, Color.Black);
        var border = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.BorderColor, Color.LightGray);

        g.Clear(bg);
        using var fgBrush = new SolidBrush(fg);
        using var borderPen = new Pen(border);
        using var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };

        var margin = S(16);
        var labelH = S(28);
        var area = new Rectangle(margin, margin, Math.Max(1, Width - margin * 2), Math.Max(S(40), Height - margin * 2 - labelH));

        string? placeholder = _encodingError;
        if (_elements != null)
        {
            var total = Code128Encoder.QuietZoneModules * 2;
            foreach (var width in _elements) total += width;
            var moduleW = area.Width / total;
            if (moduleW < 1)
            {
                placeholder = "Barcode is too wide for this control. Enlarge the control or shorten the payload.";
            }
            else
            {
                var symbolW = moduleW * total;
                var x = area.X + (area.Width - symbolW) / 2;
                var oldSmoothing = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.None;
                using (var white = new SolidBrush(Color.White))
                using (var black = new SolidBrush(Color.Black))
                {
                    g.FillRectangle(white, x, area.Y, symbolW, area.Height);
                    x += Code128Encoder.QuietZoneModules * moduleW;
                    for (var k = 0; k < _elements.Length; k++)
                    {
                        var w = _elements[k] * moduleW;
                        if ((k & 1) == 0) g.FillRectangle(black, x, area.Y, w, area.Height);
                        x += w;
                    }
                }

                g.SmoothingMode = oldSmoothing;
            }
        }
        else if (_matrix != null)
        {
            var modules = _matrix.GetLength(0);
            var total = modules + _matrixQuietZone * 2;
            var moduleSize = Math.Min(area.Width, area.Height) / total;
            if (moduleSize < 1)
            {
                placeholder = "Barcode is too large for this control. Enlarge the control or shorten the payload.";
            }
            else
            {
                var symbolSize = moduleSize * total;
                var originX = area.X + (area.Width - symbolSize) / 2;
                var originY = area.Y + (area.Height - symbolSize) / 2;
                var oldSmoothing = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.None;
                using (var white = new SolidBrush(Color.White))
                using (var black = new SolidBrush(Color.Black))
                {
                    g.FillRectangle(white, originX, originY, symbolSize, symbolSize);
                    var offset = _matrixQuietZone * moduleSize;
                    for (var row = 0; row < modules; row++)
                    {
                        var col = 0;
                        while (col < modules)
                        {
                            if (!_matrix[row, col])
                            {
                                col++;
                                continue;
                            }

                            var start = col;
                            while (col < modules && _matrix[row, col]) col++;
                            g.FillRectangle(black, originX + offset + start * moduleSize, originY + offset + row * moduleSize, (col - start) * moduleSize, moduleSize);
                        }
                    }
                }

                g.SmoothingMode = oldSmoothing;
            }
        }

        if (placeholder != null)
        {
            using var dashPen = new Pen(border) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(dashPen, area);
            g.DrawString(placeholder, Font, fgBrush, area, centered);
        }

        g.DrawString($"{_symbology}: {_payload}", Font, fgBrush, new RectangleF(0, Height - labelH, Width, labelH - S(6)), centered);
        g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
    }
}

/// <summary>
/// Clean-room GDI+ Interactive Kanban TaskBoard and EnterpriseCardView Control.
/// Arrow keys select cards, Enter advances a card, Shift+Left/Right moves it between lanes, and the wheel scrolls.
/// </summary>
public class EnterpriseKanbanBoardControl : Control, IThemeableControl
{
    public sealed class KanbanCard
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Lane { get; set; } = "Backlog";
        public string Owner { get; set; } = string.Empty;
        public string Priority { get; set; } = "High";
        public Rectangle Bounds { get; set; }
    }

    private readonly EventHandler<ITheme> _themeHandler;
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private readonly string[] _lanes = { "Backlog", "In Progress", "Code Review", "Production" };
    private KanbanCard? _selectedCard;
    private int _scrollY;
    private int _wheelRemainder;
    public List<KanbanCard> Cards { get; } = new();
    public string? ThemeOverride { get; set; }
    public event Action<KanbanCard>? CardAdvanced;
    public event EventHandler? SelectedCardChanged;

    public KanbanCard? SelectedCard
    {
        get => _selectedCard;
        set => SelectCard(value);
    }

    public EnterpriseKanbanBoardControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        DoubleBuffered = true;
        TabStop = true;
        Size = new Size(780, 280);
        AccessibleRole = AccessibleRole.List;
        AccessibleName = "Kanban board";

        Cards.AddRange(new[]
        {
            new KanbanCard { Id = "K-101", Title = "1M-Row Viewport Indexing", Lane = "Production", Owner = "Core Team", Priority = "Critical" },
            new KanbanCard { Id = "K-102", Title = "Multi-Format Live CodeGen", Lane = "Production", Owner = "DX Team", Priority = "High" },
            new KanbanCard { Id = "K-103", Title = "WCAG 2.2 AAA Contrast Audit", Lane = "Code Review", Owner = "A11y Lead", Priority = "High" },
            new KanbanCard { Id = "K-104", Title = "Banded Grid Header Export", Lane = "In Progress", Owner = "Grid Team", Priority = "Normal" },
            new KanbanCard { Id = "K-105", Title = "Offline ONNX Prompt Router", Lane = "Backlog", Owner = "AI Team", Priority = "High" }
        });

        _themeHandler = (_, t) => OnThemeChanged(t);
        ThemeManager.Instance.ThemeChanged += _themeHandler;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeManager.Instance.ThemeChanged -= _themeHandler;
        base.Dispose(disposing);
    }

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        Invalidate();
    }

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    // Positions every card, returns the content height so scrolling can be clamped.
    private int LayoutCards()
    {
        var margin = S(8);
        var laneW = Math.Max(S(96), (Width - S(20)) / _lanes.Length);
        var cardH = Math.Max(S(62), Font.Height * 2 + S(18));
        var pitch = cardH + S(8);
        var firstCardY = margin + S(36) - _scrollY;
        var maxCards = 0;
        for (var i = 0; i < _lanes.Length; i++)
        {
            var lx = margin + i * laneW;
            var cy = firstCardY;
            var count = 0;
            foreach (var card in Cards)
            {
                if (card.Lane != _lanes[i]) continue;
                card.Bounds = new Rectangle(lx + margin, cy, laneW - margin * 2 - S(8), cardH);
                cy += pitch;
                count++;
            }

            maxCards = Math.Max(maxCards, count);
        }

        return margin * 2 + S(36) + maxCards * pitch;
    }

    private void ClampScroll()
    {
        var contentH = LayoutCards();
        var clamped = Math.Clamp(_scrollY, 0, Math.Max(0, contentH - Height));
        if (clamped == _scrollY) return;
        _scrollY = clamped;
        LayoutCards();
    }

    private void EnsureVisible(KanbanCard card)
    {
        LayoutCards();
        var margin = S(8);
        if (card.Bounds.Top < margin) _scrollY -= margin - card.Bounds.Top;
        else if (card.Bounds.Bottom > Height - margin) _scrollY += card.Bounds.Bottom - (Height - margin);
        ClampScroll();
    }

    private void SelectCard(KanbanCard? card)
    {
        if (card != null && !Cards.Contains(card)) card = null;
        if (ReferenceEquals(card, _selectedCard)) return;
        _selectedCard = card;
        if (card != null)
        {
            EnsureVisible(card);
            if (IsHandleCreated)
            {
                var index = Cards.IndexOf(card);
                AccessibilityNotifyClients(AccessibleEvents.Focus, index);
                AccessibilityNotifyClients(AccessibleEvents.Selection, index);
            }
        }

        SelectedCardChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    private void MoveCard(KanbanCard card, string lane)
    {
        card.Lane = lane;
        CardAdvanced?.Invoke(card);
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, Cards.IndexOf(card));
        if (ReferenceEquals(card, _selectedCard)) EnsureVisible(card);
        Invalidate();
    }

    private void AdvanceCard(KanbanCard card)
    {
        var idx = Array.IndexOf(_lanes, card.Lane);
        MoveCard(card, _lanes[(idx + 1) % _lanes.Length]);
    }

    private List<KanbanCard> LaneCards(int lane) => lane < 0 || lane >= _lanes.Length
        ? new List<KanbanCard>()
        : Cards.Where(c => c.Lane == _lanes[lane]).ToList();

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) switch
    {
        Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End => true,
        _ => base.IsInputKey(keyData)
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Cards.Count == 0) return;

        var card = _selectedCard;
        var lane = card == null ? -1 : Array.IndexOf(_lanes, card.Lane);
        if (card == null || lane < 0)
        {
            if (e.KeyCode is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End)
            {
                for (var i = 0; i < _lanes.Length; i++)
                {
                    var first = LaneCards(i).FirstOrDefault();
                    if (first == null) continue;
                    SelectCard(first);
                    e.Handled = true;
                    return;
                }
            }

            return;
        }

        var cards = LaneCards(lane);
        var row = cards.IndexOf(card);
        switch (e.KeyCode)
        {
            case Keys.Up:
                SelectCard(cards[Math.Max(0, row - 1)]);
                break;
            case Keys.Down:
                SelectCard(cards[Math.Min(cards.Count - 1, row + 1)]);
                break;
            case Keys.Home:
                SelectCard(cards[0]);
                break;
            case Keys.End:
                SelectCard(cards[cards.Count - 1]);
                break;
            case Keys.Left:
            case Keys.Right:
                {
                    var step = e.KeyCode == Keys.Left ? -1 : 1;
                    if (e.Shift)
                    {
                        var target = lane + step;
                        if (target >= 0 && target < _lanes.Length) MoveCard(card, _lanes[target]);
                        break;
                    }

                    for (var next = lane + step; next >= 0 && next < _lanes.Length; next += step)
                    {
                        var neighbours = LaneCards(next);
                        if (neighbours.Count == 0) continue;
                        SelectCard(neighbours[Math.Min(row, neighbours.Count - 1)]);
                        break;
                    }

                    break;
                }

            case Keys.Enter:
            case Keys.Space:
                AdvanceCard(card);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        LayoutCards();
        foreach (var card in Cards)
        {
            if (card.Bounds.Contains(e.Location))
            {
                SelectCard(card);
                AdvanceCard(card);
                break;
            }
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _wheelRemainder += e.Delta;
        var steps = _wheelRemainder / 120;
        if (steps == 0) return;
        _wheelRemainder -= steps * 120;
        _scrollY -= steps * S(40);
        ClampScroll();
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new SpecializedAccessibleObject(
        this, AccessibleRole.List,
        count: () => Cards.Count,
        child: CreateCardAccessible,
        selected: () => _selectedCard == null ? -1 : Cards.IndexOf(_selectedCard));

    private AccessibleObject? CreateCardAccessible(SpecializedAccessibleObject parent, int index)
    {
        var card = Cards[index];
        return new SpecializedItemAccessibleObject(
            this, parent, index, AccessibleRole.ListItem,
            () => $"{card.Id} {card.Title}",
            () => { LayoutCards(); return card.Bounds; },
            value: () => card.Lane,
            description: () => $"Owner: {card.Owner}, priority {card.Priority}",
            selected: () => ReferenceEquals(_selectedCard, card),
            onSelect: () => SelectCard(card),
            onInvoke: () => AdvanceCard(card),
            defaultAction: "Advance to next lane");
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Chrome.Prepare(g);

        var bg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Background, Color.FromArgb(245, 247, 250));
        var surface = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Surface, Color.White);
        var fg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.TextColor, Color.Black);
        var border = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.BorderColor, Color.LightGray);
        var primary = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Primary, Color.FromArgb(0, 120, 212));

        g.Clear(bg);
        ClampScroll();
        var contentH = LayoutCards();
        var margin = S(8);
        var laneW = Math.Max(S(96), (Width - S(20)) / _lanes.Length);
        using var headerFont = new Font(Font, FontStyle.Bold);
        using var fgBrush = new SolidBrush(fg);
        using var surfaceBrush = new SolidBrush(surface);
        using var borderPen = new Pen(border);
        using var accentPen = new Pen(primary, 2f);
        using var focusPen = new Pen(primary, Chrome.FocusWidthFor(g));
        using var textFormat = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

        var laneHeight = Math.Max(Height - margin * 2, contentH - margin * 2);
        for (var i = 0; i < _lanes.Length; i++)
        {
            var lane = _lanes[i];
            var lx = margin + i * laneW;
            var laneRect = new Rectangle(lx, margin - _scrollY, laneW - margin, laneHeight);
            g.DrawRectangle(borderPen, laneRect);
            g.DrawString($"{lane} ({Cards.Count(c => c.Lane == lane)})", headerFont, fgBrush, new RectangleF(lx + S(10), laneRect.Y + S(8), laneRect.Width - S(14), headerFont.Height + S(2)), textFormat);

            foreach (var card in Cards.Where(c => c.Lane == lane))
            {
                var cardRect = card.Bounds;
                if (cardRect.Bottom < 0 || cardRect.Top > Height) continue;
                g.FillRectangle(surfaceBrush, cardRect);
                g.DrawRectangle(borderPen, cardRect);
                g.DrawLine(accentPen, cardRect.X, cardRect.Y, cardRect.X, cardRect.Bottom);
                var titleRect = new RectangleF(cardRect.X + S(8), cardRect.Y + S(6), cardRect.Width - S(12), headerFont.Height + S(2));
                g.DrawString($"[{card.Id}] {card.Title}", headerFont, fgBrush, titleRect, textFormat);
                var metaRect = new RectangleF(cardRect.X + S(8), titleRect.Bottom + S(2), cardRect.Width - S(12), Font.Height + S(2));
                g.DrawString($"Owner: {card.Owner} • {card.Priority}", Font, fgBrush, metaRect, textFormat);

                if (ReferenceEquals(card, _selectedCard))
                {
                    using var selBrush = new SolidBrush(Color.FromArgb(28, primary));
                    g.FillRectangle(selBrush, cardRect);
                    if (Focused) g.DrawRectangle(focusPen, cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
                    else g.DrawRectangle(accentPen, cardRect);
                }
            }
        }
    }
}

/// <summary>
/// Clean-room Interactive Vector Signature Pad Control.
/// Supports smooth GDI+ ink stroke capture, Clear (button or Delete), Undo (Ctrl+Z), and stroke verification telemetry.
/// </summary>
public class EnterpriseSignaturePadControl : Control, IThemeableControl
{
    private readonly EventHandler<ITheme> _themeHandler;
    private readonly List<List<Point>> _strokes = new();
    private List<Point>? _activeStroke;
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private bool _clearHot;

    public string? ThemeOverride { get; set; }
    public int StrokeCount => _strokes.Count;
    public event Action<int>? SignatureChanged;

    public EnterpriseSignaturePadControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        DoubleBuffered = true;
        TabStop = true;
        Size = new Size(640, 220);
        Cursor = Cursors.Cross;
        AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "Signature pad";
        AccessibleDescription = "Draw your signature with the mouse or touch. Press Delete to clear it and Ctrl+Z to undo the last stroke.";
        _themeHandler = (_, t) => OnThemeChanged(t);
        ThemeManager.Instance.ThemeChanged += _themeHandler;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeManager.Instance.ThemeChanged -= _themeHandler;
        base.Dispose(disposing);
    }

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    private Rectangle ClearBounds => new Rectangle(Width - S(72) - S(8), S(8), S(72), S(26));

    public void ClearSignature()
    {
        _strokes.Clear();
        _activeStroke = null;
        NotifyChanged();
    }

    /// <summary>Removes the most recent stroke; returns false when there is nothing to undo.</summary>
    public bool UndoLastStroke()
    {
        if (_activeStroke != null || _strokes.Count == 0) return false;
        _strokes.RemoveAt(_strokes.Count - 1);
        NotifyChanged();
        return true;
    }

    private void NotifyChanged()
    {
        SignatureChanged?.Invoke(_strokes.Count);
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        Invalidate();
    }

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new SpecializedAccessibleObject(
        this, AccessibleRole.Graphic,
        count: () => 1,
        child: (parent, index) => new SpecializedItemAccessibleObject(
            this, parent, index, AccessibleRole.PushButton,
            () => "Clear signature",
            () => ClearBounds,
            onInvoke: () => { if (_strokes.Count > 0) ClearSignature(); },
            defaultAction: "Press"),
        value: () => _strokes.Count == 0 ? "Empty" : $"{_strokes.Count} {(_strokes.Count == 1 ? "stroke" : "strokes")}");

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Delete && _strokes.Count > 0)
        {
            ClearSignature();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Z && e.Control && !e.Shift && !e.Alt)
        {
            UndoLastStroke();
            e.Handled = true;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;

        if (ClearBounds.Contains(e.Location))
        {
            if (_strokes.Count > 0) ClearSignature();
            return;
        }

        _activeStroke = new List<Point> { e.Location };
        _strokes.Add(_activeStroke);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_activeStroke != null && e.Button == MouseButtons.Left)
        {
            _activeStroke.Add(e.Location);
            Invalidate();
            return;
        }

        var hot = ClearBounds.Contains(e.Location);
        if (hot != _clearHot)
        {
            _clearHot = hot;
            Cursor = hot ? Cursors.Default : Cursors.Cross;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_clearHot)
        {
            _clearHot = false;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_activeStroke != null)
        {
            _activeStroke = null;
            NotifyChanged();
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Chrome.Prepare(g);

        var bg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Surface, Color.White);
        var fg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.TextColor, Color.Black);
        var primary = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Primary, Color.FromArgb(0, 90, 180));
        var border = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.BorderColor, Color.LightGray);

        g.Clear(bg);
        using var borderPen = new Pen(border);
        using var linePen = new Pen(border) { DashStyle = DashStyle.Dash };
        using var fgBrush = new SolidBrush(Color.FromArgb(140, fg));

        var baselineY = Height - S(48);
        g.DrawLine(linePen, S(32), baselineY, Width - S(32), baselineY);
        using (var hintFormat = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            g.DrawString("X  Authorized Enterprise Signatory (Draw signature above with mouse/touch)", Font, fgBrush,
                new RectangleF(S(32), baselineY + S(8), Math.Max(1, Width - S(64)), Font.Height + S(2)), hintFormat);
        }

        using var inkPen = new Pen(primary, 2.5f * DeviceDpi / 96f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        foreach (var stroke in _strokes)
        {
            if (stroke.Count > 1)
            {
                g.DrawLines(inkPen, stroke.ToArray());
            }
        }

        var clear = ClearBounds;
        var enabled = _strokes.Count > 0;
        using (var buttonBrush = new SolidBrush(_clearHot && enabled ? Color.FromArgb(40, primary) : Color.FromArgb(16, fg)))
        using (var buttonPen = new Pen(enabled ? primary : border))
        using (var labelBrush = new SolidBrush(enabled ? fg : Color.FromArgb(120, fg)))
        using (var labelFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.FillRoundedRectangle(buttonBrush, clear, S(4));
            g.DrawRoundedRectangle(buttonPen, clear, S(4));
            g.DrawString("Clear", Font, labelBrush, clear, labelFormat);
        }

        if (Focused)
        {
            using var focusPen = new Pen(primary, Chrome.FocusWidthFor(g));
            g.DrawRectangle(focusPen, 1, 1, Width - 3, Height - 3);
        }
        else
        {
            g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
        }
    }
}
