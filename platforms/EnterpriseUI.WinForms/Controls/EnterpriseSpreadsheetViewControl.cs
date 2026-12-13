using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using EnterpriseUI.Office;
using TextBox = System.Windows.Forms.TextBox;

namespace EnterpriseUI.WinForms;

public sealed class SpreadsheetCellChangedEventArgs : EventArgs
{
    public SpreadsheetCellChangedEventArgs(string sheet, string address) { Sheet = sheet; Address = address; }
    public string Sheet { get; }
    public string Address { get; }
}

/// <summary>
/// Spreadsheet with a formula bar, a cell grid, sheet tabs, range selection, in-cell editing, formulas (see <see cref="SpreadsheetFormulaEngine"/>),
/// number formats, copy and paste as tab-separated text, undo and CSV import and export. It edits a <see cref="SpreadsheetWorkbook"/>.
/// </summary>
[DefaultEvent("CellChanged")]
[ToolboxItem(true)]
[Description("Spreadsheet with formulas.")]
public class EnterpriseSpreadsheetViewControl : EnterpriseContainerBase
{
    private const int MaxColumns = 100;
    private const int MaxRows = 2000;
    private readonly TextBox _nameBox = new() { BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Center };
    private readonly TextBox _formulaBox = new() { BorderStyle = BorderStyle.FixedSingle };
    private readonly Label _fx = new() { Text = "fx", TextAlign = ContentAlignment.MiddleCenter, AutoSize = false };
    private readonly Panel _formulaBar = new() { Dock = DockStyle.Top };
    private readonly ToolStrip _sheetTabs = new() { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Bottom, CanOverflow = true, Padding = new Padding(4, 2, 4, 2) };
    private readonly SheetGrid _grid;
    private readonly Dictionary<SpreadsheetWorksheet, SpreadsheetFormulaEngine> _engines = new();
    private readonly List<List<(string Sheet, string Address, string OldRaw, string NewRaw)>> _undo = new();
    private readonly List<List<(string Sheet, string Address, string OldRaw, string NewRaw)>> _redo = new();
    private SpreadsheetWorkbook _workbook = new();
    private int _active;
    private bool _syncing;

    public EnterpriseSpreadsheetViewControl()
    {
        Size = new Size(720, 420);
        AccessibleRole = AccessibleRole.Table;
        AccessibleName = "Spreadsheet";
        _workbook.Worksheets.Add(new SpreadsheetWorksheet { Name = "Sheet1" });
        _grid = new SheetGrid(this) { Dock = DockStyle.Fill };
        _formulaBar.Height = 30;
        _formulaBar.Controls.Add(_formulaBox);
        _formulaBar.Controls.Add(_fx);
        _formulaBar.Controls.Add(_nameBox);
        Controls.Add(_grid);
        Controls.Add(_sheetTabs);
        Controls.Add(_formulaBar);
        _nameBox.KeyDown += OnNameKeyDown;
        _formulaBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                SetCellText(_grid.ActiveAddress, _formulaBox.Text);
                _grid.MoveActive(0, 1, extend: false);
                _grid.Focus();
                e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                SyncFormulaBar();
                _grid.Focus();
                e.Handled = e.SuppressKeyPress = true;
            }
        };
        _grid.ActiveCellChanged += (_, _) =>
        {
            SyncFormulaBar();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        };
        BuildTabs();
        LayoutFormulaBar();
        ApplyTheme();
        SyncFormulaBar();
    }

    /// <summary>Raised when a cell was edited, cleared or pasted into.</summary>
    [Category("Property Changed")] public event EventHandler<SpreadsheetCellChangedEventArgs>? CellChanged;

    [Category("Behavior")] public event EventHandler? SelectionChanged;

    [Category("Behavior")] public event EventHandler? ActiveSheetChanged;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public SpreadsheetWorkbook Workbook
    {
        get => _workbook;
        set
        {
            _workbook = value ?? throw new ArgumentNullException(nameof(value));
            if (_workbook.Worksheets.Count == 0) _workbook.Worksheets.Add(new SpreadsheetWorksheet { Name = "Sheet1" });
            _engines.Clear();
            _undo.Clear();
            _redo.Clear();
            _active = 0;
            BuildTabs();
            _grid.ResetSelection();
            RefreshAll();
        }
    }

    [Browsable(false)] public SpreadsheetWorksheet ActiveSheet => _workbook.Worksheets[_active];

    [Browsable(false)]
    public int ActiveSheetIndex
    {
        get => _active;
        set
        {
            value = Math.Max(0, Math.Min(_workbook.Worksheets.Count - 1, value));
            if (value == _active) return;
            _active = value;
            BuildTabs();
            _grid.ResetSelection();
            RefreshAll();
            ActiveSheetChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The selected range such as "B2:D5", or the single active cell.</summary>
    [Browsable(false)] public string SelectedRange => _grid.SelectedRangeText;

    [Browsable(false)] public string ActiveCell => _grid.ActiveAddress;

    [Browsable(false)] public bool CanUndo => _undo.Count > 0;
    [Browsable(false)] public bool CanRedo => _redo.Count > 0;

    [Category("Appearance"), DefaultValue(true)]
    public bool ShowFormulaBar { get => _formulaBar.Visible; set => _formulaBar.Visible = value; }

    [Category("Appearance"), DefaultValue(true)]
    public bool ShowSheetTabs { get => _sheetTabs.Visible; set => _sheetTabs.Visible = value; }

    [Category("Behavior"), DefaultValue(false)]
    public bool ReadOnly { get; set; }

    public SpreadsheetWorksheet AddSheet(string? name = null)
    {
        var index = _workbook.Worksheets.Count + 1;
        name ??= "Sheet" + index.ToString(CultureInfo.InvariantCulture);
        while (_workbook.Worksheets.Any(w => string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase))) name = "Sheet" + (++index).ToString(CultureInfo.InvariantCulture);
        var sheet = new SpreadsheetWorksheet { Name = name };
        _workbook.Worksheets.Add(sheet);
        ActiveSheetIndex = _workbook.Worksheets.Count - 1;
        BuildTabs();
        return sheet;
    }

    // ---- cell access ----

    /// <summary>The text a user would type to produce the cell: the formula with "=", the number or the text.</summary>
    public string GetCellText(string address) => RawOf(ActiveSheet, address);

    /// <summary>The calculated value: a double, string, bool or <see cref="SpreadsheetError"/>; null for an empty cell.</summary>
    public object? GetCellValue(string address) => EngineFor(ActiveSheet).Evaluate(address);

    /// <summary>Text of the cell as the grid shows it, after formulas and number formats.</summary>
    public string GetDisplayText(string address) => DisplayOf(ActiveSheet, address);

    /// <summary>Sets a cell from typed text: "=A1+B1" is a formula, numbers and TRUE or FALSE are typed values, anything else is text.</summary>
    public void SetCellText(string address, string? text) => Apply(new[] { (address, text ?? string.Empty) }, record: true);

    /// <summary>Applies a .NET number format (for example "C2", "0.00", "P1") to every cell of a range such as "B2:B20".</summary>
    public void SetFormat(string range, string? format)
    {
        foreach (var address in Expand(range))
        {
            if (!ActiveSheet.Cells.TryGetValue(address, out var cell)) { if (string.IsNullOrEmpty(format)) continue; cell = ActiveSheet.GetOrCreateCell(address); }
            cell.FormatString = string.IsNullOrEmpty(format) ? null : format;
        }

        _grid.Invalidate();
    }

    public void Recalculate()
    {
        EngineFor(ActiveSheet).Invalidate();
        _grid.Invalidate();
        SyncFormulaBar();
    }

    public void Undo() => Replay(_undo, _redo, useOld: true);
    public void Redo() => Replay(_redo, _undo, useOld: false);

    // ---- CSV ----

    public void ImportCsv(string path)
    {
        var rows = File.ReadAllLines(path);
        var changes = new List<(string, string)>();
        for (var r = 0; r < Math.Min(rows.Length, MaxRows); r++)
        {
            var cells = SplitCsv(rows[r]);
            for (var c = 0; c < Math.Min(cells.Count, MaxColumns); c++) changes.Add((SpreadsheetAddress.Format(c, r), cells[c]));
        }

        Apply(changes, record: true);
    }

    public void ExportCsv(string path)
    {
        var sheet = ActiveSheet;
        var max = sheet.Cells.Keys.Select(k => SpreadsheetAddress.TryParse(k, out var c, out var r) ? (c, r) : (-1, -1)).Where(p => p.Item1 >= 0).ToList();
        var builder = new StringBuilder();
        if (max.Count > 0)
        {
            var rows = max.Max(p => p.Item2);
            var columns = max.Max(p => p.Item1);
            for (var r = 0; r <= rows; r++)
            {
                for (var c = 0; c <= columns; c++)
                {
                    if (c > 0) builder.Append(',');
                    var text = DisplayOf(sheet, SpreadsheetAddress.Format(c, r));
                    builder.Append(text.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : text);
                }

                builder.AppendLine();
            }
        }

        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
    }

    private static List<string> SplitCsv(string line)
    {
        var cells = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else current.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { cells.Add(current.ToString()); current.Clear(); }
            else current.Append(ch);
        }

        cells.Add(current.ToString());
        return cells;
    }

    // ---- internals shared with the grid ----

    internal SpreadsheetFormulaEngine EngineFor(SpreadsheetWorksheet sheet)
    {
        if (!_engines.TryGetValue(sheet, out var engine)) _engines[sheet] = engine = new SpreadsheetFormulaEngine(sheet);
        return engine;
    }

    internal string RawOf(SpreadsheetWorksheet sheet, string address)
    {
        if (!sheet.Cells.TryGetValue(address.ToUpperInvariant(), out var cell)) return string.Empty;
        if (!string.IsNullOrEmpty(cell.Formula)) return "=" + cell.Formula;
        return cell.Value switch
        {
            null => string.Empty,
            double d => d.ToString("G15", CultureInfo.InvariantCulture),
            bool b => b ? "TRUE" : "FALSE",
            _ => Convert.ToString(cell.Value, CultureInfo.InvariantCulture) ?? string.Empty
        };
    }

    internal string DisplayOf(SpreadsheetWorksheet sheet, string address)
    {
        var value = EngineFor(sheet).Evaluate(address);
        sheet.Cells.TryGetValue(address.ToUpperInvariant(), out var cell);
        return value switch
        {
            null => string.Empty,
            bool b => b ? "TRUE" : "FALSE",
            double d => FormatNumber(d, cell?.FormatString),
            SpreadsheetError e => e.Code,
            _ => Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty
        };
    }

    private static string FormatNumber(double value, string? format)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return SpreadsheetError.Value.Code;
        try { return value.ToString(string.IsNullOrEmpty(format) ? "G10" : format, CultureInfo.CurrentCulture); }
        catch (FormatException) { return value.ToString("G10", CultureInfo.CurrentCulture); }
    }

    internal bool IsNumeric(SpreadsheetWorksheet sheet, string address) => EngineFor(sheet).Evaluate(address) is double;
    internal bool IsError(SpreadsheetWorksheet sheet, string address) => EngineFor(sheet).Evaluate(address) is SpreadsheetError;

    internal void Apply(IEnumerable<(string Address, string Text)> changes, bool record)
    {
        if (ReadOnly) return;
        var sheet = ActiveSheet;
        var batch = new List<(string, string, string, string)>();
        foreach (var (address, text) in changes)
        {
            var key = address.ToUpperInvariant();
            if (!SpreadsheetAddress.TryParse(key, out var column, out var row) || column >= MaxColumns || row >= MaxRows) continue;
            var old = RawOf(sheet, key);
            var next = text.Trim();
            if (old == next) continue;
            WriteCell(sheet, key, next);
            batch.Add((sheet.Name, key, old, next));
        }

        if (batch.Count == 0) return;
        EngineFor(sheet).Invalidate();
        if (record)
        {
            _undo.Add(batch);
            if (_undo.Count > 100) _undo.RemoveAt(0);
            _redo.Clear();
        }

        _grid.Invalidate();
        SyncFormulaBar();
        foreach (var change in batch) CellChanged?.Invoke(this, new SpreadsheetCellChangedEventArgs(change.Item1, change.Item2));
    }

    private static void WriteCell(SpreadsheetWorksheet sheet, string address, string text)
    {
        if (text.Length == 0)
        {
            if (sheet.Cells.TryGetValue(address, out var existing) && string.IsNullOrEmpty(existing.FormatString)) sheet.Cells.Remove(address);
            else if (existing is not null) { existing.Value = null; existing.Formula = null; }
            return;
        }

        var cell = sheet.GetOrCreateCell(address);
        if (text.StartsWith("=", StringComparison.Ordinal) && text.Length > 1)
        {
            cell.Formula = text.Substring(1);
            cell.Value = null;
            return;
        }

        cell.Formula = null;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) cell.Value = number;
        else if (double.TryParse(text, NumberStyles.Number | NumberStyles.AllowCurrencySymbol, CultureInfo.CurrentCulture, out number)) cell.Value = number;
        else if (text.Equals("TRUE", StringComparison.OrdinalIgnoreCase)) cell.Value = true;
        else if (text.Equals("FALSE", StringComparison.OrdinalIgnoreCase)) cell.Value = false;
        else cell.Value = text;
    }

    private void Replay(List<List<(string Sheet, string Address, string OldRaw, string NewRaw)>> from, List<List<(string Sheet, string Address, string OldRaw, string NewRaw)>> to, bool useOld)
    {
        if (from.Count == 0) return;
        var batch = from[^1];
        from.RemoveAt(from.Count - 1);
        foreach (var change in batch)
        {
            var sheet = _workbook.Worksheets.FirstOrDefault(w => w.Name == change.Sheet);
            if (sheet is null) continue;
            WriteCell(sheet, change.Address, useOld ? change.OldRaw : change.NewRaw);
            EngineFor(sheet).Invalidate();
            CellChanged?.Invoke(this, new SpreadsheetCellChangedEventArgs(change.Sheet, change.Address));
        }

        to.Add(batch);
        _grid.Invalidate();
        SyncFormulaBar();
    }

    internal IEnumerable<string> Expand(string range)
    {
        var parts = range.Split(':');
        if (!SpreadsheetAddress.TryParse(parts[0].Trim(), out var c1, out var r1)) yield break;
        var c2 = c1;
        var r2 = r1;
        if (parts.Length > 1 && !SpreadsheetAddress.TryParse(parts[1].Trim(), out c2, out r2)) yield break;
        for (var r = Math.Min(r1, r2); r <= Math.Max(r1, r2); r++)
            for (var c = Math.Min(c1, c2); c <= Math.Max(c1, c2); c++) yield return SpreadsheetAddress.Format(c, r);
    }

    private void RefreshAll()
    {
        EngineFor(ActiveSheet).Invalidate();
        _grid.Invalidate();
        SyncFormulaBar();
    }

    private void SyncFormulaBar()
    {
        if (_syncing) return;
        _syncing = true;
        try
        {
            _nameBox.Text = _grid.SelectedRangeText;
            _formulaBox.Text = RawOf(ActiveSheet, _grid.ActiveAddress);
            _formulaBox.ReadOnly = ReadOnly;
        }
        finally { _syncing = false; }
    }

    private void OnNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Enter) return;
        var parts = _nameBox.Text.Split(':');
        if (SpreadsheetAddress.TryParse(parts[0].Trim(), out var c1, out var r1))
        {
            var c2 = c1;
            var r2 = r1;
            if (parts.Length > 1 && SpreadsheetAddress.TryParse(parts[1].Trim(), out var endColumn, out var endRow)) { c2 = endColumn; r2 = endRow; }
            _grid.Select(c1, r1, c2, r2);
        }

        _grid.Focus();
        e.Handled = e.SuppressKeyPress = true;
    }

    private void BuildTabs()
    {
        _sheetTabs.Items.Clear();
        for (var i = 0; i < _workbook.Worksheets.Count; i++)
        {
            var index = i;
            var tab = new ToolStripButton(_workbook.Worksheets[i].Name) { Checked = i == _active, DisplayStyle = ToolStripItemDisplayStyle.Text };
            tab.Click += (_, _) => ActiveSheetIndex = index;
            _sheetTabs.Items.Add(tab);
        }

        var add = new ToolStripButton("+") { ToolTipText = "Add sheet", DisplayStyle = ToolStripItemDisplayStyle.Text };
        add.Click += (_, _) => AddSheet();
        _sheetTabs.Items.Add(add);
        EnterpriseMenuRenderer.Apply(_sheetTabs);
    }

    private void LayoutFormulaBar()
    {
        var nameWidth = Math.Max(S(70), 70);
        _nameBox.SetBounds(S(4), S(4), nameWidth, S(22));
        _fx.SetBounds(S(8) + nameWidth, S(4), S(26), S(22));
        _formulaBox.SetBounds(S(40) + nameWidth, S(4), Math.Max(10, _formulaBar.Width - nameWidth - S(48)), S(22));
        _formulaBox.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        _formulaBar.Height = S(30);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        LayoutFormulaBar();
    }

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        if (_grid is not null) ApplyTheme();
    }

    private void ApplyTheme()
    {
        var c = Colors;
        _formulaBar.BackColor = c.Header;
        foreach (var box in new[] { _nameBox, _formulaBox })
        {
            box.BackColor = c.Surface;
            box.ForeColor = c.Text;
        }

        _fx.ForeColor = c.Muted;
        EnterpriseMenuRenderer.Apply(_sheetTabs);
        _grid.Invalidate();
    }

    /// <summary>The grid of cells with headers.</summary>
    private sealed class SheetGrid : EnterpriseScrollableControl
    {
        private readonly EnterpriseSpreadsheetViewControl _owner;
        private readonly TextBox _edit = new() { BorderStyle = BorderStyle.None, Visible = false };
        private readonly Dictionary<int, int> _widths = new();
        private int _anchorColumn;
        private int _anchorRow;
        private int _activeColumn;
        private int _activeRow;
        private bool _editing;
        private bool _dragging;
        private int[] _lefts = Array.Empty<int>();

        public SheetGrid(EnterpriseSpreadsheetViewControl owner)
        {
            _owner = owner;
            Controls.Add(_edit);
            _edit.KeyDown += OnEditKeyDown;
            _edit.LostFocus += (_, _) => { if (_editing) CommitEdit(move: false); };
            RebuildLefts();
        }

        public event EventHandler? ActiveCellChanged;

        public string ActiveAddress => SpreadsheetAddress.Format(_activeColumn, _activeRow);

        public string SelectedRangeText
        {
            get
            {
                var (c1, r1, c2, r2) = Range();
                return c1 == c2 && r1 == r2 ? SpreadsheetAddress.Format(c1, r1) : SpreadsheetAddress.Format(c1, r1) + ":" + SpreadsheetAddress.Format(c2, r2);
            }
        }

        private int HeaderWidth => S(48);
        private int HeaderHeight => S(26);
        private int RowHeight => S(26);
        private int DefaultWidth => S(92);
        protected override int LineHeight => RowHeight;

        private int WidthOf(int column) => _widths.TryGetValue(column, out var w) ? S(w) : DefaultWidth;

        private void RebuildLefts()
        {
            _lefts = new int[MaxColumns + 1];
            var x = HeaderWidth;
            for (var c = 0; c < MaxColumns; c++)
            {
                _lefts[c] = x;
                x += WidthOf(c);
            }

            _lefts[MaxColumns] = x;
        }

        protected override Size ContentSize => new(_lefts.Length > 0 ? _lefts[MaxColumns] : 0, HeaderHeight + MaxRows * RowHeight);

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            RebuildLefts();
            UpdateScrollBars();
        }

        public void ResetSelection()
        {
            _anchorColumn = _anchorRow = _activeColumn = _activeRow = 0;
            ScrollTo(0, 0);
            ActiveCellChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }

        private (int C1, int R1, int C2, int R2) Range() => (Math.Min(_anchorColumn, _activeColumn), Math.Min(_anchorRow, _activeRow), Math.Max(_anchorColumn, _activeColumn), Math.Max(_anchorRow, _activeRow));

        public void Select(int c1, int r1, int c2, int r2)
        {
            _anchorColumn = Clamp(c1, MaxColumns - 1);
            _anchorRow = Clamp(r1, MaxRows - 1);
            _activeColumn = Clamp(c2, MaxColumns - 1);
            _activeRow = Clamp(r2, MaxRows - 1);
            EnsureActiveVisible();
            ActiveCellChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }

        public void MoveActive(int dc, int dr, bool extend)
        {
            _activeColumn = Clamp(_activeColumn + dc, MaxColumns - 1);
            _activeRow = Clamp(_activeRow + dr, MaxRows - 1);
            if (!extend) { _anchorColumn = _activeColumn; _anchorRow = _activeRow; }
            EnsureActiveVisible();
            ActiveCellChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }

        private static int Clamp(int value, int max) => Math.Max(0, Math.Min(max, value));

        private Rectangle CellContentRect(int column, int row) => new(_lefts[column], HeaderHeight + row * RowHeight, WidthOf(column), RowHeight);

        private void EnsureActiveVisible()
        {
            var cell = CellContentRect(_activeColumn, _activeRow);
            var view = ViewPort;
            // The fixed headers hide the first part of the content, so keep the cell clear of them.
            var left = cell.Left - HeaderWidth;
            var top = cell.Top - HeaderHeight;
            var right = cell.Right - view.Width;
            var bottom = cell.Bottom - view.Height;
            var x = ScrollX;
            var y = ScrollY;
            if (left < x) x = left;
            else if (right > x) x = right;
            if (top < y) y = top;
            else if (bottom > y) y = bottom;
            ScrollTo(Math.Max(0, x), Math.Max(0, y));
        }

        private int ColumnAt(int contentX)
        {
            if (contentX < _lefts[0]) return -1;
            var index = Array.BinarySearch(_lefts, contentX);
            if (index < 0) index = ~index - 1;
            return Math.Min(index, MaxColumns - 1);
        }

        private int RowAt(int contentY) => contentY < HeaderHeight ? -1 : Math.Min(MaxRows - 1, (contentY - HeaderHeight) / RowHeight);

        private Point ToContent(Point p) => new(p.X - ViewPort.X + ScrollX, p.Y - ViewPort.Y + ScrollY);

        // ---- editing ----

        public void BeginEdit(string? initial)
        {
            if (_owner.ReadOnly || _editing) return;
            var rect = CellScreenRect(_activeColumn, _activeRow);
            if (rect.Width <= 0) return;
            _editing = true;
            _edit.BackColor = Colors.Surface;
            _edit.ForeColor = Colors.Text;
            _edit.Font = Font;
            _edit.Bounds = new Rectangle(rect.X + S(4), rect.Y + (rect.Height - _edit.PreferredHeight) / 2, Math.Max(10, rect.Width - S(6)), _edit.PreferredHeight);
            _edit.Text = initial ?? _owner.RawOf(_owner.ActiveSheet, ActiveAddress);
            _edit.Visible = true;
            _edit.Focus();
            _edit.SelectionStart = initial is null ? _edit.TextLength : _edit.TextLength;
            Invalidate();
        }

        private void CommitEdit(bool move, int dc = 0, int dr = 1)
        {
            if (!_editing) return;
            _editing = false;
            var text = _edit.Text;
            _edit.Visible = false;
            _owner.Apply(new[] { (ActiveAddress, text) }, record: true);
            if (move) MoveActive(dc, dr, extend: false);
            Focus();
        }

        private void CancelEdit()
        {
            if (!_editing) return;
            _editing = false;
            _edit.Visible = false;
            Focus();
            Invalidate();
        }

        private void OnEditKeyDown(object? sender, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Enter: CommitEdit(move: true, 0, e.Shift ? -1 : 1); break;
                case Keys.Tab: CommitEdit(move: true, e.Shift ? -1 : 1, 0); break;
                case Keys.Escape: CancelEdit(); break;
                default: return;
            }

            e.Handled = e.SuppressKeyPress = true;
        }

        private Rectangle CellScreenRect(int column, int row)
        {
            var content = CellContentRect(column, row);
            var view = ViewPort;
            return new Rectangle(view.X + content.X - ScrollX, view.Y + content.Y - ScrollY, content.Width, content.Height);
        }

        protected override void OnScrolled()
        {
            if (_editing) CommitEdit(move: false);
            base.OnScrolled();
        }

        // ---- input ----

        protected override bool IsInputKey(Keys keyData) =>
            (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Tab or Keys.Enter or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown or Keys.Delete or Keys.F2 || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var extend = e.Shift;
            switch (e.KeyCode)
            {
                case Keys.Up: MoveActive(0, -1, extend); break;
                case Keys.Down: MoveActive(0, 1, extend); break;
                case Keys.Left: MoveActive(-1, 0, extend); break;
                case Keys.Right: MoveActive(1, 0, extend); break;
                case Keys.Tab: MoveActive(e.Shift ? -1 : 1, 0, false); break;
                case Keys.Enter: MoveActive(0, e.Shift ? -1 : 1, false); break;
                case Keys.PageDown: MoveActive(0, Math.Max(1, ViewPort.Height / RowHeight - 1), extend); break;
                case Keys.PageUp: MoveActive(0, -Math.Max(1, ViewPort.Height / RowHeight - 1), extend); break;
                case Keys.Home when e.Control: Select(0, 0, 0, 0); break;
                case Keys.Home: MoveActive(-_activeColumn, 0, extend); break;
                case Keys.End when !e.Control: MoveActive(MaxColumns, 0, extend); break;
                case Keys.F2: BeginEdit(null); break;
                case Keys.Delete or Keys.Back: ClearSelection(); break;
                case Keys.A when e.Control: Select(0, 0, MaxColumns - 1, MaxRows - 1); break;
                case Keys.C when e.Control: CopySelection(cut: false); break;
                case Keys.X when e.Control: CopySelection(cut: true); break;
                case Keys.V when e.Control: PasteSelection(); break;
                case Keys.Z when e.Control: _owner.Undo(); break;
                case Keys.Y when e.Control: _owner.Redo(); break;
                default: return;
            }

            e.Handled = true;
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (_editing || char.IsControl(e.KeyChar) || Control.ModifierKeys.HasFlag(Keys.Control)) return;
            BeginEdit(e.KeyChar.ToString());
            e.Handled = true;
        }

        private void ClearSelection()
        {
            var (c1, r1, c2, r2) = Range();
            var changes = new List<(string, string)>();
            for (var r = r1; r <= r2; r++)
                for (var c = c1; c <= c2; c++) changes.Add((SpreadsheetAddress.Format(c, r), string.Empty));
            _owner.Apply(changes, record: true);
        }

        private void CopySelection(bool cut)
        {
            var (c1, r1, c2, r2) = Range();
            var lines = new List<string>();
            for (var r = r1; r <= r2; r++)
                lines.Add(string.Join("\t", Enumerable.Range(c1, c2 - c1 + 1).Select(c => _owner.RawOf(_owner.ActiveSheet, SpreadsheetAddress.Format(c, r)))));
            try { Clipboard.SetText(string.Join(Environment.NewLine, lines)); }
            catch (System.Runtime.InteropServices.ExternalException) { return; }
            if (cut) ClearSelection();
        }

        private void PasteSelection()
        {
            string text;
            try { text = Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty; }
            catch (System.Runtime.InteropServices.ExternalException) { return; }
            if (text.Length == 0) return;
            var changes = new List<(string, string)>();
            var rows = text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n').Split('\n');
            for (var r = 0; r < rows.Length; r++)
            {
                var cells = rows[r].Split('\t');
                for (var c = 0; c < cells.Length; c++)
                {
                    if (_activeColumn + c >= MaxColumns || _activeRow + r >= MaxRows) continue;
                    changes.Add((SpreadsheetAddress.Format(_activeColumn + c, _activeRow + r), cells[c]));
                }
            }

            _owner.Apply(changes, record: true);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            if (_editing) CommitEdit(move: false);
            var content = ToContent(e.Location);
            var column = ColumnAt(content.X);
            var row = RowAt(content.Y);
            if (column < 0 && row >= 0) Select(0, row, MaxColumns - 1, row);
            else if (row < 0 && column >= 0) Select(column, 0, column, MaxRows - 1);
            else if (column >= 0 && row >= 0)
            {
                if (ModifierKeys.HasFlag(Keys.Shift)) Select(_anchorColumn, _anchorRow, column, row);
                else Select(column, row, column, row);
                _dragging = true;
                Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;
            var content = ToContent(e.Location);
            var column = ColumnAt(content.X);
            var row = RowAt(content.Y);
            if (column < 0 || row < 0 || (column == _activeColumn && row == _activeRow)) return;
            _activeColumn = column;
            _activeRow = row;
            Invalidate();
            ActiveCellChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
            Capture = false;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            var content = ToContent(e.Location);
            if (ColumnAt(content.X) >= 0 && RowAt(content.Y) >= 0) BeginEdit(null);
        }

        // ---- painting ----

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Chrome.Prepare(g);
            var c = Colors;
            g.Clear(c.Surface);
            var view = ViewPort;
            var sheet = _owner.ActiveSheet;
            var state = g.Save();
            g.SetClip(view);
            var firstColumn = Math.Max(0, ColumnAt(ScrollX + HeaderWidth));
            var firstRow = Math.Max(0, RowAt(ScrollY + HeaderHeight));
            var lastRow = Math.Min(MaxRows - 1, firstRow + view.Height / RowHeight + 2);
            using var grid = new Pen(c.HighContrast ? c.Border : Chrome.Blend(c.Surface, c.Border, 0.6));
            var (c1, r1, c2, r2) = Range();
            var alignRight = TextFormatFlags.Right;
            for (var column = firstColumn; column < MaxColumns; column++)
            {
                var left = view.X + _lefts[column] - ScrollX;
                if (left > view.Right) break;
                for (var row = firstRow; row <= lastRow; row++)
                {
                    var rect = new Rectangle(left, view.Y + HeaderHeight + row * RowHeight - ScrollY, WidthOf(column), RowHeight);
                    var selected = column >= c1 && column <= c2 && row >= r1 && row <= r2;
                    if (selected) Chrome.FillItem(g, rect, Chrome.Blend(c.Surface, c.Primary, 0.14), c.HighContrast);
                    g.DrawRectangle(grid, rect.X, rect.Y, rect.Width, rect.Height);
                    var address = SpreadsheetAddress.Format(column, row);
                    if (!sheet.Cells.ContainsKey(address)) continue;
                    var text = _owner.DisplayOf(sheet, address);
                    if (text.Length == 0) continue;
                    var error = _owner.IsError(sheet, address);
                    var number = _owner.IsNumeric(sheet, address);
                    var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | (number ? alignRight : TextFormatFlags.Left);
                    TextRenderer.DrawText(g, text, Font, Rectangle.Inflate(rect, -S(6), 0), error ? c.Danger : c.Text, flags);
                }
            }

            var active = new Rectangle(view.X + _lefts[_activeColumn] - ScrollX, view.Y + HeaderHeight + _activeRow * RowHeight - ScrollY, WidthOf(_activeColumn), RowHeight);
            using (var ring = new Pen(c.Primary, Math.Max(2f, S(2)))) g.DrawRectangle(ring, active.X, active.Y, active.Width - 1, active.Height - 1);
            if (c1 != c2 || r1 != r2)
            {
                var from = new Point(view.X + _lefts[c1] - ScrollX, view.Y + HeaderHeight + r1 * RowHeight - ScrollY);
                var to = new Point(view.X + _lefts[c2] + WidthOf(c2) - ScrollX, view.Y + HeaderHeight + (r2 + 1) * RowHeight - ScrollY);
                using var outline = new Pen(c.Primary, 1f);
                g.DrawRectangle(outline, from.X, from.Y, to.X - from.X - 1, to.Y - from.Y - 1);
            }

            g.Restore(state);
            PaintHeaders(g, view, c, firstColumn, firstRow, lastRow, c1, c2, r1, r2);
            using var frame = new Pen(c.Border);
            g.DrawRectangle(frame, 0, 0, Width - 1, Height - 1);
        }

        private void PaintHeaders(Graphics g, Rectangle view, ControlColors c, int firstColumn, int firstRow, int lastRow, int c1, int c2, int r1, int r2)
        {
            var bar = new Rectangle(view.X, view.Y, view.Width, HeaderHeight);
            Chrome.FillHeader(g, bar, c.Header, c);
            var side = new Rectangle(view.X, view.Y + HeaderHeight, HeaderWidth, view.Height - HeaderHeight);
            Chrome.FillHeader(g, side, c.Header, c);
            using var line = new Pen(c.Border);
            g.DrawLine(line, view.X, bar.Bottom - 1, view.Right, bar.Bottom - 1);
            g.DrawLine(line, side.Right - 1, view.Y, side.Right - 1, view.Bottom);

            var state = g.Save();
            g.SetClip(new Rectangle(view.X + HeaderWidth, view.Y, Math.Max(0, view.Width - HeaderWidth), HeaderHeight));
            for (var column = firstColumn; column < MaxColumns; column++)
            {
                var left = view.X + _lefts[column] - ScrollX;
                if (left > view.Right) break;
                var rect = new Rectangle(left, view.Y, WidthOf(column), HeaderHeight);
                var inRange = column >= c1 && column <= c2;
                if (inRange) Chrome.FillItem(g, rect, c.SelectionBack, c.HighContrast);
                g.DrawLine(line, rect.Right - 1, rect.Y, rect.Right - 1, rect.Bottom);
                TextRenderer.DrawText(g, SpreadsheetAddress.ColumnName(column), inRange ? BoldFont : Font, rect, inRange ? c.SelectionText : c.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            g.Restore(state);
            state = g.Save();
            g.SetClip(new Rectangle(view.X, view.Y + HeaderHeight, HeaderWidth, Math.Max(0, view.Height - HeaderHeight)));
            for (var row = firstRow; row <= lastRow; row++)
            {
                var rect = new Rectangle(view.X, view.Y + HeaderHeight + row * RowHeight - ScrollY, HeaderWidth, RowHeight);
                var inRange = row >= r1 && row <= r2;
                if (inRange) Chrome.FillItem(g, rect, c.SelectionBack, c.HighContrast);
                g.DrawLine(line, rect.X, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
                TextRenderer.DrawText(g, (row + 1).ToString(CultureInfo.InvariantCulture), inRange ? BoldFont : Font, rect, inRange ? c.SelectionText : c.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            g.Restore(state);
        }
    }
}
