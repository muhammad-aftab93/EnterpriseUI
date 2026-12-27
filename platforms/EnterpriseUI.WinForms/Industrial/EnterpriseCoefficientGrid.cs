using System.ComponentModel;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

public sealed class MatrixCellEventArgs : EventArgs
{
    public MatrixCellEventArgs(int row, int column, int value)
    {
        Row = row;
        Column = column;
        Value = value;
    }

    public int Row { get; }
    public int Column { get; }
    public int Value { get; }
}

/// <summary>
/// Editable matrix of integer coefficients (output, temperature offset, control or zone-pattern patterns): heat-coloured cells with optional values,
/// row and column edge labels, fixed cells, rubber-band, Shift and Ctrl selection, keyboard navigation and a set bar that writes one value into all selected cells.
/// Typing a digit anywhere in the control jumps to the set bar; Enter applies it.
/// </summary>
[DefaultEvent("ValueChanged")]
public class EnterpriseCoefficientGridControl : EnterpriseControlBase
{
    private CoefficientGridModel _model;
    private readonly EnterpriseValueBoxControl _setBox = new() { Mode = ValueBoxMode.Numeric, SelectAllOnFocus = true, Caption = "Value", CaptionWidth = 48 };
    private readonly EnterpriseButtonControl _setButton = new() { Text = "Set", Size = new Size(64, 28), TabStop = true };
    private readonly EnterpriseToggleButtonControl _invertButton = new() { Text = "Invert", Size = new Size(76, 28), TabStop = true };
    private bool _showSetBar = true;
    private bool _showValues = true;
    private int _cellSize;
    private Color _lowColor = Color.Empty;
    private Color _highColor = Color.Empty;
    private bool _showInvert;
    private MatrixCell _cursor = new(0, 0);
    private MatrixCell _anchor = new(0, 0);
    private bool _selecting;
    private bool _additive;

    public EnterpriseCoefficientGridControl() : this(new CoefficientGridModel(6, 8))
    {
    }

    public EnterpriseCoefficientGridControl(CoefficientGridModel model)
    {
        _model = model;
        Size = new Size(460, 320);
        AccessibleRole = AccessibleRole.Table;
        Hook(_model);
        _setBox.Maximum = model.MaxValue;
        _setBox.Minimum = model.MinValue;
        _setBox.EnterPressed += (_, _) => ApplySetValue();
        _setButton.Click += (_, _) => ApplySetValue();
        _invertButton.CheckedChanged += (_, _) =>
        {
            _model.Inverted = _invertButton.Checked;
            Invalidate();
            InvertChanged?.Invoke(this, EventArgs.Empty);
        };
        Controls.Add(_setBox);
        Controls.Add(_setButton);
        Controls.Add(_invertButton);
        UpdateSetBar();
    }

    /// <summary>The values, selection and edge labels; replace it to show another matrix.</summary>
    [Browsable(false)]
    public CoefficientGridModel Model
    {
        get => _model;
        set
        {
            if (ReferenceEquals(_model, value) || value == null) return;
            Unhook(_model);
            _model = value;
            Hook(_model);
            _setBox.Minimum = value.MinValue;
            _setBox.Maximum = value.MaxValue;
            _cursor = _anchor = new MatrixCell(0, 0);
            _invertButton.Checked = value.Inverted;
            Invalidate();
        }
    }

    private void Hook(CoefficientGridModel m)
    {
        m.Changed += OnModelChanged;
        m.SelectionChanged += OnSelectionChanged;
    }

    private void Unhook(CoefficientGridModel m)
    {
        m.Changed -= OnModelChanged;
        m.SelectionChanged -= OnSelectionChanged;
    }

    private void OnModelChanged(object? sender, EventArgs e) => Invalidate();

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Shows the bar with the value box and the Set button below the cells.</summary>
    [DefaultValue(true)]
    public bool ShowSetBar
    {
        get => _showSetBar;
        set { _showSetBar = value; UpdateSetBar(); Invalidate(); }
    }

    /// <summary>Shows an Invert toggle in the set bar that flips <see cref="CoefficientGridModel.Inverted"/>.</summary>
    [DefaultValue(false)]
    public bool ShowInvertToggle
    {
        get => _showInvert;
        set { _showInvert = value; UpdateSetBar(); }
    }

    [DefaultValue(true)]
    public bool ShowValues
    {
        get => _showValues;
        set { _showValues = value; Invalidate(); }
    }

    /// <summary>Cell edge length in logical pixels; 0 fits the cells to the control.</summary>
    [DefaultValue(0)]
    public int CellSize
    {
        get => _cellSize;
        set { _cellSize = Math.Clamp(value, 0, 200); Invalidate(); }
    }

    /// <summary>Colour of the lowest value; empty uses a faint tint of the surface.</summary>
    public Color LowColor
    {
        get => _lowColor;
        set { _lowColor = value; Invalidate(); }
    }

    /// <summary>Colour of the highest value; empty uses the accent colour of the theme.</summary>
    public Color HighColor
    {
        get => _highColor;
        set { _highColor = value; Invalidate(); }
    }

    private bool ShouldSerializeLowColor() => !_lowColor.IsEmpty;
    private void ResetLowColor() => LowColor = Color.Empty;
    private bool ShouldSerializeHighColor() => !_highColor.IsEmpty;
    private void ResetHighColor() => HighColor = Color.Empty;

    [Browsable(false)]
    public EnterpriseValueBoxControl SetValueBox => _setBox;

    public event EventHandler<MatrixCellEventArgs>? ValueChanged;
    public event EventHandler? SelectionChanged;
    public event EventHandler? InvertChanged;

    /// <summary>Writes the value of the set bar into every selected cell; returns how many cells changed.</summary>
    public int ApplySetValue()
    {
        var changed = _model.SetSelected((int)Math.Round(_setBox.Value), false);
        if (changed > 0)
        {
            foreach (var cell in _model.Selection) ValueChanged?.Invoke(this, new MatrixCellEventArgs(cell.Row, cell.Column, _model[cell.Row, cell.Column]));
        }

        Focus();
        return changed;
    }

    private void UpdateSetBar()
    {
        _setBox.Visible = _setButton.Visible = _showSetBar;
        _invertButton.Visible = _showSetBar && _showInvert;
        LayoutBar();
    }

    private int BarHeight => _showSetBar ? S(40) : 0;

    private void LayoutBar()
    {
        if (!_showSetBar) return;
        var top = Height - BarHeight + S(5);
        _setBox.SetBounds(S(4), top, S(170), S(30));
        _setButton.SetBounds(S(4) + S(176), top, S(64), S(30));
        _invertButton.SetBounds(S(4) + S(244), top, S(80), S(30));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutBar();
    }

    // ---- geometry ----------------------------------------------------------------------------

    private bool HasRowLabels => _model.RowLabels.Any(s => !string.IsNullOrEmpty(s));
    private bool HasColumnLabels => _model.ColumnLabels.Any(s => !string.IsNullOrEmpty(s));

    private (Rectangle grid, int cw, int ch, int headerW, int headerH) Layout()
    {
        var headerW = HasRowLabels ? Math.Min(S(72), _model.RowLabels.Max(s => string.IsNullOrEmpty(s) ? 0 : Chrome.MeasureText(s, Font)) + S(12)) : 0;
        var headerH = HasColumnLabels ? Font.Height + S(8) : 0;
        var area = new Rectangle(S(2), S(2), Width - S(4), Height - BarHeight - S(4));
        var cw = _cellSize > 0 ? S(_cellSize) : (area.Width - headerW) / Math.Max(1, _model.Columns);
        var ch = _cellSize > 0 ? S(_cellSize) : (area.Height - headerH) / Math.Max(1, _model.Rows);
        cw = Math.Max(S(16), cw);
        ch = Math.Max(S(16), ch);
        var grid = new Rectangle(area.X + (RightToLeft == RightToLeft.Yes ? 0 : headerW), area.Y + headerH, cw * _model.Columns, ch * _model.Rows);
        return (grid, cw, ch, headerW, headerH);
    }

    private Rectangle CellRect(int row, int column)
    {
        var l = Layout();
        var col = RightToLeft == RightToLeft.Yes ? _model.Columns - 1 - column : column;
        return new Rectangle(l.grid.X + col * l.cw, l.grid.Y + row * l.ch, l.cw, l.ch);
    }

    private MatrixCell? CellAt(Point p)
    {
        var l = Layout();
        if (p.Y < l.grid.Y || p.Y >= l.grid.Bottom) return null;
        for (var c = 0; c < _model.Columns; c++)
        {
            var r = CellRect(0, c);
            if (p.X >= r.X && p.X < r.Right) return new MatrixCell(Math.Min(_model.Rows - 1, (p.Y - l.grid.Y) / l.ch), c);
        }

        return null;
    }

    private Color ColorOf(int value)
    {
        var c = Colors;
        var range = Math.Max(1, _model.MaxValue - _model.MinValue);
        var f = Math.Clamp((value - _model.MinValue) / (double)range, 0, 1);
        if (_model.Inverted) f = 1 - f;
        var low = _lowColor.IsEmpty ? Chrome.Blend(c.Surface, c.Primary, 0.06) : _lowColor;
        var high = _highColor.IsEmpty ? c.Primary : _highColor;
        return Chrome.Blend(low, high, f);
    }

    // ---- mouse and keyboard ----------------------------------------------------------------

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        var cell = CellAt(e.Location);
        if (cell == null)
        {
            if (!_additive) _model.ClearSelection();
            return;
        }

        _additive = (ModifierKeys & Keys.Control) != 0;
        if ((ModifierKeys & Keys.Shift) != 0) _model.SelectRange(_anchor, cell.Value, _additive);
        else
        {
            _anchor = cell.Value;
            if (_additive) _model.Toggle(cell.Value);
            else _model.SelectRange(cell.Value, cell.Value);
        }

        _cursor = cell.Value;
        _selecting = true;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_selecting) return;
        var cell = CellAt(e.Location);
        if (cell == null) return;
        _cursor = cell.Value;
        _model.SelectRange(_anchor, cell.Value, _additive);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _selecting = false;
        Capture = false;
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.Enter or Keys.Escape or Keys.Delete or Keys.Space or Keys.PageUp or Keys.PageDown:
                return true;
        }

        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var rtl = RightToLeft == RightToLeft.Yes;
        int dr = 0, dc = 0;
        switch (e.KeyCode)
        {
            case Keys.Left: dc = rtl ? 1 : -1; break;
            case Keys.Right: dc = rtl ? -1 : 1; break;
            case Keys.Up: dr = -1; break;
            case Keys.Down: dr = 1; break;
            case Keys.Home: dc = -_model.Columns; break;
            case Keys.End: dc = _model.Columns; break;
            case Keys.A when e.Control:
                _model.SelectAll();
                e.Handled = true;
                return;
            case Keys.Escape:
                _model.ClearSelection();
                e.Handled = true;
                return;
            case Keys.Space:
                _model.Toggle(_cursor);
                e.Handled = true;
                return;
            case Keys.Enter:
                if (_showSetBar) ApplySetValue();
                e.Handled = true;
                return;
            case Keys.PageUp or Keys.Add when _model.Selection.Count > 0:
                if (_model.AdjustSelected(1) > 0) RaiseSelectionChanged();
                e.Handled = true;
                return;
            case Keys.PageDown or Keys.Subtract when _model.Selection.Count > 0:
                if (_model.AdjustSelected(-1) > 0) RaiseSelectionChanged();
                e.Handled = true;
                return;
            case Keys.Delete:
                if (_model.SetSelected(_model.MinValue) > 0) RaiseSelectionChanged();
                e.Handled = true;
                return;
            default:
                if (_showSetBar && e.KeyCode is >= Keys.D0 and <= Keys.D9 or >= Keys.NumPad0 and <= Keys.NumPad9 && !e.Control)
                {
                    _setBox.Focus();
                    var digit = e.KeyCode >= Keys.NumPad0 ? e.KeyCode - Keys.NumPad0 : e.KeyCode - Keys.D0;
                    _setBox.Text = digit.ToString(CultureInfo.InvariantCulture);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }

                return;
        }

        var row = Math.Clamp(_cursor.Row + dr, 0, _model.Rows - 1);
        var col = Math.Clamp(_cursor.Column + dc, 0, _model.Columns - 1);
        _cursor = new MatrixCell(row, col);
        if (e.Shift) _model.SelectRange(_anchor, _cursor, e.Control);
        else if (!e.Control)
        {
            _anchor = _cursor;
            _model.SelectRange(_cursor, _cursor);
        }

        Invalidate();
        e.Handled = true;
    }

    private void RaiseSelectionChanged()
    {
        foreach (var cell in _model.Selection) ValueChanged?.Invoke(this, new MatrixCellEventArgs(cell.Row, cell.Column, _model[cell.Row, cell.Column]));
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => $"{_model.Rows} rows, {_model.Columns} columns, {_model.Selection.Count} selected", name: () => "Coefficient matrix");

    // ---- painting ----------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var surface = Parent?.BackColor ?? c.Surface;
        g.Clear(surface);
        var l = Layout();
        for (var col = 0; col < _model.Columns; col++)
        {
            var label = _model.ColumnLabels[col];
            if (string.IsNullOrEmpty(label)) continue;
            var r = CellRect(0, col);
            Chrome.DrawText(g, label, Font, new Rectangle(r.X, l.grid.Y - l.headerH, r.Width, l.headerH), c.Muted, ContentAlignment.MiddleCenter, back: surface);
        }

        for (var row = 0; row < _model.Rows; row++)
        {
            var label = _model.RowLabels[row];
            if (string.IsNullOrEmpty(label)) continue;
            var y = l.grid.Y + row * l.ch;
            var x = RightToLeft == RightToLeft.Yes ? l.grid.Right + S(4) : S(2);
            Chrome.DrawText(g, label, Font, new Rectangle(x, y, l.headerW - S(6), l.ch), c.Muted, RightToLeft == RightToLeft.Yes ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight, back: surface);
        }

        var inset = Math.Max(1, S(1));
        for (var row = 0; row < _model.Rows; row++)
        {
            for (var col = 0; col < _model.Columns; col++)
            {
                var r = CellRect(row, col);
                var inner = new Rectangle(r.X + inset, r.Y + inset, r.Width - inset * 2, r.Height - inset * 2);
                var fixedCell = _model.IsFixed(row, col);
                var fill = fixedCell ? Chrome.Blend(Color.Black, c.Surface, 0.12) : ColorOf(_model[row, col]);
                using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, inner);
                if (!fixedCell && _showValues && inner.Width >= S(18))
                    Chrome.DrawText(g, _model[row, col].ToString(CultureInfo.CurrentCulture), Font, inner, ColorUtil.Readable(fill), ContentAlignment.MiddleCenter, back: fill);
                if (_model.IsSelected(row, col))
                {
                    using var tint = new SolidBrush(Color.FromArgb(70, c.FocusRing));
                    g.FillRectangle(tint, inner);
                    using var pen = new Pen(c.FocusRing, Math.Max(2f, S(2)));
                    g.DrawRectangle(pen, inner.X + pen.Width / 2, inner.Y + pen.Width / 2, inner.Width - pen.Width, inner.Height - pen.Width);
                }
            }
        }

        if (Focused && _cursor.Row < _model.Rows && _cursor.Column < _model.Columns)
        {
            var r = CellRect(_cursor.Row, _cursor.Column);
            using var pen = new Pen(c.Text, 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
            g.DrawRectangle(pen, r.X + 2, r.Y + 2, r.Width - 5, r.Height - 5);
        }

        if (_showSetBar)
        {
            using var line = new Pen(c.Border);
            g.DrawLine(line, 0, Height - BarHeight, Width, Height - BarHeight);
        }
    }
}
