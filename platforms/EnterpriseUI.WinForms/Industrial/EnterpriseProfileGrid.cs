using System.ComponentModel;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

/// <summary>Settings of one cell of an <see cref="EnterpriseProfileGridControl"/>: a profile across the load and the behaviour at its leading and trailing edge.</summary>
public sealed class ProfileGridCell
{
    public ProfileGridCell()
    {
        Center = new ProfileCurve("Profile") { MinX = 0, MaxX = 100, MinY = 0, MaxY = 100, MinPoints = 2, MaxPoints = 8, MinSpacing = 2, SnapX = 1, SnapY = 1 };
        ResetCenter();
    }

    /// <summary>Points of the profile: position along the load (percent) and value (percent).</summary>
    public ProfileCurve Center { get; }

    public double LeadingEdgeArea { get; set; } = 10;
    public double TrailingEdgeArea { get; set; } = 10;
    public double LeadingEdgeOutput { get; set; }
    public double TrailingEdgeOutput { get; set; }

    /// <summary>The control system derives the profile; the points are not edited by hand.</summary>
    public bool AutoMode { get; set; }

    public void ResetCenter() => Center.SetPoints(new[] { new ProfilePoint(0, 0), new ProfilePoint(20, 100), new ProfilePoint(80, 100), new ProfilePoint(100, 0) });

    public void CopyFrom(ProfileGridCell other)
    {
        Center.SetPoints(other.Center.Points);
        LeadingEdgeArea = other.LeadingEdgeArea;
        TrailingEdgeArea = other.TrailingEdgeArea;
        LeadingEdgeOutput = other.LeadingEdgeOutput;
        TrailingEdgeOutput = other.TrailingEdgeOutput;
        AutoMode = other.AutoMode;
    }
}

public sealed class ProfileGridCellEventArgs : EventArgs
{
    public ProfileGridCellEventArgs(int row, int column, ProfileGridCell cell)
    {
        Row = row;
        Column = column;
        Cell = cell;
    }

    public int Row { get; }
    public int Column { get; }
    public ProfileGridCell Cell { get; }
}

/// <summary>
/// A matrix of profiles: columns are length categories, rows are width categories, each cell holds a small profile with edge settings.
/// Clicking a cell (or Enter or Space) opens an editor panel for its points, edge areas, edge output and automatic mode.
/// Holding a cell for 1.5 seconds starts copy mode: the source stays bright, the other cells dim, and clicking a dimmed cell copies the source into it.
/// </summary>
[DefaultEvent("CellChanged")]
public class EnterpriseProfileGridControl : EnterpriseControlBase
{
    private readonly System.Windows.Forms.Timer _hold = new() { Interval = 1500 };
    private readonly Panel _editorPanel = new() { Visible = false };
    private readonly EnterpriseProfileEditorControl _editor = new() { Dock = DockStyle.Top, Height = 190 };
    private readonly EnterpriseButtonControl _add = new() { Text = "+ Point", Width = 80, Height = 28 };
    private readonly EnterpriseButtonControl _remove = new() { Text = "− Point", Width = 80, Height = 28, Variant = EnterpriseButtonVariant.Outline };
    private readonly EnterpriseButtonControl _done = new() { Text = "Done", Width = 70, Height = 28, Variant = EnterpriseButtonVariant.Secondary };
    private readonly EnterpriseToggleButtonControl _auto = new() { Text = "Auto", Width = 70, Height = 28 };
    private readonly EnterpriseValueBoxControl _leadArea = new() { Caption = "Lead area", CaptionWidth = 80, Unit = "%", Width = 180 };
    private readonly EnterpriseValueBoxControl _trailArea = new() { Caption = "Trail area", CaptionWidth = 80, Unit = "%", Width = 180 };
    private readonly EnterpriseValueBoxControl _leadFire = new() { Caption = "Lead output", CaptionWidth = 80, Unit = "%", Width = 180 };
    private readonly EnterpriseValueBoxControl _trailFire = new() { Caption = "Trail output", CaptionWidth = 80, Unit = "%", Width = 180 };
    private ProfileGridCell[,] _cells = new ProfileGridCell[0, 0];
    private string[] _columns = Array.Empty<string>();
    private string[] _rows = Array.Empty<string>();
    private (int row, int column) _cursor = (0, 0);
    private (int row, int column)? _editing;
    private (int row, int column)? _copySource;
    private (int row, int column)? _pressed;
    private bool _holdFired;
    private bool _syncing;

    public EnterpriseProfileGridControl()
    {
        Size = new Size(820, 420);
        AccessibleRole = AccessibleRole.Table;
        _hold.Tick += (_, _) =>
        {
            _hold.Stop();
            if (_pressed is { } p && _editing == null)
            {
                _holdFired = true;
                ToggleCopyMode(p);
            }
        };
        _editor.Profiles.XAxis.Title = "Position";
        _editor.Profiles.XAxis.LabelStep = 20;
        _editor.Profiles.XAxis.MinorStep = 10;
        _editor.Profiles.YAxis.Title = "Level";
        _editor.Profiles.YAxis.LabelStep = 25;
        _editor.Profiles.YAxis.MinorStep = 5;
        _editor.CurveEdited += (_, _) =>
        {
            if (_editing is { } p) RaiseCellChanged(p.row, p.column);
        };
        _editor.SelectedPointChanged += (_, _) => UpdateEditorButtons();
        _add.Click += (_, _) => { _editor.AddPoint(); UpdateEditorButtons(); };
        _remove.Click += (_, _) => { _editor.RemoveSelectedPoint(); UpdateEditorButtons(); };
        _done.Click += (_, _) => EndEdit();
        _auto.CheckedChanged += (_, _) =>
        {
            if (_syncing || _editing is not { } p) return;
            _cells[p.row, p.column].AutoMode = _auto.Checked;
            _editor.Editable = !_auto.Checked;
            UpdateEditorButtons();
            RaiseCellChanged(p.row, p.column);
        };
        foreach (var box in new[] { _leadArea, _trailArea, _leadFire, _trailFire })
        {
            box.Mode = ValueBoxMode.Numeric;
            box.Minimum = 0;
            box.Maximum = 100;
            box.ValueChanged += (_, _) => PullEdgeValues();
        }

        _editorPanel.Controls.Add(_editor);
        foreach (var c in new Control[] { _auto, _add, _remove, _done, _leadArea, _trailArea, _leadFire, _trailFire }) _editorPanel.Controls.Add(c);
        Controls.Add(_editorPanel);
        _editorPanel.Resize += (_, _) => LayoutEditor();
        Init(new[] { "≤ 1000 mm", "1000–2000 mm", "2000–3000 mm", "> 3000 mm" }, new[] { "≤ 1000 mm", "1000–1600 mm", "> 1600 mm" });
    }

    /// <summary>Column headings (length categories).</summary>
    [Browsable(false)]
    public IReadOnlyList<string> ColumnLabels => _columns;

    /// <summary>Row headings (width categories).</summary>
    [Browsable(false)]
    public IReadOnlyList<string> RowLabels => _rows;

    public int RowCount => _cells.GetLength(0);
    public int ColumnCount => _cells.GetLength(1);

    [Browsable(false)]
    public bool IsEditing => _editing != null;

    [Browsable(false)]
    public bool IsCopyMode => _copySource != null;

    public ProfileGridCell this[int row, int column] => _cells[row, column];

    public event EventHandler<ProfileGridCellEventArgs>? CellChanged;

    /// <summary>The editor panel was opened or closed; use it to enable or disable surrounding commands.</summary>
    public event EventHandler<bool>? EditingChanged;

    public event EventHandler<bool>? CopyModeChanged;
    public event EventHandler<ProfileGridCellEventArgs>? CellCopied;

    /// <summary>Builds the matrix with default profiles: points (0,0), (20,100), (80,100), (100,0) and edge areas of 10.</summary>
    public void Init(IEnumerable<string> columnLabels, IEnumerable<string> rowLabels)
    {
        EndEdit();
        _columns = columnLabels.ToArray();
        _rows = rowLabels.ToArray();
        _cells = new ProfileGridCell[Math.Max(1, _rows.Length), Math.Max(1, _columns.Length)];
        CreateDefaults();
        _cursor = (0, 0);
        Invalidate();
    }

    /// <summary>Resets every cell to the default profile.</summary>
    public void CreateDefaults()
    {
        for (var r = 0; r < RowCount; r++)
            for (var c = 0; c < ColumnCount; c++)
                _cells[r, c] = new ProfileGridCell();
        Invalidate();
    }

    public void BeginEdit(int row, int column)
    {
        if (row < 0 || column < 0 || row >= RowCount || column >= ColumnCount) return;
        _copySource = null;
        _editing = (row, column);
        _cursor = (row, column);
        var cell = _cells[row, column];
        _editor.Profiles.Clear();
        _editor.Profiles.Add(cell.Center);
        _editor.Title = $"{RowLabelOf(row)}  ×  {ColumnLabelOf(column)}";
        _editor.Editable = !cell.AutoMode;
        _syncing = true;
        _auto.Checked = cell.AutoMode;
        _leadArea.Value = cell.LeadingEdgeArea;
        _trailArea.Value = cell.TrailingEdgeArea;
        _leadFire.Value = cell.LeadingEdgeOutput;
        _trailFire.Value = cell.TrailingEdgeOutput;
        _syncing = false;
        _editorPanel.Visible = true;
        LayoutEditor();
        UpdateEditorButtons();
        _editor.Focus();
        Invalidate();
        EditingChanged?.Invoke(this, true);
    }

    public void EndEdit()
    {
        if (_editing == null) return;
        _editing = null;
        _editorPanel.Visible = false;
        Invalidate();
        Focus();
        EditingChanged?.Invoke(this, false);
    }

    private void ToggleCopyMode((int row, int column) source)
    {
        if (_copySource is { } current && current == source) _copySource = null;
        else _copySource = source;
        Invalidate();
        CopyModeChanged?.Invoke(this, _copySource != null);
    }

    private string RowLabelOf(int r) => r < _rows.Length ? _rows[r] : (r + 1).ToString(CultureInfo.InvariantCulture);
    private string ColumnLabelOf(int c) => c < _columns.Length ? _columns[c] : (c + 1).ToString(CultureInfo.InvariantCulture);

    private void PullEdgeValues()
    {
        if (_syncing || _editing is not { } p) return;
        var cell = _cells[p.row, p.column];
        cell.LeadingEdgeArea = _leadArea.Value;
        cell.TrailingEdgeArea = _trailArea.Value;
        cell.LeadingEdgeOutput = _leadFire.Value;
        cell.TrailingEdgeOutput = _trailFire.Value;
        RaiseCellChanged(p.row, p.column);
    }

    private void RaiseCellChanged(int row, int column)
    {
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        CellChanged?.Invoke(this, new ProfileGridCellEventArgs(row, column, _cells[row, column]));
    }

    private void UpdateEditorButtons()
    {
        var curve = _editor.ActiveCurve;
        var auto = _auto.Checked;
        _add.Enabled = !auto && curve is { CanAdd: true };
        _remove.Enabled = !auto && curve is { CanRemove: true } && _editor.SelectedPoint >= 0;
        foreach (var box in new[] { _leadArea, _trailArea, _leadFire, _trailFire }) box.Enabled = !auto;
    }

    // ---- layout ------------------------------------------------------------------------------

    private Rectangle MatrixArea => _editorPanel.Visible ? new Rectangle(0, 0, Math.Max(S(220), Width * 11 / 20), Height) : new Rectangle(0, 0, Width, Height);

    private (int headerW, int headerH, int cw, int ch) Metrics()
    {
        var area = MatrixArea;
        var headerW = Math.Min(S(110), (_rows.Length == 0 ? 0 : _rows.Max(s => Chrome.MeasureText(s, Font))) + S(14));
        var headerH = Font.Height + S(10);
        var cw = Math.Max(S(40), (area.Width - headerW - S(4)) / Math.Max(1, ColumnCount));
        var ch = Math.Max(S(34), (area.Height - headerH - S(4)) / Math.Max(1, RowCount));
        return (headerW, headerH, cw, ch);
    }

    private Rectangle CellRect(int row, int column)
    {
        var m = Metrics();
        return new Rectangle(S(2) + m.headerW + column * m.cw, S(2) + m.headerH + row * m.ch, m.cw, m.ch);
    }

    private (int row, int column)? CellAt(Point p)
    {
        for (var r = 0; r < RowCount; r++)
            for (var c = 0; c < ColumnCount; c++)
                if (CellRect(r, c).Contains(p)) return (r, c);
        return null;
    }

    private void LayoutEditor()
    {
        var area = MatrixArea;
        _editorPanel.SetBounds(area.Right + S(6), 0, Math.Max(10, Width - area.Right - S(6)), Height);
        var w = _editorPanel.ClientSize.Width;
        _editor.Height = Math.Max(S(120), _editorPanel.ClientSize.Height - S(190));
        var y = _editor.Bottom + S(8);
        _leadArea.SetBounds(0, y, Math.Max(S(120), w / 2 - S(4)), S(30));
        _trailArea.SetBounds(w / 2, y, Math.Max(S(120), w / 2 - S(4)), S(30));
        _leadFire.SetBounds(0, y + S(36), Math.Max(S(120), w / 2 - S(4)), S(30));
        _trailFire.SetBounds(w / 2, y + S(36), Math.Max(S(120), w / 2 - S(4)), S(30));
        var by = y + S(76);
        _auto.SetBounds(0, by, S(74), S(30));
        _add.SetBounds(S(80), by, S(84), S(30));
        _remove.SetBounds(S(170), by, S(84), S(30));
        _done.SetBounds(Math.Max(S(260), w - S(76)), by, S(74), S(30));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_editorPanel != null) LayoutEditor();
    }

    // ---- mouse and keyboard ----------------------------------------------------------------

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        var cell = CellAt(e.Location);
        _pressed = cell;
        _holdFired = false;
        if (cell == null) return;
        _cursor = cell.Value;
        if (_copySource == null && _editing == null) _hold.Start();
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _hold.Stop();
        var cell = CellAt(e.Location);
        var pressed = _pressed;
        _pressed = null;
        if (cell == null || pressed != cell || _holdFired) return;
        if (_copySource is { } source)
        {
            if (cell.Value == source) { _copySource = null; CopyModeChanged?.Invoke(this, false); }
            else
            {
                _cells[cell.Value.row, cell.Value.column].CopyFrom(_cells[source.row, source.column]);
                RaiseCellChanged(cell.Value.row, cell.Value.column);
                CellCopied?.Invoke(this, new ProfileGridCellEventArgs(cell.Value.row, cell.Value.column, _cells[cell.Value.row, cell.Value.column]));
            }

            Invalidate();
            return;
        }

        BeginEdit(cell.Value.row, cell.Value.column);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Escape or Keys.Space:
                return true;
        }

        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var rtl = RightToLeft == RightToLeft.Yes;
        switch (e.KeyCode)
        {
            case Keys.Left: Move(0, rtl ? 1 : -1); break;
            case Keys.Right: Move(0, rtl ? -1 : 1); break;
            case Keys.Up: Move(-1, 0); break;
            case Keys.Down: Move(1, 0); break;
            case Keys.Enter or Keys.Space:
                if (_copySource is { } source && source != _cursor)
                {
                    _cells[_cursor.row, _cursor.column].CopyFrom(_cells[source.row, source.column]);
                    RaiseCellChanged(_cursor.row, _cursor.column);
                    CellCopied?.Invoke(this, new ProfileGridCellEventArgs(_cursor.row, _cursor.column, _cells[_cursor.row, _cursor.column]));
                }
                else if (e.Control && e.KeyCode == Keys.Space) ToggleCopyMode(_cursor);
                else if (_copySource == null) BeginEdit(_cursor.row, _cursor.column);
                break;
            case Keys.Escape:
                if (_copySource != null) { _copySource = null; CopyModeChanged?.Invoke(this, false); }
                else EndEdit();
                break;
            default:
                return;
        }

        e.Handled = true;
        Invalidate();
    }

    private void Move(int dr, int dc) => _cursor = (Math.Clamp(_cursor.row + dr, 0, RowCount - 1), Math.Clamp(_cursor.column + dc, 0, ColumnCount - 1));

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => $"{RowCount} width categories, {ColumnCount} length categories{(IsCopyMode ? ", copy mode" : string.Empty)}", name: () => "Profile matrix");

    // ---- painting ----------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var surface = Parent?.BackColor ?? c.Surface;
        g.Clear(surface);
        var m = Metrics();
        for (var col = 0; col < ColumnCount; col++)
            Chrome.DrawText(g, ColumnLabelOf(col), BoldFont, new Rectangle(CellRect(0, col).X, S(2), m.cw, m.headerH), c.Muted, ContentAlignment.MiddleCenter, back: surface);
        for (var row = 0; row < RowCount; row++)
            Chrome.DrawText(g, RowLabelOf(row), BoldFont, new Rectangle(S(2), CellRect(row, 0).Y, m.headerW - S(6), m.ch), c.Muted, ContentAlignment.MiddleRight, back: surface);

        for (var row = 0; row < RowCount; row++)
        {
            for (var col = 0; col < ColumnCount; col++)
            {
                var cell = _cells[row, col];
                var r = Rectangle.Inflate(CellRect(row, col), -S(2), -S(2));
                var isSource = _copySource is { } s && s == (row, col);
                var dim = _copySource != null && !isSource;
                var isEdit = _editing is { } ed && ed == (row, col);
                var back = Chrome.Blend(c.Surface, c.Alt, 0.7);
                Chrome.FillRounded(g, r, back, Chrome.Radius);
                DrawMini(g, r, cell, c, dim);
                var border = isEdit || isSource ? c.Primary : Chrome.Blend(c.Border, c.Surface, dim ? 0.5 : 0);
                Chrome.DrawRoundedBorder(g, r, border, Chrome.Radius, isEdit || isSource ? Math.Max(2f, S(2)) : 1f);
                if (cell.AutoMode) Chrome.DrawText(g, "A", Font, new Rectangle(r.Right - S(16), r.Y + S(2), S(14), S(16)), c.Primary, ContentAlignment.MiddleCenter, back: back);
                if (Focused && _cursor == (row, col) && !isEdit) Chrome.DrawFocusRing(g, r, c, Chrome.Radius);
            }
        }

        if (_copySource != null) Chrome.DrawText(g, "Copy mode: click a cell to paste, click the source or press Esc to stop", Font, new Rectangle(S(4), Height - Font.Height - S(4), MatrixArea.Width - S(8), Font.Height), c.Primary, back: surface);
    }

    private void DrawMini(Graphics g, Rectangle r, ProfileGridCell cell, ControlColors c, bool dim)
    {
        var plot = Rectangle.Inflate(r, -S(5), -S(5));
        if (plot.Width < 6 || plot.Height < 6) return;
        var pts = cell.Center.Points.Select(p => new PointF(plot.X + (float)(p.X / 100.0 * plot.Width), plot.Bottom - (float)(p.Y / 100.0 * plot.Height))).ToArray();
        if (pts.Length < 2) return;
        var color = dim ? Chrome.Blend(c.Primary, c.Surface, 0.7) : c.Primary;
        var poly = pts.Concat(new[] { new PointF(pts[^1].X, plot.Bottom), new PointF(pts[0].X, plot.Bottom) }).ToArray();
        using (var fill = new SolidBrush(Color.FromArgb(dim ? 25 : 55, color))) g.FillPolygon(fill, poly);
        using var pen = new Pen(color, Math.Max(1.5f, S(2)));
        g.DrawLines(pen, pts);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _hold.Dispose();
        base.Dispose(disposing);
    }
}
