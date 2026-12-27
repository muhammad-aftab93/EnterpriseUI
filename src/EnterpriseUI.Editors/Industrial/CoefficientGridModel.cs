using System.Globalization;
using System.Text;

namespace EnterpriseUI.Editors.Industrial;

/// <summary>Address of one matrix cell.</summary>
public readonly record struct MatrixCell(int Row, int Column);

/// <summary>
/// A grid of integer values with a rectangular multi-selection, fixed (read-only) cells, edge labels and a value range.
/// Used for output, temperature offset, control and zone-pattern style coefficient matrices.
/// </summary>
public sealed class CoefficientGridModel
{
    private int[,] _values;
    private bool[,] _fixed;
    private readonly HashSet<MatrixCell> _selection = new();

    public CoefficientGridModel(int rows, int columns)
    {
        Rows = Math.Max(1, rows);
        Columns = Math.Max(1, columns);
        _values = new int[Rows, Columns];
        _fixed = new bool[Rows, Columns];
        RowLabels = new string[Rows];
        ColumnLabels = new string[Columns];
    }

    public int Rows { get; private set; }
    public int Columns { get; private set; }
    public int MinValue { get; set; }
    public int MaxValue { get; set; } = 100;

    /// <summary>Header text per row (left edge); empty entries show nothing.</summary>
    public string[] RowLabels { get; private set; }

    /// <summary>Header text per column (top edge); empty entries show nothing.</summary>
    public string[] ColumnLabels { get; private set; }

    /// <summary>Marks the matrix as inverted (the meaning of high and low swapped); the model only stores the flag.</summary>
    public bool Inverted { get; set; }

    public IReadOnlyCollection<MatrixCell> Selection => _selection;

    public event EventHandler? Changed;
    public event EventHandler? SelectionChanged;

    public int this[int row, int column]
    {
        get => _values[row, column];
        set => TrySet(row, column, value);
    }

    public bool IsFixed(int row, int column) => _fixed[row, column];

    public void SetFixed(int row, int column, bool value)
    {
        _fixed[row, column] = value;
        if (value && _selection.Remove(new MatrixCell(row, column))) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Resizes the matrix and keeps the values that still fit.</summary>
    public void Resize(int rows, int columns)
    {
        rows = Math.Max(1, rows);
        columns = Math.Max(1, columns);
        var values = new int[rows, columns];
        var fixedCells = new bool[rows, columns];
        for (var r = 0; r < Math.Min(rows, Rows); r++)
            for (var c = 0; c < Math.Min(columns, Columns); c++)
            {
                values[r, c] = _values[r, c];
                fixedCells[r, c] = _fixed[r, c];
            }

        var rowLabels = new string[rows];
        var columnLabels = new string[columns];
        Array.Copy(RowLabels, rowLabels, Math.Min(rows, RowLabels.Length));
        Array.Copy(ColumnLabels, columnLabels, Math.Min(columns, ColumnLabels.Length));
        _values = values;
        _fixed = fixedCells;
        RowLabels = rowLabels;
        ColumnLabels = columnLabels;
        Rows = rows;
        Columns = columns;
        _selection.RemoveWhere(c => c.Row >= rows || c.Column >= columns);
        Changed?.Invoke(this, EventArgs.Empty);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool TrySet(int row, int column, int value)
    {
        if (row < 0 || column < 0 || row >= Rows || column >= Columns || _fixed[row, column]) return false;
        value = Math.Clamp(value, MinValue, MaxValue);
        if (_values[row, column] == value) return false;
        _values[row, column] = value;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Loads values from a jagged array (rows of columns); missing cells become zero and fixed cells keep their value.</summary>
    public void Load(IReadOnlyList<IReadOnlyList<int>> rows)
    {
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < Columns; c++)
            {
                if (_fixed[r, c]) continue;
                var v = r < rows.Count && c < rows[r].Count ? rows[r][c] : 0;
                _values[r, c] = Math.Clamp(v, MinValue, MaxValue);
            }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public int[][] ToJagged()
    {
        var result = new int[Rows][];
        for (var r = 0; r < Rows; r++)
        {
            result[r] = new int[Columns];
            for (var c = 0; c < Columns; c++) result[r][c] = _values[r, c];
        }

        return result;
    }

    public bool IsSelected(int row, int column) => _selection.Contains(new MatrixCell(row, column));

    /// <summary>Selects the rectangle between two cells; fixed cells are skipped. With <paramref name="additive"/> the current selection is kept.</summary>
    public void SelectRange(MatrixCell from, MatrixCell to, bool additive = false)
    {
        if (!additive) _selection.Clear();
        for (var r = Math.Min(from.Row, to.Row); r <= Math.Max(from.Row, to.Row); r++)
            for (var c = Math.Min(from.Column, to.Column); c <= Math.Max(from.Column, to.Column); c++)
                if (r >= 0 && c >= 0 && r < Rows && c < Columns && !_fixed[r, c]) _selection.Add(new MatrixCell(r, c));
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Toggle(MatrixCell cell)
    {
        if (cell.Row < 0 || cell.Column < 0 || cell.Row >= Rows || cell.Column >= Columns || _fixed[cell.Row, cell.Column]) return;
        if (!_selection.Remove(cell)) _selection.Add(cell);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SelectAll()
    {
        _selection.Clear();
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < Columns; c++)
                if (!_fixed[r, c]) _selection.Add(new MatrixCell(r, c));
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ClearSelection()
    {
        if (_selection.Count == 0) return;
        _selection.Clear();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Writes the value to all selected cells and returns how many cells changed.</summary>
    public int SetSelected(int value, bool clearSelection = false)
    {
        var changed = 0;
        value = Math.Clamp(value, MinValue, MaxValue);
        foreach (var cell in _selection)
        {
            if (_fixed[cell.Row, cell.Column] || _values[cell.Row, cell.Column] == value) continue;
            _values[cell.Row, cell.Column] = value;
            changed++;
        }

        if (clearSelection) _selection.Clear();
        if (changed > 0) Changed?.Invoke(this, EventArgs.Empty);
        if (clearSelection) SelectionChanged?.Invoke(this, EventArgs.Empty);
        return changed;
    }

    /// <summary>Adds a delta to all selected cells (for keyboard stepping).</summary>
    public int AdjustSelected(int delta)
    {
        var changed = 0;
        foreach (var cell in _selection.ToList())
        {
            var old = _values[cell.Row, cell.Column];
            var value = Math.Clamp(old + delta, MinValue, MaxValue);
            if (value == old) continue;
            _values[cell.Row, cell.Column] = value;
            changed++;
        }

        if (changed > 0) Changed?.Invoke(this, EventArgs.Empty);
        return changed;
    }

    public void Fill(int value)
    {
        value = Math.Clamp(value, MinValue, MaxValue);
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < Columns; c++)
                if (!_fixed[r, c]) _values[r, c] = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Rows separated by semicolons, values by spaces.</summary>
    public string Serialize()
    {
        var builder = new StringBuilder();
        for (var r = 0; r < Rows; r++)
        {
            if (r > 0) builder.Append(';');
            for (var c = 0; c < Columns; c++)
            {
                if (c > 0) builder.Append(' ');
                builder.Append(_values[r, c].ToString(CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    /// <summary>Reads text written by <see cref="Serialize"/>; missing or invalid values become zero.</summary>
    public void Deserialize(string? text)
    {
        var rows = (text ?? string.Empty).Split(';');
        for (var r = 0; r < Rows; r++)
        {
            var cells = r < rows.Length ? rows[r].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
            for (var c = 0; c < Columns; c++)
            {
                if (_fixed[r, c]) continue;
                var parsed = 0;
                var ok = c < cells.Length && int.TryParse(cells[c], NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed);
                _values[r, c] = ok ? Math.Clamp(parsed, MinValue, MaxValue) : 0;
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
