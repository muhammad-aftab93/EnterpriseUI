using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using EnterpriseUI.Grids;

namespace EnterpriseUI.WinForms;

/// <summary>Cross-tab over any list: row and column fields, aggregated values, subtotals, grand totals and collapsible groups with frozen headers.</summary>
public class EnterprisePivotGridControl : EnterpriseScrollableControl
{
    private readonly PivotEngine<object> _engine = new();
    private IReadOnlyList<object> _items = Array.Empty<object>();
    private object? _dataSource;
    private PivotResult? _result;
    private int _columnWidth = 120;
    private int _labelWidth = 150;
    private int _rowHeight = 30;
    private int _selectedRow = -1;
    private int _selectedColumn = -1;
    private int _hotRow = -1;
    private int _sortColumn = -1;
    private bool _sortDescending;
    private bool _itemsStale;
    private bool _calculating;
    private int _generation;
    private CancellationTokenSource? _recomputeCts;

    private const string CalculatingText = "Calculating...";

    public EnterprisePivotGridControl()
    {
        Size = new Size(720, 380);
        AccessibleRole = AccessibleRole.Table;
        AccessibleName = "Pivot grid";
    }

    public event EventHandler<(int Row, int Column)>? CellClick;
    public event EventHandler? GroupToggled;
    public event EventHandler? SelectionChanged;

    /// <summary>Raised on the UI thread after a recompute was applied (or failed, see <see cref="PivotRecomputeCompletedEventArgs.Error"/>); superseded or canceled asynchronous runs do not raise it.</summary>
    public event EventHandler<PivotRecomputeCompletedEventArgs>? RecomputeCompleted;

    public IList<string> RowFields => _engine.RowFields;
    public IList<string> ColumnFields => _engine.ColumnFields;
    public IList<PivotValueField> Values => _engine.Values;
    public PivotResult? Result => _result;

    /// <summary>When true, <see cref="Recompute"/> and every change that triggers it (data source, fields, totals, grouping, sorting) run on a background task and the grid shows a calculating state; the source must then be safe to enumerate from a background thread. Default false keeps the synchronous behavior.</summary>
    public bool AsyncRecompute { get; set; }

    /// <summary>True while an asynchronous recompute is in flight.</summary>
    public bool IsCalculating => _calculating;

    /// <summary>Source items; setting it recomputes the cross-tab synchronously on the calling (UI) thread unless <see cref="AsyncRecompute"/> is set, so pre-aggregate or limit very large sources otherwise.</summary>
    public object? DataSource
    {
        get => _dataSource;
        set
        {
            _dataSource = value;
            _itemsStale = true;
            Recompute();
        }
    }

    private static IReadOnlyList<object> Materialize(object? source) =>
        source is IEnumerable enumerable ? enumerable.Cast<object>().Where(i => i is not null).ToList() : Array.Empty<object>();

    public bool ShowSubtotals
    {
        get => _engine.ShowSubtotals;
        set { _engine.ShowSubtotals = value; Recompute(); }
    }

    public bool ShowGrandTotals
    {
        get => _engine.ShowGrandTotals;
        set { _engine.ShowGrandTotals = value; Recompute(); }
    }

    public int ColumnWidth
    {
        get => _columnWidth;
        set { _columnWidth = Math.Max(60, value); UpdateScrollBars(); }
    }

    /// <summary>Width of each row field column in logical pixels.</summary>
    public int LabelWidth
    {
        get => _labelWidth;
        set { _labelWidth = Math.Max(80, value); UpdateScrollBars(); }
    }

    public int RowHeight
    {
        get => _rowHeight;
        set
        {
            value = Math.Max(1, value);
            if (value == _rowHeight) return;
            _rowHeight = value;
            UpdateScrollBars();
            Invalidate();
        }
    }

    public int SelectedRow => _selectedRow;
    public int SelectedColumn => _selectedColumn;

    public object? SelectedValue => _result is not null && _selectedRow >= 0 && _selectedRow < _result.Rows.Count && _selectedColumn >= 0 && _selectedColumn < _result.ColumnCount
        ? _result.Rows[_selectedRow].Values[_selectedColumn]
        : null;

    private bool IsEmptyConfiguration => _engine.RowFields.Count + _engine.ColumnFields.Count + _engine.Values.Count == 0;

    /// <summary>Recomputes the cross-tab after the fields, values or data changed; synchronous on the calling (UI) thread unless <see cref="AsyncRecompute"/> is set, in which case it starts a background run and returns immediately.</summary>
    public void Recompute()
    {
        if (AsyncRecompute)
        {
            Observe(RecomputeAsyncCore(CancellationToken.None));
            return;
        }

        CancelInFlight();
        if (_itemsStale)
        {
            _items = Materialize(_dataSource);
            _itemsStale = false;
        }

        var result = IsEmptyConfiguration ? null : ApplyValueSort(_engine.Compute(_items), _engine.RowFields.Count, _sortColumn, _sortDescending);
        ApplyResult(result);
        RecomputeCompleted?.Invoke(this, new PivotRecomputeCompletedEventArgs(result, false, null));
    }

    /// <summary>Recomputes on a background task regardless of <see cref="AsyncRecompute"/>: snapshots the fields and data, cancels any run in flight, applies the result on the UI thread and raises <see cref="RecomputeCompleted"/>. The task faults with the compute error and throws <see cref="OperationCanceledException"/> when <paramref name="cancellationToken"/> is canceled; a run superseded by a newer one completes without applying its result.</summary>
    public Task RefreshAsync(CancellationToken cancellationToken = default) => RecomputeAsyncCore(cancellationToken);

    private static async void Observe(Task task)
    {
        try { await task.ConfigureAwait(false); }
        catch { /* reported through RecomputeCompleted.Error */ }
    }

    private PivotEngine<object> SnapshotEngine()
    {
        var copy = new PivotEngine<object> { ShowSubtotals = _engine.ShowSubtotals, ShowGrandTotals = _engine.ShowGrandTotals };
        copy.RowFields.AddRange(_engine.RowFields);
        copy.ColumnFields.AddRange(_engine.ColumnFields);
        foreach (var value in _engine.Values) copy.Values.Add(new PivotValueField(value.Field, value.Function, value.Caption, value.Format));
        foreach (var key in _engine.CollapsedGroups) copy.CollapsedGroups.Add(key);
        return copy;
    }

    private void CancelInFlight()
    {
        _generation++;
        var cts = _recomputeCts;
        _recomputeCts = null;
        if (cts is not null)
        {
            try { cts.Cancel(); } catch (ObjectDisposedException) { }
            cts.Dispose();
        }

        SetCalculating(false);
    }

    private void SetCalculating(bool value)
    {
        if (_calculating == value) return;
        _calculating = value;
        if (!IsDisposed) Invalidate();
    }

    private void ApplyResult(PivotResult? result)
    {
        _result = result;
        _selectedRow = Math.Min(_selectedRow, (_result?.Rows.Count ?? 0) - 1);
        _selectedColumn = Math.Min(_selectedColumn, (_result?.ColumnCount ?? 0) - 1);
        UpdateScrollBars();
        Invalidate();
    }

    private void OnUiThread(Action action)
    {
        if (IsDisposed || Disposing) return;
        if (IsHandleCreated && InvokeRequired)
        {
            try { BeginInvoke(action); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }
        else action();
    }

    private async Task RecomputeAsyncCore(CancellationToken external)
    {
        external.ThrowIfCancellationRequested();
        CancelInFlight();
        var generation = _generation;

        if (IsEmptyConfiguration)
        {
            ApplyResult(null);
            RecomputeCompleted?.Invoke(this, new PivotRecomputeCompletedEventArgs(null, true, null));
            return;
        }

        var cts = CancellationTokenSource.CreateLinkedTokenSource(external);
        _recomputeCts = cts;
        var token = cts.Token;
        var engine = SnapshotEngine();
        var source = _dataSource;
        var cached = _itemsStale ? null : _items;
        var fields = engine.RowFields.Count;
        var sortColumn = _sortColumn;
        var descending = _sortDescending;
        SetCalculating(true);

        IReadOnlyList<object> items;
        PivotResult result;
        try
        {
            (items, result) = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var list = cached ?? Materialize(source);
                token.ThrowIfCancellationRequested();
                var computed = ApplyValueSort(engine.Compute(list), fields, sortColumn, descending);
                token.ThrowIfCancellationRequested();
                return (list, computed);
            }, token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            OnUiThread(() => { if (generation == _generation) { _recomputeCts = null; cts.Dispose(); SetCalculating(false); } });
            if (external.IsCancellationRequested) throw;
            return;
        }
        catch (Exception ex)
        {
            OnUiThread(() =>
            {
                if (generation != _generation) return;
                _recomputeCts = null;
                cts.Dispose();
                SetCalculating(false);
                RecomputeCompleted?.Invoke(this, new PivotRecomputeCompletedEventArgs(null, true, ex));
            });
            throw;
        }

        OnUiThread(() =>
        {
            if (generation != _generation) return;
            _recomputeCts = null;
            cts.Dispose();
            _items = items;
            _itemsStale = false;
            _calculating = false;
            ApplyResult(result);
            RecomputeCompleted?.Invoke(this, new PivotRecomputeCompletedEventArgs(result, true, null));
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _generation++;
            var cts = _recomputeCts;
            _recomputeCts = null;
            if (cts is not null)
            {
                try { cts.Cancel(); } catch (ObjectDisposedException) { }
                cts.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    /// <summary>Cycles a value column through ascending, descending and unsorted; with several row fields the sibling groups of each level are ordered by their subtotal and the rows of the deepest level by the value, keeping the hierarchy intact.</summary>
    public void ToggleValueSort(int column)
    {
        if (column < 0) return;
        if (column != _sortColumn) { _sortColumn = column; _sortDescending = false; }
        else if (!_sortDescending) _sortDescending = true;
        else _sortColumn = -1;
        Recompute();
    }

    private const char KeySeparator = '\u001F';

    private static PivotResult ApplyValueSort(PivotResult result, int fields, int column, bool descending)
    {
        if (column < 0 || column >= result.ColumnCount || fields == 0) return result;
        var body = result.Rows.Where(row => row.Kind != PivotRowKind.GrandTotal).ToList();
        var rows = SortRun(body, 0, fields, column, descending);
        rows.AddRange(result.Rows.Where(row => row.Kind == PivotRowKind.GrandTotal));
        return new PivotResult(result.RowCaptions, result.HeaderRows, result.LeafHeaders, rows, result.ValueFields);
    }

    private static string GroupPrefix(PivotRow row, int level) => string.Join(KeySeparator.ToString(), row.Key.Split(KeySeparator).Take(level + 1));

    // Group value when no subtotal row exists (subtotals off): sum of its detail rows and collapsed sub-groups; null when nothing is numeric.
    private static object? SumDetails(List<PivotRow> rows, int column)
    {
        decimal sum = 0;
        var any = false;
        foreach (var row in rows)
        {
            if (row.Kind == PivotRowKind.Subtotal && !row.IsCollapsed) continue;
            if (EnterpriseUI.Data.NumericValue.TryGet(row.Values[column], out var number))
            {
                sum += number;
                any = true;
            }
        }

        return any ? sum : null;
    }

    // Sorts sibling groups of one level (by their subtotal row, leaf rows by value) and moves the group-header labels of the run to its new first row.
    private static List<PivotRow> SortRun(List<PivotRow> run, int level, int fields, int column, bool descending)
    {
        var groups = new List<List<PivotRow>>();
        var keys = new List<string>();
        foreach (var row in run)
        {
            var prefix = level < fields - 1 ? GroupPrefix(row, level) : string.Empty;
            if (level < fields - 1 && groups.Count > 0 && keys[keys.Count - 1] == prefix) groups[groups.Count - 1].Add(row);
            else
            {
                groups.Add(new List<PivotRow> { row });
                keys.Add(prefix);
            }
        }

        var sortValues = new List<object?>();
        for (var i = 0; i < groups.Count; i++)
        {
            if (level >= fields - 1)
            {
                sortValues.Add(groups[i][0].Values[column]);
                continue;
            }

            var subtotal = groups[i].FirstOrDefault(r => r.Kind == PivotRowKind.Subtotal && r.Level == level);
            var inner = groups[i].Where(r => !ReferenceEquals(r, subtotal)).ToList();
            if (inner.Count > 0)
            {
                inner = SortRun(inner, level + 1, fields, column, descending);
                if (subtotal is not null) inner.Add(subtotal);
                groups[i] = inner;
            }

            sortValues.Add(subtotal is not null ? subtotal.Values[column] : SumDetails(groups[i], column));
        }

        var order = Enumerable.Range(0, groups.Count).ToList();
        if (groups.Count > 1)
        {
            order = (descending
                ? order.OrderByDescending(i => sortValues[i], EnterpriseUI.Data.ValueComparer.Instance)
                : order.OrderBy(i => sortValues[i], EnterpriseUI.Data.ValueComparer.Instance)).ToList();
        }

        var oldFirst = groups[0][0];
        var ordered = order.SelectMany(i => groups[i]).ToList();
        var newFirst = ordered[0];
        if (level > 0 && !ReferenceEquals(oldFirst, newFirst))
        {
            for (var slot = 0; slot < level && slot < oldFirst.Labels.Length && slot < oldFirst.GroupKeys.Length && slot < newFirst.Labels.Length && slot < newFirst.GroupKeys.Length; slot++)
            {
                var label = oldFirst.Labels[slot];
                var groupKey = oldFirst.GroupKeys[slot];
                oldFirst.Labels[slot] = string.Empty;
                oldFirst.GroupKeys[slot] = null;
                newFirst.Labels[slot] = label;
                newFirst.GroupKeys[slot] = groupKey;
            }
        }

        return ordered;
    }

    public void ToggleGroup(string key)
    {
        if (!_engine.CollapsedGroups.Remove(key)) _engine.CollapsedGroups.Add(key);
        Recompute();
        GroupToggled?.Invoke(this, EventArgs.Empty);
    }

    public void ExpandAll()
    {
        _engine.CollapsedGroups.Clear();
        Recompute();
        GroupToggled?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Collapses the outermost row groups; expand them again one by one or with <see cref="ExpandAll"/>.</summary>
    public void CollapseAll()
    {
        if (_result is null) return;
        foreach (var row in _result.Rows)
        {
            if (row.GroupKeys.Length > 0 && row.GroupKeys[0] is { } key) _engine.CollapsedGroups.Add(key);
        }

        Recompute();
        GroupToggled?.Invoke(this, EventArgs.Empty);
    }

    // ---- geometry -----------------------------------------------------------------------

    private int LabelColumns => Math.Max(1, _engine.RowFields.Count);
    private int LabelsPx => LabelColumns * S(_labelWidth);
    private int ColPx => S(_columnWidth);
    private int RowPx => S(RowHeight);
    private int HeaderRowPx => S(34);
    private int HeaderLevels => _result is null ? 0 : Math.Max(1, _result.HeaderRows.Count);
    private int HeaderPx => HeaderLevels * HeaderRowPx;

    protected override int LineHeight => RowPx;

    protected override Size ContentSize => _result is null
        ? Size.Empty
        : new Size(LabelsPx + _result.ColumnCount * ColPx, HeaderPx + _result.Rows.Count * RowPx);

    private Rectangle RowsArea
    {
        get
        {
            var view = ViewPort;
            return new Rectangle(view.X, view.Y + HeaderPx, view.Width, Math.Max(0, view.Height - HeaderPx));
        }
    }

    private Rectangle RowRect(int index)
    {
        var view = ViewPort;
        return new Rectangle(view.X, view.Y + HeaderPx + index * RowPx - ScrollY, view.Width, RowPx);
    }

    private int ColumnX(int column) => ViewPort.X + LabelsPx + column * ColPx - ScrollX;

    private int RowAt(int y)
    {
        if (_result is null) return -1;
        var index = (y - ViewPort.Y - HeaderPx + ScrollY) / RowPx;
        return y >= ViewPort.Y + HeaderPx && index >= 0 && index < _result.Rows.Count ? index : -1;
    }

    private int ColumnAt(int x)
    {
        if (_result is null || x < ViewPort.X + LabelsPx) return -1;
        var column = (x - ViewPort.X - LabelsPx + ScrollX) / ColPx;
        return column >= 0 && column < _result.ColumnCount ? column : -1;
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new PivotAccessibleObject(this);

    // Geometry is laid out left to right; painting mirrors across the view port and the mouse is mapped back.
    private int LogicalX(int x) => IsRtl ? MirrorXInView(x) - 1 : x;

    private void DrawText(Graphics g, string text, Font font, Rectangle logicalBounds, Color color, ContentAlignment alignment = ContentAlignment.MiddleLeft) =>
        Chrome.DrawText(g, text, font, MirrorInView(logicalBounds), color, alignment, rightToLeft: IsRtl ? RightToLeft.Yes : RightToLeft.No);

    private int LineX(int x) => IsRtl ? MirrorXInView(x) - 1 : x;

    private sealed class PivotAccessibleObject : ControlAccessibleObject
    {
        private readonly EnterprisePivotGridControl _owner;

        public PivotAccessibleObject(EnterprisePivotGridControl owner) : base(owner) => _owner = owner;

        public override AccessibleRole Role => AccessibleRole.Table;
        public override AccessibleStates State => base.State | (_owner._calculating ? AccessibleStates.Busy : 0);
        public override string? Description => "Pivot table. Use arrow keys to navigate values; Enter or Space toggles a row group.";
        public override int GetChildCount() => _owner._result is null ? 0 : 1 + _owner._result.Rows.Count;
        public override AccessibleObject? GetChild(int index)
        {
            if (index < 0 || index >= GetChildCount()) return null;
            return new PivotRowAccessibleObject(_owner, this, index - 1);
        }
        public override AccessibleObject? GetFocused()
        {
            if (!_owner.Focused || _owner._result is null || _owner._selectedRow < 0 || _owner._selectedRow >= _owner._result.Rows.Count) return null;
            var row = GetChild(_owner._selectedRow + 1)!;
            return row.GetChild(_owner.LabelColumns + Math.Max(0, _owner._selectedColumn));
        }
    }

    private sealed class PivotRowAccessibleObject : AccessibleObject
    {
        private readonly EnterprisePivotGridControl _owner;
        private readonly AccessibleObject _parent;
        private readonly int _row;

        public PivotRowAccessibleObject(EnterprisePivotGridControl owner, AccessibleObject parent, int row)
        {
            _owner = owner;
            _parent = parent;
            _row = row;
        }

        public override AccessibleObject? Parent => _parent;
        public override AccessibleRole Role => AccessibleRole.Row;
        public override string? Name => _row < 0 ? "Column headers" : string.Join(", ", _owner._result!.Rows[_row].Labels.Where(label => !string.IsNullOrWhiteSpace(label)));
        public override Rectangle Bounds => _owner.IsHandleCreated
            ? _owner.RectangleToScreen(_row < 0 ? new Rectangle(_owner.ViewPort.X, _owner.ViewPort.Y, _owner.ViewPort.Width, _owner.HeaderPx) : _owner.RowRect(_row))
            : Rectangle.Empty;
        public override AccessibleStates State => AccessibleStates.Focusable | (_row >= 0 && _owner._selectedRow == _row ? AccessibleStates.Selected : 0);
        public override int GetChildCount() => _owner.LabelColumns + (_owner._result?.ColumnCount ?? 0);
        public override AccessibleObject? GetChild(int index) =>
            index < 0 || index >= GetChildCount() ? null : new PivotCellAccessibleObject(_owner, this, _row, index);
    }

    private sealed class PivotCellAccessibleObject : AccessibleObject
    {
        private readonly EnterprisePivotGridControl _owner;
        private readonly AccessibleObject _parent;
        private readonly int _row;
        private readonly int _column;

        public PivotCellAccessibleObject(EnterprisePivotGridControl owner, AccessibleObject parent, int row, int column)
        {
            _owner = owner;
            _parent = parent;
            _row = row;
            _column = column;
        }

        private bool IsLabel => _column < _owner.LabelColumns;
        private int ValueColumn => _column - _owner.LabelColumns;
        private string HeaderText
        {
            get
            {
                var result = _owner._result;
                if (result is null) return string.Empty;
                if (IsLabel) return _column < result.RowCaptions.Count ? result.RowCaptions[_column] : string.Empty;
                var valueColumn = Math.Clamp(ValueColumn, 0, Math.Max(0, result.ColumnCount - 1));
                return valueColumn < result.LeafHeaders.Count ? result.LeafHeaders[valueColumn].Text : string.Empty;
            }
        }

        private string CellText
        {
            get
            {
                if (_row < 0 || _owner._result is null || _row >= _owner._result.Rows.Count) return HeaderText;
                var row = _owner._result.Rows[_row];
                if (IsLabel) return _column < row.Labels.Length ? row.Labels[_column] : string.Empty;
                return _owner._result.FormatValue(ValueColumn, row.Values[ValueColumn]);
            }
        }

        public override AccessibleObject? Parent => _parent;
        public override AccessibleRole Role => _row < 0 ? AccessibleRole.ColumnHeader : AccessibleRole.Cell;
        public override string? Name => _row < 0 ? HeaderText : IsLabel ? $"{HeaderText}: {CellText}" : HeaderText;
        public override string? Value => CellText;
        public override Rectangle Bounds
        {
            get
            {
                if (!_owner.IsHandleCreated) return Rectangle.Empty;
                var view = _owner.ViewPort;
                var y = _row < 0 ? view.Y : _owner.RowRect(_row).Y;
                var height = _row < 0 ? _owner.HeaderPx : _owner.RowPx;
                var x = IsLabel ? view.X + _column * _owner.S(_owner._labelWidth) : _owner.ColumnX(ValueColumn);
                var width = IsLabel ? _owner.S(_owner._labelWidth) : _owner.ColPx;
                return _owner.RectangleToScreen(_owner.MirrorInView(new Rectangle(x, y, width, height)));
            }
        }
        public override AccessibleStates State => _row < 0 ? AccessibleStates.Focusable | AccessibleStates.ReadOnly :
            AccessibleStates.Focusable | AccessibleStates.Selectable | AccessibleStates.ReadOnly |
            (_row == _owner._selectedRow && (IsLabel || ValueColumn == _owner._selectedColumn) ? AccessibleStates.Selected : 0);
        public override string? DefaultAction
        {
            get
            {
                if (_row < 0) return IsLabel ? null : "Sort";
                var row = _owner._result!.Rows[_row];
                return IsLabel && row.GroupKeys.ElementAtOrDefault(_column) is not null
                    ? row.IsCollapsed ? "Expand" : "Collapse"
                    : "Select";
            }
        }

        public override void DoDefaultAction()
        {
            if (_row < 0 && !IsLabel) _owner.ToggleValueSort(ValueColumn);
            if (_row < 0 || _owner._result is null) return;
            var key = IsLabel ? _owner._result.Rows[_row].GroupKeys.ElementAtOrDefault(_column) : null;
            if (key is not null) _owner.ToggleGroup(key);
            else _owner.Select(_row, IsLabel ? Math.Max(0, _owner._selectedColumn) : ValueColumn);
        }

        public override void Select(AccessibleSelection flags)
        {
            if (_row < 0) return;
            if (flags.HasFlag(AccessibleSelection.TakeFocus)) _owner.Focus();
            if (flags.HasFlag(AccessibleSelection.TakeSelection) || flags.HasFlag(AccessibleSelection.AddSelection))
                _owner.Select(_row, IsLabel ? Math.Max(0, _owner._selectedColumn) : ValueColumn);
        }
    }

    // ---- painting -----------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g);
        var view = ViewPort;
        if (view.Width <= 0 || view.Height <= 0) return;

        if (_result is null)
        {
            Chrome.DrawText(g, "Add row, column and value fields to build the pivot", Font, view, Colors.Muted, ContentAlignment.MiddleCenter);
            if (_calculating) PaintCalculating(g, view);
            return;
        }

        var rows = RowsArea;
        var valuesArea = new Rectangle(view.X + LabelsPx, rows.Y, Math.Max(0, view.Width - LabelsPx), rows.Height);
        var first = Math.Max(0, ScrollY / RowPx);
        var last = Math.Min(_result.Rows.Count - 1, (ScrollY + rows.Height) / RowPx);

        g.SetClip(MirrorInView(valuesArea));
        for (var i = first; i <= last; i++) PaintValues(g, i);

        g.SetClip(MirrorInView(new Rectangle(view.X, rows.Y, Math.Min(LabelsPx, view.Width), rows.Height)));
        for (var i = first; i <= last; i++) PaintLabels(g, i);

        g.SetClip(MirrorInView(new Rectangle(view.X + LabelsPx, view.Y, Math.Max(0, view.Width - LabelsPx), HeaderPx)));
        PaintColumnHeaders(g);
        g.SetClip(MirrorInView(new Rectangle(view.X, view.Y, Math.Min(LabelsPx, view.Width), HeaderPx)));
        PaintCorner(g);
        g.ResetClip();

        using var pen = new Pen(Colors.Border);
        g.DrawLine(pen, LineX(view.X + LabelsPx - 1), view.Y, LineX(view.X + LabelsPx - 1), view.Bottom);
        if (_calculating) PaintCalculating(g, view);
    }

    private void PaintCalculating(Graphics g, Rectangle view)
    {
        using (var wash = new SolidBrush(Color.FromArgb(120, Colors.Surface))) g.FillRectangle(wash, view);
        var textSize = TextRenderer.MeasureText(CalculatingText, BoldFont);
        var pill = new Rectangle(0, 0, textSize.Width + S(32), textSize.Height + S(16));
        pill.Location = new Point(view.X + (view.Width - pill.Width) / 2, view.Y + (view.Height - pill.Height) / 2);
        using (var back = new SolidBrush(Colors.Header)) g.FillRectangle(back, pill);
        using (var border = new Pen(Colors.Border)) g.DrawRectangle(border, pill.X, pill.Y, pill.Width - 1, pill.Height - 1);
        Chrome.DrawText(g, CalculatingText, BoldFont, pill, Colors.Text, ContentAlignment.MiddleCenter);
    }

    private Color RowBack(PivotRow row, int index, bool hovered)
    {
        var baseColor = row.Kind switch
        {
            PivotRowKind.GrandTotal => Chrome.Blend(Colors.Surface, Colors.Header, 1),
            PivotRowKind.Subtotal => Chrome.Blend(Colors.Surface, Colors.Header, 0.55),
            _ => index % 2 == 1 && !Colors.HighContrast ? Chrome.Blend(Colors.Surface, Colors.Alt, 0.5) : Colors.Surface
        };
        return hovered ? Chrome.Blend(baseColor, Colors.Primary, 0.08) : baseColor;
    }

    private void PaintValues(Graphics g, int index)
    {
        var row = _result!.Rows[index];
        var rect = RowRect(index);
        var hovered = index == _hotRow && Enabled;
        using (var brush = new SolidBrush(RowBack(row, index, hovered))) g.FillRectangle(brush, MirrorInView(rect));

        var bold = row.Kind != PivotRowKind.Detail;
        var totals = _result.LeafHeaders;
        var firstColumn = Math.Max(0, ScrollX / ColPx);
        var lastColumn = Math.Min(_result.ColumnCount - 1, (ScrollX + rect.Width) / ColPx);
        for (var c = firstColumn; c <= lastColumn; c++)
        {
            var cell = new Rectangle(ColumnX(c), rect.Y, ColPx, rect.Height);
            var drawCell = MirrorInView(cell);
            if (totals[c].IsTotal && row.Kind == PivotRowKind.Detail)
            {
                using var tint = new SolidBrush(Chrome.Blend(Colors.Surface, Colors.Header, 0.5));
                g.FillRectangle(tint, drawCell);
            }

            var selected = index == _selectedRow && c == _selectedColumn;
            if (selected)
            {
                using var back = new SolidBrush(Chrome.Blend(Colors.Surface, Colors.SelectionBack, Colors.HighContrast ? 1 : 0.7));
                g.FillRectangle(back, drawCell);
                using var pen = new Pen(Colors.Primary, 2f);
                g.DrawRectangle(pen, drawCell.X + 1, drawCell.Y + 1, drawCell.Width - 3, drawCell.Height - 3);
            }

            var text = _result.FormatValue(c, row.Values[c]);
            DrawText(g, text, bold || totals[c].IsTotal ? BoldFont : Font, new Rectangle(cell.X + S(8), cell.Y, Math.Max(0, cell.Width - S(18)), cell.Height), selected && Colors.HighContrast ? Colors.SelectionText : row.Values[c] is null ? Colors.Muted : Colors.Text, ContentAlignment.MiddleRight);
        }

        using var line = new Pen(Chrome.Blend(Colors.Surface, Colors.Border, 0.6));
        g.DrawLine(line, rect.X, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
        if (row.Kind == PivotRowKind.GrandTotal)
        {
            using var top = new Pen(Colors.Border, 2f);
            g.DrawLine(top, rect.X, rect.Y, rect.Right, rect.Y);
        }
    }

    private void PaintLabels(Graphics g, int index)
    {
        var row = _result!.Rows[index];
        var rect = RowRect(index);
        var hovered = index == _hotRow && Enabled;
        var labelRect = new Rectangle(rect.X, rect.Y, LabelsPx, rect.Height);
        using (var brush = new SolidBrush(RowBack(row, index, hovered))) g.FillRectangle(brush, MirrorInView(labelRect));

        var width = S(_labelWidth);
        for (var slot = 0; slot < LabelColumns && slot < row.Labels.Length; slot++)
        {
            var cell = new Rectangle(rect.X + slot * width, rect.Y, width, rect.Height);
            var key = slot < row.GroupKeys.Length ? row.GroupKeys[slot] : null;
            var text = row.Labels[slot];
            var textX = cell.X + S(10);
            if (key is not null)
            {
                var collapsedDirection = IsRtl ? ChevronDirection.Left : ChevronDirection.Right;
                Chrome.DrawChevron(g, MirrorInView(new Rectangle(cell.X + S(4), cell.Y, S(20), cell.Height)), row.IsCollapsed && IsLastGroupSlot(row, slot) ? collapsedDirection : ChevronDirection.Down, Colors.Muted);
                textX = cell.X + S(26);
            }

            if (text.Length > 0) DrawText(g, text, row.Kind != PivotRowKind.Detail || key is not null ? BoldFont : Font, new Rectangle(textX, cell.Y, Math.Max(0, cell.Right - textX - S(6)), cell.Height), Colors.Text);
        }

        using var line = new Pen(Chrome.Blend(Colors.Surface, Colors.Border, 0.6));
        var labelEdges = MirrorInView(labelRect);
        g.DrawLine(line, labelEdges.X, labelRect.Bottom - 1, labelEdges.Right, labelRect.Bottom - 1);
        if (row.Kind == PivotRowKind.GrandTotal)
        {
            using var top = new Pen(Colors.Border, 2f);
            g.DrawLine(top, labelEdges.X, labelRect.Y, labelEdges.Right, labelRect.Y);
        }
    }

    private static bool IsLastGroupSlot(PivotRow row, int slot) => row.GroupKeys.Skip(slot + 1).All(k => k is null);

    private void PaintColumnHeaders(Graphics g)
    {
        var view = ViewPort;
        using (var brush = new SolidBrush(Colors.Header)) g.FillRectangle(brush, view.X, view.Y, view.Width, HeaderPx);
        using var divider = new Pen(Chrome.Blend(Colors.Header, Colors.Border, 0.9));
        foreach (var level in _result!.HeaderRows)
        {
            foreach (var cell in level)
            {
                var rect = new Rectangle(ColumnX(cell.Start), view.Y + cell.Level * HeaderRowPx, cell.Span * ColPx, HeaderRowPx);
                if (rect.Right < view.X || rect.Left > view.Right) continue;
                if (cell.IsTotal)
                {
                    using var tint = new SolidBrush(Chrome.Blend(Colors.Header, Colors.Primary, 0.08));
                    g.FillRectangle(tint, MirrorInView(rect));
                }

                var textBounds = rect;
                // Keep the caption of a wide spanning cell visible while its start is scrolled out.
                if (rect.Left < view.X + LabelsPx && rect.Right > view.X + LabelsPx)
                {
                    textBounds = new Rectangle(view.X + LabelsPx, rect.Y, rect.Right - (view.X + LabelsPx), rect.Height);
                }

                DrawText(g, cell.Text, BoldFont, new Rectangle(textBounds.X + S(8), textBounds.Y, Math.Max(0, textBounds.Width - S(16)), textBounds.Height), Colors.Text, cell.Level == _result.HeaderRows.Count - 1 ? ContentAlignment.MiddleRight : ContentAlignment.MiddleCenter);
                if (cell.Level == _result.HeaderRows.Count - 1 && cell.Span == 1 && cell.Start == _sortColumn)
                {
                    Chrome.DrawChevron(g, MirrorInView(new Rectangle(rect.X + S(2), rect.Y, S(18), rect.Height)), _sortDescending ? ChevronDirection.Down : ChevronDirection.Up, Colors.Primary);
                }
                var edges = MirrorInView(rect);
                var edge = IsRtl ? edges.X : edges.Right - 1;
                g.DrawLine(divider, edge, rect.Y + S(6), edge, rect.Bottom - S(6));
                g.DrawLine(divider, edges.X, rect.Bottom - 1, edges.Right, rect.Bottom - 1);
            }
        }

        using var border = new Pen(Colors.Border);
        g.DrawLine(border, view.X, view.Y + HeaderPx - 1, view.Right, view.Y + HeaderPx - 1);
    }

    private void PaintCorner(Graphics g)
    {
        var view = ViewPort;
        using (var brush = new SolidBrush(Colors.Header)) g.FillRectangle(brush, MirrorInView(new Rectangle(view.X, view.Y, LabelsPx, HeaderPx)));
        var width = S(_labelWidth);
        var captions = _result!.RowCaptions;
        for (var slot = 0; slot < LabelColumns; slot++)
        {
            var text = slot < captions.Count ? captions[slot] : string.Empty;
            DrawText(g, text, BoldFont, new Rectangle(view.X + slot * width + S(10), view.Y + HeaderPx - HeaderRowPx, Math.Max(0, width - S(16)), HeaderRowPx), Colors.Text);
        }

        using var border = new Pen(Colors.Border);
        var corner = MirrorInView(new Rectangle(view.X, 0, LabelsPx, 0));
        g.DrawLine(border, corner.X, view.Y + HeaderPx - 1, corner.Right, view.Y + HeaderPx - 1);
    }

    // ---- input --------------------------------------------------------------------------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var row = RowAt(e.Y);
        if (row != _hotRow)
        {
            _hotRow = row;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hotRow = -1;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (_result is null || !Enabled || e.Button != MouseButtons.Left) return;
        var x = LogicalX(e.X);
        if (e.Y >= ViewPort.Y + HeaderPx - HeaderRowPx && e.Y < ViewPort.Y + HeaderPx)
        {
            ToggleValueSort(ColumnAt(x));
            return;
        }

        var row = RowAt(e.Y);
        if (row < 0) return;

        if (x < ViewPort.X + LabelsPx)
        {
            var slot = (x - ViewPort.X) / S(_labelWidth);
            var keys = _result.Rows[row].GroupKeys;
            if (e.Button == MouseButtons.Left && slot >= 0 && slot < keys.Length && keys[slot] is { } key)
            {
                ToggleGroup(key);
                return;
            }
        }

        var column = ColumnAt(x);
        if (column >= 0) Select(row, column);
        else if (_selectedRow != row) Select(row, Math.Max(0, _selectedColumn));
        if (column >= 0) CellClick?.Invoke(this, (row, column));
    }

    private void Select(int row, int column)
    {
        if (_result is null || _result.Rows.Count == 0 || _result.ColumnCount == 0) return;
        row = Math.Clamp(row, 0, _result.Rows.Count - 1);
        column = Math.Clamp(column, 0, _result.ColumnCount - 1);
        var changed = row != _selectedRow || column != _selectedColumn;
        _selectedRow = row;
        _selectedColumn = column;
        EnsureVisible(new Rectangle(LabelsPx + column * ColPx, row * RowPx, ColPx, RowPx + HeaderPx));
        Invalidate();
        if (changed) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End or Keys.Space or Keys.Enter
        || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_result is null || _result.Rows.Count == 0) return;
        var row = Math.Max(0, _selectedRow);
        var column = Math.Max(0, _selectedColumn);
        var page = Math.Max(1, RowsArea.Height / RowPx - 1);
        switch (Rtl.FlipArrow(e.KeyCode, IsRtl))
        {
            case Keys.Down when e.Alt: ToggleValueSort(column); break;
            case Keys.Down: Select(_selectedRow < 0 ? 0 : row + 1, column); break;
            case Keys.Up: Select(row - 1, column); break;
            case Keys.Right: Select(row, _selectedColumn < 0 ? 0 : column + 1); break;
            case Keys.Left: Select(row, column - 1); break;
            case Keys.PageDown: Select(row + page, column); break;
            case Keys.PageUp: Select(row - page, column); break;
            case Keys.Home: Select(e.Control ? 0 : row, 0); break;
            case Keys.End: Select(e.Control ? _result.Rows.Count - 1 : row, _result.ColumnCount - 1); break;
            case Keys.Space or Keys.Enter:
                var keys = _result.Rows[row].GroupKeys;
                var key = keys.LastOrDefault(k => k is not null);
                if (key is null) return;
                ToggleGroup(key);
                break;
            default:
                return;
        }

        e.Handled = true;
    }
}

/// <summary>Outcome of a pivot recompute.</summary>
public sealed class PivotRecomputeCompletedEventArgs : EventArgs
{
    public PivotRecomputeCompletedEventArgs(PivotResult? result, bool isAsync, Exception? error)
    {
        Result = result;
        IsAsync = isAsync;
        Error = error;
    }

    public PivotResult? Result { get; }
    public bool IsAsync { get; }

    /// <summary>The compute failure of an asynchronous run, otherwise null.</summary>
    public Exception? Error { get; }
}
