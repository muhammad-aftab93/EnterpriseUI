namespace EnterpriseUI.Editors.Industrial;

/// <summary>A rectangular load (for example a part or a pallet) on a <see cref="LoadingTableModel"/>; positions and sizes are in millimetres.</summary>
public sealed class LoadingItem
{
    internal LoadingItem(int id, double x, double y, double width, double length)
    {
        Id = id;
        X = x;
        Y = y;
        Width = width;
        Length = length;
    }

    public int Id { get; }

    /// <summary>Distance of the left edge from the left side of the table.</summary>
    public double X { get; internal set; }

    /// <summary>Distance of the rear edge from the start of the table.</summary>
    public double Y { get; internal set; }

    public double Width { get; internal set; }
    public double Length { get; internal set; }
    public bool Selected { get; internal set; }

    public double Right => X + Width;

    /// <summary>Position of the leading edge along the table.</summary>
    public double FrontEdge => Y + Length;
}

public enum LoadingHandle { None, Left, Right, Rear, Front }

/// <summary>Distances in millimetres from an item to the nearest neighbour or table edge in each direction.</summary>
public readonly record struct LoadingDistances(double Left, double Right, double Rear, double Front);

/// <summary>Result of a sensor scan: one row of sensor hits per scan position.</summary>
public sealed class LoadingScanResult
{
    internal LoadingScanResult(bool[][] rows, int sensorCount)
    {
        Rows = rows;
        SensorCount = sensorCount;
    }

    public bool[][] Rows { get; }
    public int SensorCount { get; }

    /// <summary>Sensors that saw the load in the first rows (the leading edge pattern).</summary>
    public bool[] FrontEdge(int rows = 5)
    {
        var result = new bool[SensorCount];
        for (var r = 0; r < Math.Min(rows, Rows.Length); r++)
            for (var s = 0; s < SensorCount; s++) result[s] |= Rows[r][s];
        return result;
    }

    /// <summary>Hits resampled to <paramref name="lineCount"/> lines: value 1 where a sensor saw the load. Indexed [sensor, line].</summary>
    public int[,] ToMatrix(int lineCount)
    {
        lineCount = Math.Max(1, lineCount);
        var matrix = new int[SensorCount, lineCount];
        if (Rows.Length == 0) return matrix;
        for (var line = 0; line < lineCount; line++)
        {
            var row = Math.Min(Rows.Length - 1, (int)((line + 0.5) * Rows.Length / lineCount));
            for (var s = 0; s < SensorCount; s++) matrix[s, line] = Rows[row][s] ? 1 : 0;
        }

        return matrix;
    }
}

/// <summary>Steps through a scan so a view can animate it; <see cref="Offset"/> is how far the load has been pushed toward the sensor line.</summary>
public sealed class LoadingScanSession
{
    private readonly LoadingTableModel _model;
    private readonly double _start;
    private readonly double _end;
    private readonly List<bool[]> _rows = new();

    internal LoadingScanSession(LoadingTableModel model, int points)
    {
        _model = model;
        Points = Math.Max(2, points);
        if (model.Items.Count == 0)
        {
            _start = _end = 0;
            return;
        }

        _start = model.Length - model.Items.Max(i => i.FrontEdge);
        _end = model.Length - model.Items.Min(i => i.Y);
    }

    public int Points { get; }
    public int Index { get; private set; }
    public bool IsComplete => Index >= Points;

    /// <summary>How far the load has moved along the table.</summary>
    public double Offset => _start + (_end - _start) * Math.Min(Index, Points - 1) / (Points - 1);

    public IReadOnlyList<bool[]> Rows => _rows;

    /// <summary>Reads the next row; returns it, or null when the scan is complete.</summary>
    public bool[]? Step()
    {
        if (IsComplete) return null;
        var offset = Offset;
        var row = _model.SensorsHitAt(offset);
        _rows.Add(row);
        Index++;
        return row;
    }

    public LoadingScanResult Result => new(_rows.ToArray(), _model.SensorCount);
}

/// <summary>
/// A loading table: a machine area with a line of sensors, top and bottom zones and any number of rectangular loads that can be placed,
/// moved, resized, measured against their neighbours and scanned into a sensor pattern.
/// </summary>
public sealed class LoadingTableModel
{
    private readonly List<LoadingItem> _items = new();
    private int _nextId = 1;
    private int _sensorCount = 10;

    public double Width { get; private set; } = 2400;
    public double Length { get; private set; } = 4800;

    public int SensorCount
    {
        get => _sensorCount;
        set => _sensorCount = Math.Clamp(value, 1, 64);
    }

    /// <summary>How far outside an item's edge a sensor still counts as detecting it, in millimetres.</summary>
    public double SensorRange { get; set; } = 1;

    public int TopZoneCount { get; set; } = 6;
    public int BottomZoneCount { get; set; } = 6;

    /// <summary>Number of rows a scan records.</summary>
    public int ScanPoints { get; set; } = 300;

    /// <summary>The smallest width or length an item can be resized to.</summary>
    public double MinimumItemSize { get; set; } = 10;

    public IReadOnlyList<LoadingItem> Items => _items;
    public LoadingItem? Selected => _items.FirstOrDefault(i => i.Selected);

    /// <summary>Length of the load: the position of the leading edge of the front-most item.</summary>
    public double LoadLength => _items.Count == 0 ? 0 : _items.Max(i => i.FrontEdge);

    public event EventHandler? Changed;

    public void SetSize(double width, double length)
    {
        Width = Math.Max(100, width);
        Length = Math.Max(100, length);
        foreach (var item in _items)
        {
            item.Width = Math.Min(item.Width, Width);
            item.Length = Math.Min(item.Length, Length);
            item.X = Math.Clamp(item.X, 0, Width - item.Width);
            item.Y = Math.Clamp(item.Y, 0, Length - item.Length);
        }

        Raise();
    }

    /// <summary>Adds an item at the first free spot (or the origin when the table is full) and selects it.</summary>
    public LoadingItem Add(double width, double length)
    {
        width = Math.Clamp(width, MinimumItemSize, Width);
        length = Math.Clamp(length, MinimumItemSize, Length);
        var item = new LoadingItem(_nextId++, 0, 0, width, length);
        var placed = false;
        for (var y = 0.0; y + length <= Length && !placed; y += 50)
        {
            for (var x = 0.0; x + width <= Width; x += 50)
            {
                item.X = x;
                item.Y = y;
                if (_items.All(other => !Overlaps(item, other))) { placed = true; break; }
            }
        }

        if (!placed) { item.X = 0; item.Y = 0; }
        _items.Add(item);
        Select(item);
        return item;
    }

    public bool Remove(LoadingItem item)
    {
        if (!_items.Remove(item)) return false;
        Raise();
        return true;
    }

    public void Clear()
    {
        if (_items.Count == 0) return;
        _items.Clear();
        Raise();
    }

    public void Select(LoadingItem? item)
    {
        foreach (var i in _items) i.Selected = ReferenceEquals(i, item);
        Raise();
    }

    public LoadingItem? ItemAt(double x, double y) => _items.LastOrDefault(i => x >= i.X && x <= i.Right && y >= i.Y && y <= i.FrontEdge);

    /// <summary>Moves an item so that it stays on the table.</summary>
    public bool Move(LoadingItem item, double x, double y)
    {
        x = Math.Clamp(x, 0, Math.Max(0, Width - item.Width));
        y = Math.Clamp(y, 0, Math.Max(0, Length - item.Length));
        if (Math.Abs(x - item.X) < 1e-9 && Math.Abs(y - item.Y) < 1e-9) return false;
        item.X = x;
        item.Y = y;
        Raise();
        return true;
    }

    /// <summary>Moves an edge of the item to <paramref name="position"/> (millimetres along the table or across it).</summary>
    public bool Resize(LoadingItem item, LoadingHandle handle, double position)
    {
        var x = item.X;
        var y = item.Y;
        var w = item.Width;
        var l = item.Length;
        switch (handle)
        {
            case LoadingHandle.Left:
                position = Math.Clamp(position, 0, item.Right - MinimumItemSize);
                w = item.Right - position;
                x = position;
                break;
            case LoadingHandle.Right:
                position = Math.Clamp(position, item.X + MinimumItemSize, Width);
                w = position - item.X;
                break;
            case LoadingHandle.Rear:
                position = Math.Clamp(position, 0, item.FrontEdge - MinimumItemSize);
                l = item.FrontEdge - position;
                y = position;
                break;
            case LoadingHandle.Front:
                position = Math.Clamp(position, item.Y + MinimumItemSize, Length);
                l = position - item.Y;
                break;
            default:
                return false;
        }

        if (Math.Abs(x - item.X) + Math.Abs(y - item.Y) + Math.Abs(w - item.Width) + Math.Abs(l - item.Length) < 1e-9) return false;
        item.X = x;
        item.Y = y;
        item.Width = w;
        item.Length = l;
        Raise();
        return true;
    }

    /// <summary>Distance from the item to the nearest other item or table edge on each side.</summary>
    public LoadingDistances Distances(LoadingItem item)
    {
        var left = item.X;
        var right = Width - item.Right;
        var rear = item.Y;
        var front = Length - item.FrontEdge;
        foreach (var other in _items)
        {
            if (ReferenceEquals(other, item)) continue;
            var overlapsY = other.Y < item.FrontEdge && other.FrontEdge > item.Y;
            var overlapsX = other.X < item.Right && other.Right > item.X;
            if (overlapsY)
            {
                if (other.Right <= item.X) left = Math.Min(left, item.X - other.Right);
                if (other.X >= item.Right) right = Math.Min(right, other.X - item.Right);
            }

            if (overlapsX)
            {
                if (other.FrontEdge <= item.Y) rear = Math.Min(rear, item.Y - other.FrontEdge);
                if (other.Y >= item.FrontEdge) front = Math.Min(front, other.Y - item.FrontEdge);
            }
        }

        return new LoadingDistances(left, right, rear, front);
    }

    /// <summary>Position of a sensor across the table.</summary>
    public double SensorX(int index) => (index + 0.5) * Width / SensorCount;

    /// <summary>Zero-based indices of the sensors that detect the item at its current position.</summary>
    public IReadOnlyList<int> SensorsHitting(LoadingItem item)
    {
        var hits = new List<int>();
        for (var s = 0; s < SensorCount; s++)
        {
            var x = SensorX(s);
            if (x >= item.X - SensorRange && x <= item.Right + SensorRange) hits.Add(s);
        }

        return hits;
    }

    /// <summary>True when the leading edge of an item has reached the end of the table, which starts a scan.</summary>
    public bool ShouldScan => _items.Any(i => i.FrontEdge >= Length - 0.5);

    /// <summary>Sensor hits while the whole load has been pushed <paramref name="offset"/> millimetres toward the sensor line.</summary>
    internal bool[] SensorsHitAt(double offset)
    {
        var row = new bool[SensorCount];
        foreach (var item in _items)
        {
            if (item.Y + offset > Length || item.FrontEdge + offset < Length) continue;
            foreach (var s in SensorsHitting(item)) row[s] = true;
        }

        return row;
    }

    public LoadingScanSession BeginScan() => new(this, ScanPoints);

    /// <summary>Scans the whole load at once.</summary>
    public LoadingScanResult Scan()
    {
        var session = BeginScan();
        while (session.Step() != null)
        {
        }

        return session.Result;
    }

    /// <summary>Sensor pattern of the load as a [sensor, line] matrix of zeros and ones.</summary>
    public int[,] GeneratePatternMatrix(int lineCount) => Scan().ToMatrix(lineCount);

    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);

    private static bool Overlaps(LoadingItem a, LoadingItem b) => a.X < b.Right && a.Right > b.X && a.Y < b.FrontEdge && a.FrontEdge > b.Y;
}
