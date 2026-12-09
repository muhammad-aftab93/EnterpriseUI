using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using EnterpriseUI.Grids;

namespace EnterpriseUI.WinForms;

/// <summary>Single active cell, or a rectangular range that Shift+click/arrows and Ctrl+A extend.</summary>
public enum VirtualGridSelectionMode { Cell, Range }

/// <summary>Inclusive rectangular range of cells; an empty grid yields a range with zero rows and columns.</summary>
public readonly struct VirtualGridRange
{
    public VirtualGridRange(int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        FirstRow = firstRow;
        FirstColumn = firstColumn;
        LastRow = lastRow;
        LastColumn = lastColumn;
    }

    public int FirstRow { get; }
    public int FirstColumn { get; }
    public int LastRow { get; }
    public int LastColumn { get; }
    public int RowCount => Math.Max(0, LastRow - FirstRow + 1);
    public int ColumnCount => Math.Max(0, LastColumn - FirstColumn + 1);
    public long CellCount => (long)RowCount * ColumnCount;
    public bool Contains(int row, int column) => row >= FirstRow && row <= LastRow && column >= FirstColumn && column <= LastColumn;
}

/// <summary>
/// Grid for very large or computed data: it asks for the visible cells only, through <see cref="CellValueNeeded"/>, and reports edits through
/// <see cref="CellValuePushed"/>. Rows and columns are never materialized.
/// </summary>
public class EnterpriseVirtualGridControl : EnterpriseScrollableControl
{
    private static readonly string[] SampleTitles = { "Transaction ID", "Exchange Venue", "Notional Value", "Order Volume", "Metric C4", "Metric C5" };

    private readonly EnterpriseVirtualGrid _grid = new() { RowCount = 1_000_000, ColumnCount = 12 };
    private readonly TextBox _editor = new() { BorderStyle = BorderStyle.None, Visible = false };
    private readonly List<string> _titles = new();
    private int _columnWidth = 125;
    private int _rowHeight = 28;
    private int _selectedRow;
    private int _selectedColumn;
    private int _anchorRow;
    private int _anchorColumn;
    private int _rangeEndRow;
    private int _rangeEndColumn;
    private VirtualGridSelectionMode _selectionMode;
    private int _hotRow = -1;
    private bool _editing;
    private bool _committing;

    public EnterpriseVirtualGridControl()
    {
        Size = new Size(760, 280);
        AccessibleRole = AccessibleRole.Table;
        AccessibleName = "Virtual data grid";
        _grid.CellValueNeeded += (_, e) =>
        {
            if (!UseSampleData) return;
            e.Value = e.ColumnIndex switch
            {
                0 => $"TX-{e.RowIndex + 100000:D7}",
                1 => (e.RowIndex % 4) switch { 0 => "NYSE-CORE", 1 => "NASDAQ-OPT", 2 => "LSE-FX", _ => "TSE-DERIV" },
                2 => $"{(100.0 + ((e.RowIndex * 17) % 9000) / 10.0):C2}",
                3 => $"{((e.RowIndex * 31) % 500) + 10} lots",
                _ => $"Cell [{e.RowIndex:N0}, {e.ColumnIndex}]"
            };
        };
        _editor.KeyDown += OnEditorKeyDown;
        _editor.LostFocus += (_, _) => { if (_editing && !_committing) CommitEdit(); };
        Controls.Add(_editor);
        OnThemeApplied();
    }

    public event Action<int, int, object?>? CellSelected;

    /// <summary>Raised when <see cref="SelectedRange"/> changes.</summary>
    public event EventHandler? SelectedRangeChanged;
    public event EventHandler<VirtualCellValueNeededEventArgs>? CellValueNeeded { add => _grid.CellValueNeeded += value; remove => _grid.CellValueNeeded -= value; }
    public event EventHandler<VirtualCellValuePushedEventArgs>? CellValuePushed { add => _grid.CellValuePushed += value; remove => _grid.CellValuePushed -= value; }

    /// <summary>Shows generated sample data until a handler supplies values; turn it off when you provide your own.</summary>
    public bool UseSampleData { get; set; } = true;

    public bool AllowEdit { get; set; } = true;
    public int SelectedRow => _selectedRow;
    public int SelectedCol => _selectedColumn;

    /// <summary><see cref="VirtualGridSelectionMode.Cell"/> (default) keeps a single active cell; <see cref="VirtualGridSelectionMode.Range"/> enables Ctrl+A, Shift+click and Shift+arrows range selection.</summary>
    public VirtualGridSelectionMode SelectionMode
    {
        get => _selectionMode;
        set
        {
            if (_selectionMode == value) return;
            _selectionMode = value;
            if (value == VirtualGridSelectionMode.Cell) CollapseRange();
        }
    }

    /// <summary>Maximum number of cells <see cref="GetSelectedText"/> and Ctrl+C put on the clipboard; larger ranges are cut off after the last complete row that fits.</summary>
    public int MaxCopyCells { get; set; } = 1_000_000;

    /// <summary>The selected cells; just the active cell unless a range was selected.</summary>
    public VirtualGridRange SelectedRange
    {
        get
        {
            if (_grid.RowCount == 0 || _grid.ColumnCount == 0) return new VirtualGridRange(0, 0, -1, -1);
            var lastRow = _grid.RowCount - 1;
            var lastColumn = _grid.ColumnCount - 1;
            return new VirtualGridRange(
                Math.Min(Math.Min(_anchorRow, _rangeEndRow), lastRow),
                Math.Min(Math.Min(_anchorColumn, _rangeEndColumn), lastColumn),
                Math.Min(Math.Max(_anchorRow, _rangeEndRow), lastRow),
                Math.Min(Math.Max(_anchorColumn, _rangeEndColumn), lastColumn));
        }
    }

    /// <summary>Selects every cell; requires <see cref="VirtualGridSelectionMode.Range"/>. The active cell is kept.</summary>
    public void SelectAll()
    {
        if (_selectionMode != VirtualGridSelectionMode.Range || _grid.RowCount == 0 || _grid.ColumnCount == 0) return;
        SetRange(0, 0, _grid.RowCount - 1, _grid.ColumnCount - 1);
    }

    /// <summary>Selects a rectangular range and makes its first cell active; requires <see cref="VirtualGridSelectionMode.Range"/>, otherwise only the first cell is selected.</summary>
    public void SelectRange(int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        if (_grid.RowCount == 0 || _grid.ColumnCount == 0) return;
        SelectCell(firstRow, firstColumn);
        if (_selectionMode != VirtualGridSelectionMode.Range) return;
        SetRange(_anchorRow, _anchorColumn, Math.Clamp(lastRow, 0, _grid.RowCount - 1), Math.Clamp(lastColumn, 0, _grid.ColumnCount - 1));
    }

    /// <summary>The selected range as tab-separated text (rows end with CR LF); cells with tabs, line breaks or quotes are quoted when the range has several cells.</summary>
    public string GetSelectedText()
    {
        var range = SelectedRange;
        if (range.CellCount == 0) return string.Empty;
        string Text(int row, int column) => Convert.ToString(_grid.GetCellValue(row, column), CultureInfo.CurrentCulture) ?? string.Empty;
        if (range.CellCount == 1) return Text(range.FirstRow, range.FirstColumn);

        var rows = (int)Math.Min(range.RowCount, Math.Max(1L, MaxCopyCells / (long)range.ColumnCount));
        var builder = new StringBuilder();
        for (var r = 0; r < rows; r++)
        {
            if (r > 0) builder.Append("\r\n");
            for (var c = range.FirstColumn; c <= range.LastColumn; c++)
            {
                if (c > range.FirstColumn) builder.Append('\t');
                var text = Text(range.FirstRow + r, c);
                if (text.IndexOfAny(new[] { '\t', '\r', '\n', '"' }) >= 0) builder.Append('"').Append(text.Replace("\"", "\"\"")).Append('"');
                else builder.Append(text);
            }
        }

        return builder.ToString();
    }

    private void SetRange(int anchorRow, int anchorColumn, int endRow, int endColumn)
    {
        var before = SelectedRange;
        _anchorRow = anchorRow;
        _anchorColumn = anchorColumn;
        _rangeEndRow = endRow;
        _rangeEndColumn = endColumn;
        Invalidate();
        NotifyRangeChanged(before);
    }

    private void CollapseRange()
    {
        if (_grid.RowCount == 0 || _grid.ColumnCount == 0) return;
        SetRange(_selectedRow, _selectedColumn, _selectedRow, _selectedColumn);
    }

    private void NotifyRangeChanged(VirtualGridRange before)
    {
        var after = SelectedRange;
        if (before.FirstRow == after.FirstRow && before.FirstColumn == after.FirstColumn && before.LastRow == after.LastRow && before.LastColumn == after.LastColumn) return;
        SelectedRangeChanged?.Invoke(this, EventArgs.Empty);
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.SelectionWithin, -1);
    }

    private bool InRange(int row, int column) => SelectedRange.Contains(row, column);
    private bool RowInRange(int row) { var range = SelectedRange; return row >= range.FirstRow && row <= range.LastRow; }
    private bool ColumnInRange(int column) { var range = SelectedRange; return column >= range.FirstColumn && column <= range.LastColumn; }

    public int RowCount
    {
        get => _grid.RowCount;
        set { _grid.RowCount = value; UpdateScrollBars(); Invalidate(); }
    }

    public int ColumnCount
    {
        get => _grid.ColumnCount;
        set { _grid.ColumnCount = value; UpdateScrollBars(); Invalidate(); }
    }

    public int ColumnWidth
    {
        get => _columnWidth;
        set { _columnWidth = Math.Max(40, value); UpdateScrollBars(); }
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
            PositionEditor();
            Invalidate();
        }
    }

    /// <summary>Column captions; missing ones show "Column n".</summary>
    public List<string> ColumnTitles => _titles;

    public object? GetCellValue(int rowIndex, int columnIndex) => _grid.GetCellValue(rowIndex, columnIndex);

    public void SetCellValue(int rowIndex, int columnIndex, object? value)
    {
        _grid.SetCellValue(rowIndex, columnIndex, value);
        Invalidate();
    }

    public void SelectCell(int row, int column) => MoveTo(row, column, false);

    private void MoveTo(int row, int column, bool extend)
    {
        if (_grid.RowCount == 0 || _grid.ColumnCount == 0) return;
        EndEdit(false);
        var before = SelectedRange;
        _selectedRow = Math.Clamp(row, 0, _grid.RowCount - 1);
        _selectedColumn = Math.Clamp(column, 0, _grid.ColumnCount - 1);
        if (extend && _selectionMode == VirtualGridSelectionMode.Range)
        {
            _rangeEndRow = _selectedRow;
            _rangeEndColumn = _selectedColumn;
        }
        else
        {
            _anchorRow = _rangeEndRow = _selectedRow;
            _anchorColumn = _rangeEndColumn = _selectedColumn;
        }

        EnsureVisible(new Rectangle(RowHeaderPx + _selectedColumn * ColPx, (int)Math.Min(int.MaxValue / 2L, (long)_selectedRow * RowPx), ColPx, RowPx + HeaderPx));
        Invalidate();
        CellSelected?.Invoke(_selectedRow, _selectedColumn, _grid.GetCellValue(_selectedRow, _selectedColumn));
        NotifyRangeChanged(before);
    }

    // ---- geometry -----------------------------------------------------------------------

    private int HeaderPx => S(34);
    private int RowPx => S(RowHeight);
    private int ColPx => S(_columnWidth);
    private int RowHeaderPx => S(76);
    protected override int LineHeight => RowPx;

    protected override Size ContentSize
    {
        get
        {
            var height = Math.Min(2_000_000_000L, HeaderPx + (long)_grid.RowCount * RowPx);
            var width = Math.Min(2_000_000_000L, RowHeaderPx + (long)_grid.ColumnCount * ColPx);
            return new Size((int)width, (int)height);
        }
    }

    private Rectangle CellsArea
    {
        get
        {
            var view = ViewPort;
            return new Rectangle(view.X + RowHeaderPx, view.Y + HeaderPx, Math.Max(0, view.Width - RowHeaderPx), Math.Max(0, view.Height - HeaderPx));
        }
    }

    private Rectangle CellRect(int row, int column)
    {
        var view = ViewPort;
        return new Rectangle(view.X + RowHeaderPx + column * ColPx - ScrollX, view.Y + HeaderPx + (int)((long)row * RowPx - ScrollY), ColPx, RowPx);
    }

    private (int Row, int Column) CellAt(Point location)
    {
        var area = CellsArea;
        if (!area.Contains(location)) return (-1, -1);
        var row = (int)((location.Y - area.Y + (long)ScrollY) / RowPx);
        var column = (location.X - area.X + ScrollX) / ColPx;
        return row < _grid.RowCount && column < _grid.ColumnCount ? (row, column) : (-1, -1);
    }

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        _editor.BackColor = Colors.Surface;
        _editor.ForeColor = Colors.Text;
        _editor.Font = Font;
    }

    protected override void OnScrolled()
    {
        PositionEditor();
        base.OnScrolled();
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        PositionEditor();
    }

    // Geometry is laid out left to right; painting mirrors across the view port and the mouse is mapped back.
    private Point Logical(Point p) => IsRtl ? new Point(MirrorXInView(p.X) - 1, p.Y) : p;

    private int LineX(int x) => IsRtl ? MirrorXInView(x) - 1 : x;

    private void DrawText(Graphics g, string text, Font font, Rectangle logicalBounds, Color color, ContentAlignment alignment = ContentAlignment.MiddleLeft) =>
        Chrome.DrawText(g, text, font, MirrorInView(logicalBounds), color, alignment, rightToLeft: IsRtl ? RightToLeft.Yes : RightToLeft.No);

    // ---- painting -----------------------------------------------------------------------

    private string Title(int column) => column < _titles.Count ? _titles[column] : UseSampleData && column < SampleTitles.Length ? SampleTitles[column] : $"Column {column + 1}";

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintFrame(g);
        var view = ViewPort;
        var area = CellsArea;
        if (view.Width <= 0 || view.Height <= 0) return;

        if (_grid.RowCount == 0 || _grid.ColumnCount == 0)
        {
            Chrome.DrawText(g, "No cells", Font, view, Colors.Muted, ContentAlignment.MiddleCenter);
            return;
        }

        var firstRow = (int)Math.Max(0, ScrollY / RowPx);
        var lastRow = (int)Math.Min(_grid.RowCount - 1, ((long)ScrollY + area.Height) / RowPx);
        var firstColumn = Math.Max(0, ScrollX / ColPx);
        var lastColumn = Math.Min(_grid.ColumnCount - 1, (ScrollX + area.Width) / ColPx);

        g.SetClip(MirrorInView(area));
        var range = SelectedRange;
        var multi = range.CellCount > 1;
        var drawArea = MirrorInView(area);
        using (var line = new Pen(Chrome.Blend(Colors.Surface, Colors.Border, 0.6)))
        {
            for (var r = firstRow; r <= lastRow; r++)
            {
                var rowRect = CellRect(r, 0);
                var hovered = r == _hotRow && Enabled;
                var back = hovered ? Colors.HoverBack : r % 2 == 1 && !Colors.HighContrast ? Chrome.Blend(Colors.Surface, Colors.Alt, 0.5) : Colors.Surface;
                using (var brush = new SolidBrush(back)) g.FillRectangle(brush, drawArea.X, rowRect.Y, drawArea.Width, rowRect.Height);
                g.DrawLine(line, drawArea.X, rowRect.Bottom - 1, drawArea.Right, rowRect.Bottom - 1);

                for (var c = firstColumn; c <= lastColumn; c++)
                {
                    var cell = CellRect(r, c);
                    var drawCell = MirrorInView(cell);
                    var selected = r == _selectedRow && c == _selectedColumn;
                    var inRange = multi && range.Contains(r, c);
                    if (inRange && !selected)
                    {
                        using var rangeTint = new SolidBrush(Chrome.Blend(Colors.Surface, Colors.SelectionBack, Colors.HighContrast ? 1 : 0.4));
                        g.FillRectangle(rangeTint, drawCell);
                    }

                    if (selected)
                    {
                        using var tint = new SolidBrush(Chrome.Blend(Colors.Surface, Colors.SelectionBack, Colors.HighContrast ? 1 : 0.75));
                        g.FillRectangle(tint, drawCell);
                        if (!multi)
                        {
                            using var pen = new Pen(Colors.Primary, 2f);
                            g.DrawRectangle(pen, drawCell.X + 1, drawCell.Y + 1, drawCell.Width - 3, drawCell.Height - 3);
                        }
                    }

                    if (selected && _editing) continue;
                    var value = _grid.GetCellValue(r, c);
                    var numeric = value is IConvertible and not string and not bool and not DateTime;
                    DrawText(g, Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty, Font, new Rectangle(cell.X + S(8), cell.Y, Math.Max(0, cell.Width - S(16)), cell.Height), (selected || inRange) && Colors.HighContrast ? Colors.SelectionText : Colors.Text, numeric ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft);
                }
            }

            for (var c = firstColumn; c <= lastColumn + 1; c++)
            {
                var x = LineX(CellRect(0, c).X - 1);
                g.DrawLine(line, x, area.Y, x, area.Bottom);
            }
        }

        if (multi) PaintRangeOutline(g, range);

        g.SetClip(MirrorInView(new Rectangle(view.X + RowHeaderPx, view.Y, Math.Max(0, view.Width - RowHeaderPx), HeaderPx)));
        using (var brush = new SolidBrush(Colors.Header)) g.FillRectangle(brush, view.X, view.Y, view.Width, HeaderPx);
        using (var divider = new Pen(Chrome.Blend(Colors.Header, Colors.Border, 0.9)))
        {
            for (var c = firstColumn; c <= lastColumn; c++)
            {
                var cell = CellRect(0, c);
                var header = new Rectangle(cell.X, view.Y, cell.Width, HeaderPx);
                var current = ColumnInRange(c);
                if (current)
                {
                    using var tint = new SolidBrush(Chrome.Blend(Colors.Header, Colors.Primary, 0.14));
                    g.FillRectangle(tint, MirrorInView(header));
                }

                DrawText(g, Title(c), BoldFont, new Rectangle(header.X + S(8), header.Y, Math.Max(0, header.Width - S(16)), header.Height), Colors.Text);
                var edge = LineX(header.Right - 1);
                g.DrawLine(divider, edge, header.Y + S(8), edge, header.Bottom - S(8));
            }
        }

        var rowHeaderArea = new Rectangle(view.X, view.Y + HeaderPx, RowHeaderPx, Math.Max(0, view.Height - HeaderPx));
        g.SetClip(MirrorInView(rowHeaderArea));
        using (var brush = new SolidBrush(Colors.Header)) g.FillRectangle(brush, MirrorInView(rowHeaderArea));
        for (var r = firstRow; r <= lastRow; r++)
        {
            var rowRect = CellRect(r, 0);
            if (RowInRange(r))
            {
                using var tint = new SolidBrush(Chrome.Blend(Colors.Header, Colors.Primary, 0.14));
                g.FillRectangle(tint, MirrorInView(new Rectangle(view.X, rowRect.Y, RowHeaderPx, rowRect.Height)));
            }

            DrawText(g, (r + 1).ToString("N0", CultureInfo.CurrentCulture), Font, new Rectangle(view.X + S(6), rowRect.Y, RowHeaderPx - S(14), rowRect.Height), RowInRange(r) ? Colors.Text : Colors.Muted, ContentAlignment.MiddleRight);
        }

        g.ResetClip();
        using (var cornerBrush = new SolidBrush(Colors.Header)) g.FillRectangle(cornerBrush, MirrorInView(new Rectangle(view.X, view.Y, RowHeaderPx, HeaderPx)));
        DrawText(g, "#", BoldFont, new Rectangle(view.X + S(6), view.Y, RowHeaderPx - S(14), HeaderPx), Colors.Muted, ContentAlignment.MiddleRight);
        using var border = new Pen(Colors.Border);
        g.DrawLine(border, view.X, view.Y + HeaderPx - 1, view.Right, view.Y + HeaderPx - 1);
        g.DrawLine(border, LineX(view.X + RowHeaderPx - 1), view.Y, LineX(view.X + RowHeaderPx - 1), view.Bottom);
    }

    // ---- editing ------------------------------------------------------------------------

    private void PaintRangeOutline(Graphics g, VirtualGridRange range)
    {
        var view = ViewPort;
        long Clamp(long value) => Math.Max(-100_000L, Math.Min(100_000L, value));
        var left = view.X + RowHeaderPx + (long)range.FirstColumn * ColPx - ScrollX;
        var right = view.X + RowHeaderPx + (long)(range.LastColumn + 1) * ColPx - ScrollX;
        var top = view.Y + HeaderPx + (long)range.FirstRow * RowPx - ScrollY;
        var bottom = view.Y + HeaderPx + (long)(range.LastRow + 1) * RowPx - ScrollY;
        var rect = MirrorInView(new Rectangle((int)Clamp(left), (int)Clamp(top), (int)(Clamp(right) - Clamp(left)), (int)(Clamp(bottom) - Clamp(top))));
        using var pen = new Pen(Colors.Primary, 2f);
        g.DrawRectangle(pen, rect.X + 1, rect.Y + 1, rect.Width - 3, rect.Height - 3);
    }

    private void PositionEditor()
    {
        if (!_editing) return;
        var cell = CellRect(_selectedRow, _selectedColumn);
        var visible = CellsArea.IntersectsWith(cell);
        _editor.Visible = visible;
        if (!visible) return;
        var h = Math.Min(_editor.PreferredHeight, cell.Height - S(4));
        _editor.Bounds = MirrorInView(new Rectangle(cell.X + S(8), cell.Y + (cell.Height - h) / 2, Math.Max(10, cell.Width - S(16)), h));
    }

    private void BeginEdit(string? initialText = null)
    {
        if (!AllowEdit || !Enabled || _grid.RowCount == 0) return;
        _editing = true;
        _editor.Text = initialText ?? Convert.ToString(_grid.GetCellValue(_selectedRow, _selectedColumn), CultureInfo.CurrentCulture) ?? string.Empty;
        PositionEditor();
        _editor.Visible = true;
        _editor.Focus();
        if (initialText is null) _editor.SelectAll();
        else _editor.SelectionStart = _editor.TextLength;
        Invalidate();
    }

    private void CommitEdit()
    {
        if (!_editing) return;
        _committing = true;
        try
        {
            var text = _editor.Text;
            EndEdit(false);
            _grid.SetCellValue(_selectedRow, _selectedColumn, text);
            Invalidate();
        }
        finally
        {
            _committing = false;
        }
    }

    private void EndEdit(bool refocus)
    {
        if (!_editing) return;
        _editing = false;
        _editor.Visible = false;
        if (refocus) Focus();
        Invalidate();
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            CommitEdit();
            Focus();
            SelectCell(_selectedRow + 1, _selectedColumn);
        }
        else if (e.KeyCode == Keys.Escape)
        {
            e.SuppressKeyPress = true;
            EndEdit(true);
        }
    }

    // ---- input --------------------------------------------------------------------------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var (row, _) = CellAt(Logical(e.Location));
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
        if (e.Button != MouseButtons.Left) return;
        var (row, column) = CellAt(Logical(e.Location));
        if (row >= 0) MoveTo(row, column, (ModifierKeys & Keys.Shift) == Keys.Shift);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left && CellAt(Logical(e.Location)).Row >= 0) BeginEdit();
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End or Keys.Enter or Keys.F2
        || ((keyData & Keys.KeyCode) == Keys.Tab && (keyData & Keys.Control) == 0 && CanTab((keyData & Keys.Shift) != 0))
        || base.IsInputKey(keyData);

    private bool CanTab(bool backwards) =>
        _grid.RowCount > 0 && _grid.ColumnCount > 0 && (backwards ? _selectedRow > 0 || _selectedColumn > 0 : _selectedRow < _grid.RowCount - 1 || _selectedColumn < _grid.ColumnCount - 1);

    private void CopyCell()
    {
        var text = GetSelectedText();
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, text), true, 8, 60);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_grid.RowCount == 0 || _grid.ColumnCount == 0) return;
        var page = Math.Max(1, CellsArea.Height / RowPx - 1);
        if (e.Control && e.KeyCode == Keys.C)
        {
            CopyCell();
            e.Handled = true;
            return;
        }

        switch (Rtl.FlipArrow(e.KeyCode, IsRtl))
        {
            case Keys.Tab when !e.Control && CanTab(e.Shift):
                var next = _selectedColumn + (e.Shift ? -1 : 1);
                if (next < 0) SelectCell(_selectedRow - 1, _grid.ColumnCount - 1);
                else if (next >= _grid.ColumnCount) SelectCell(_selectedRow + 1, 0);
                else SelectCell(_selectedRow, next);
                break;
            case Keys.Down: MoveTo(_selectedRow + 1, _selectedColumn, e.Shift); break;
            case Keys.Up: MoveTo(_selectedRow - 1, _selectedColumn, e.Shift); break;
            case Keys.Right: MoveTo(_selectedRow, _selectedColumn + 1, e.Shift); break;
            case Keys.Left: MoveTo(_selectedRow, _selectedColumn - 1, e.Shift); break;
            case Keys.PageDown: MoveTo(_selectedRow + page, _selectedColumn, e.Shift); break;
            case Keys.PageUp: MoveTo(_selectedRow - page, _selectedColumn, e.Shift); break;
            case Keys.Home: MoveTo(e.Control ? 0 : _selectedRow, 0, e.Shift); break;
            case Keys.End: MoveTo(e.Control ? _grid.RowCount - 1 : _selectedRow, _grid.ColumnCount - 1, e.Shift); break;
            case Keys.A when e.Control && _selectionMode == VirtualGridSelectionMode.Range: SelectAll(); break;
            case Keys.F2 or Keys.Enter: BeginEdit(); break;
            default: return;
        }

        e.Handled = true;
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (char.IsControl(e.KeyChar) || !AllowEdit) return;
        BeginEdit(e.KeyChar.ToString());
        e.Handled = true;
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new VirtualGridAccessibleObject(this);

    private sealed class VirtualGridAccessibleObject : ControlAccessibleObject
    {
        private readonly EnterpriseVirtualGridControl _owner;

        public VirtualGridAccessibleObject(EnterpriseVirtualGridControl owner) : base(owner) => _owner = owner;

        public override AccessibleRole Role => AccessibleRole.Table;
        public override AccessibleStates State => base.State | (_owner._selectionMode == VirtualGridSelectionMode.Range ? AccessibleStates.MultiSelectable | AccessibleStates.ExtSelectable : 0);
        public override string? Description
        {
            get
            {
                var count = _owner.SelectedRange.CellCount;
                var hint = "Use arrow keys to move between cells, Enter or F2 to edit.";
                if (_owner._selectionMode == VirtualGridSelectionMode.Range) hint += " Shift with arrow keys extends the selection, Control+A selects all cells, Control+C copies.";
                return count > 1 ? $"{hint} {count:N0} cells selected." : hint;
            }
        }
        public override int GetChildCount() => _owner._grid.RowCount == 0 || _owner._grid.ColumnCount == 0 ? 0 : 1 + _owner._grid.RowCount;

        public override AccessibleObject? GetChild(int index)
        {
            if (index < 0 || index >= GetChildCount()) return null;
            return new VirtualRowAccessibleObject(_owner, this, index - 1);
        }

        public override AccessibleObject? GetFocused()
        {
            if (!_owner.Focused || _owner._grid.RowCount == 0 || _owner._grid.ColumnCount == 0) return null;
            return new VirtualCellAccessibleObject(_owner, GetChild(_owner._selectedRow + 1)!, _owner._selectedRow, _owner._selectedColumn);
        }
    }

    private sealed class VirtualRowAccessibleObject : AccessibleObject
    {
        private readonly EnterpriseVirtualGridControl _owner;
        private readonly AccessibleObject _parent;
        private readonly int _row;

        public VirtualRowAccessibleObject(EnterpriseVirtualGridControl owner, AccessibleObject parent, int row)
        {
            _owner = owner;
            _parent = parent;
            _row = row;
        }

        public override AccessibleObject? Parent => _parent;
        public override AccessibleRole Role => AccessibleRole.Row;
        public override string? Name => _row < 0 ? "Column headers" : $"Row {_row + 1:N0}";
        public override Rectangle Bounds
        {
            get
            {
                var view = _owner.ViewPort;
                var bounds = _row < 0
                    ? new Rectangle(view.X + _owner.RowHeaderPx, view.Y, Math.Max(0, view.Width - _owner.RowHeaderPx), _owner.HeaderPx)
                    : new Rectangle(view.X, _owner.CellRect(_row, 0).Y, view.Width, _owner.RowPx);
                return _owner.IsHandleCreated ? _owner.RectangleToScreen(_owner.MirrorInView(bounds)) : Rectangle.Empty;
            }
        }
        public override AccessibleStates State => AccessibleStates.Focusable | (_row >= 0 && _owner.RowInRange(_row) ? AccessibleStates.Selected : 0);
        public override int GetChildCount() => _owner._grid.ColumnCount;
        public override AccessibleObject? GetChild(int index) =>
            index < 0 || index >= GetChildCount() ? null : new VirtualCellAccessibleObject(_owner, this, _row, index);
    }

    private sealed class VirtualCellAccessibleObject : AccessibleObject
    {
        private readonly EnterpriseVirtualGridControl _owner;
        private readonly AccessibleObject _parent;
        private readonly int _row;
        private readonly int _column;

        public VirtualCellAccessibleObject(EnterpriseVirtualGridControl owner, AccessibleObject parent, int row, int column)
        {
            _owner = owner;
            _parent = parent;
            _row = row;
            _column = column;
        }

        public override AccessibleObject? Parent => _parent;
        public override AccessibleRole Role => _row < 0 ? AccessibleRole.ColumnHeader : AccessibleRole.Cell;
        public override string? Name
        {
            get
            {
                var title = _owner.Title(_column);
                return _row < 0 ? title : $"{title}, row {_row + 1:N0}, {Value}";
            }
        }
        public override string? Value => _row < 0 ? null : Convert.ToString(_owner.GetCellValue(_row, _column), CultureInfo.CurrentCulture);
        public override Rectangle Bounds
        {
            get
            {
                var cell = _owner.CellRect(Math.Max(0, _row), _column);
                if (_row < 0) cell.Y = _owner.ViewPort.Y;
                return _owner.IsHandleCreated ? _owner.RectangleToScreen(_owner.MirrorInView(cell)) : Rectangle.Empty;
            }
        }
        public override AccessibleStates State
        {
            get
            {
                if (_row < 0) return AccessibleStates.Focusable;
                var state = AccessibleStates.Focusable | AccessibleStates.Selectable;
                if (!_owner.AllowEdit) state |= AccessibleStates.ReadOnly;
                if (_owner.InRange(_row, _column)) state |= AccessibleStates.Selected;
                if (_owner.Focused && _row == _owner._selectedRow && _column == _owner._selectedColumn) state |= AccessibleStates.Focused;
                return state;
            }
        }
        public override string? DefaultAction => _row >= 0 && _owner.AllowEdit ? "Edit" : null;

        public override void DoDefaultAction()
        {
            if (_row < 0 || !_owner.AllowEdit) return;
            _owner.SelectCell(_row, _column);
            _owner.BeginEdit();
        }

        public override void Select(AccessibleSelection flags)
        {
            if (_row < 0) return;
            if (flags.HasFlag(AccessibleSelection.TakeFocus)) _owner.Focus();
            if (flags.HasFlag(AccessibleSelection.ExtendSelection) && _owner._selectionMode == VirtualGridSelectionMode.Range) _owner.MoveTo(_row, _column, true);
            else if (flags.HasFlag(AccessibleSelection.TakeSelection) || flags.HasFlag(AccessibleSelection.AddSelection)) _owner.SelectCell(_row, _column);
        }
    }
}
