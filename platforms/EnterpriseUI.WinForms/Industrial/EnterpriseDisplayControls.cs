using System.ComponentModel;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

/// <summary>A large digital clock: hours and minutes in big digits with the seconds beside them in small digits, and a separator that flashes every half second.</summary>
[DefaultEvent("DateChanged")]
public class EnterpriseDigitalClockControl : EnterpriseControlBase
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 500 };
    private DateTime _time = DateTime.Now;
    private bool _useSystemTime = true;
    private bool _flick = true;
    private bool _separatorOn = true;
    private bool _showSeconds = true;
    private bool _showDate;
    private int _offsetHours;
    private float _bigScale = 2.6f;

    public EnterpriseDigitalClockControl()
    {
        Size = new Size(240, 72);
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.Clock;
        _timer.Tick += (_, _) =>
        {
            _separatorOn = !_separatorOn;
            if (_useSystemTime) SetTime(DateTime.Now.AddHours(_offsetHours));
            Invalidate();
        };
        _timer.Start();
    }

    /// <summary>The time shown. Set it when <see cref="UseSystemTime"/> is off.</summary>
    [Browsable(false)]
    public DateTime Time
    {
        get => _time;
        set
        {
            _useSystemTime = false;
            SetTime(value);
            Invalidate();
        }
    }

    /// <summary>Follow the computer clock (plus <see cref="OffsetHours"/>).</summary>
    [DefaultValue(true)]
    public bool UseSystemTime
    {
        get => _useSystemTime;
        set { _useSystemTime = value; if (value) SetTime(DateTime.Now.AddHours(_offsetHours)); Invalidate(); }
    }

    /// <summary>Hours added to the computer time, for a clock in another time zone.</summary>
    [DefaultValue(0)]
    public int OffsetHours
    {
        get => _offsetHours;
        set { _offsetHours = Math.Clamp(value, -14, 14); if (_useSystemTime) SetTime(DateTime.Now.AddHours(_offsetHours)); Invalidate(); }
    }

    /// <summary>The colon between hours and minutes flashes.</summary>
    [DefaultValue(true)]
    public bool FlickSeparator
    {
        get => _flick;
        set { _flick = value; _separatorOn = true; Invalidate(); }
    }

    [DefaultValue(true)]
    public bool ShowSeconds
    {
        get => _showSeconds;
        set { _showSeconds = value; Invalidate(); }
    }

    [DefaultValue(false)]
    public bool ShowDate
    {
        get => _showDate;
        set { _showDate = value; Invalidate(); }
    }

    /// <summary>Size of the big digits relative to the font (1.2 to 6).</summary>
    [DefaultValue(2.6f)]
    public float BigDigitScale
    {
        get => _bigScale;
        set { _bigScale = Math.Clamp(value, 1.2f, 6f); Invalidate(); }
    }

    /// <summary>The date changed (midnight, or a new <see cref="Time"/> on another day).</summary>
    public event EventHandler<DateTime>? DateChanged;

    private void SetTime(DateTime value)
    {
        var old = _time;
        _time = value;
        if (old.Date != value.Date) DateChanged?.Invoke(this, value.Date);
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => _time.ToString(_showSeconds ? "T" : "t", CultureInfo.CurrentCulture), name: () => "Clock");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var surface = Parent?.BackColor ?? c.Surface;
        g.Clear(surface);
        using var big = new Font(Font.FontFamily, Font.SizeInPoints * _bigScale, FontStyle.Bold);
        using var small = new Font(Font.FontFamily, Font.SizeInPoints * _bigScale * 0.5f, FontStyle.Regular);
        var hours = _time.ToString("HH", CultureInfo.InvariantCulture);
        var minutes = _time.ToString("mm", CultureInfo.InvariantCulture);
        var seconds = _time.ToString("ss", CultureInfo.InvariantCulture);
        var sep = ":";
        var wHours = Chrome.MeasureText(hours, big);
        var wSep = Chrome.MeasureText(sep, big);
        var wMin = Chrome.MeasureText(minutes, big);
        var wSec = _showSeconds ? Chrome.MeasureText(seconds, small) + S(6) : 0;
        var total = wHours + wSep + wMin + wSec;
        var dateHeight = _showDate ? Font.Height + S(2) : 0;
        var top = (Height - big.Height - dateHeight) / 2;
        var x = (Width - total) / 2;
        Chrome.DrawText(g, hours, big, new Rectangle(x, top, wHours + S(4), big.Height), c.Text, back: surface);
        x += wHours;
        if (!_flick || _separatorOn) Chrome.DrawText(g, sep, big, new Rectangle(x, top, wSep + S(4), big.Height), c.Primary, back: surface);
        x += wSep;
        Chrome.DrawText(g, minutes, big, new Rectangle(x, top, wMin + S(4), big.Height), c.Text, back: surface);
        x += wMin;
        if (_showSeconds) Chrome.DrawText(g, seconds, small, new Rectangle(x + S(6), top + big.Height - small.Height - S(4), wSec, small.Height), c.Muted, back: surface);
        if (_showDate) Chrome.DrawText(g, _time.ToString("D", CultureInfo.CurrentCulture), Font, new Rectangle(0, top + big.Height, Width, dateHeight), c.Muted, ContentAlignment.MiddleCenter, back: surface);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Shows one or more key and value pairs in a large font that shrinks to fit the control; for a single calculated figure such as a heating time.</summary>
public class EnterpriseScalarValueControl : EnterpriseControlBase
{
    private readonly List<KeyValuePair<string, string>> _values = new();
    private float _maxSize = 55;
    private float _minSize = 8;
    private bool _autoShrink = true;
    private string _separator = " - ";
    private bool _bold = true;

    public EnterpriseScalarValueControl()
    {
        Size = new Size(320, 160);
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.StaticText;
    }

    [Browsable(false)]
    public IReadOnlyList<KeyValuePair<string, string>> Values => _values;

    /// <summary>Largest font size in points.</summary>
    [DefaultValue(55f)]
    public float MaxFontSize
    {
        get => _maxSize;
        set { _maxSize = Math.Clamp(value, 6, 200); Invalidate(); }
    }

    [DefaultValue(8f)]
    public float MinFontSize
    {
        get => _minSize;
        set { _minSize = Math.Clamp(value, 4, 100); Invalidate(); }
    }

    /// <summary>Shrinks the text until it fits; when off the text is clipped at <see cref="MaxFontSize"/>.</summary>
    [DefaultValue(true)]
    public bool AutoShrinkText
    {
        get => _autoShrink;
        set { _autoShrink = value; Invalidate(); }
    }

    [DefaultValue(" - ")]
    public string Separator
    {
        get => _separator;
        set { _separator = value ?? string.Empty; Invalidate(); }
    }

    [DefaultValue(true)]
    public bool BoldText
    {
        get => _bold;
        set { _bold = value; Invalidate(); }
    }

    public void SetValues(IEnumerable<KeyValuePair<string, string>> values)
    {
        _values.Clear();
        _values.AddRange(values);
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
    }

    public void SetValue(string key, string value)
    {
        var index = _values.FindIndex(p => p.Key == key);
        if (index >= 0) _values[index] = new KeyValuePair<string, string>(key, value);
        else _values.Add(new KeyValuePair<string, string>(key, value));
        Invalidate();
    }

    private string Compose() => string.Join("\n", _values.Select(p => p.Key.Length > 0 ? p.Key + _separator + p.Value : p.Value));

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => Compose().Replace('\n', ';'), name: () => "Calculated value");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var surface = Parent?.BackColor ?? c.Surface;
        g.Clear(surface);
        var text = Compose();
        if (text.Length == 0) return;
        var area = new Rectangle(S(6), S(6), Width - S(12), Height - S(12));
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        var size = _maxSize;
        Font? font = null;
        try
        {
            while (true)
            {
                font?.Dispose();
                font = new Font(Font.FontFamily, size, _bold ? FontStyle.Bold : FontStyle.Regular);
                var measured = TextRenderer.MeasureText(text, font, new Size(area.Width, int.MaxValue), flags);
                if (!_autoShrink || (measured.Height <= area.Height && measured.Width <= area.Width) || size <= _minSize) break;
                size = Math.Max(_minSize, size - 1);
            }

            Chrome.DrawText(g, text, font, area, Enabled ? c.Text : c.Disabled, ContentAlignment.MiddleCenter, wrap: true, rightToLeft: RightToLeft, back: surface);
        }
        finally { font?.Dispose(); }
    }
}

/// <summary>A titled frame around one view; used by <see cref="EnterpriseVisualizationGridControl"/>.</summary>
internal sealed class EnterpriseVisualizationTileControl : EnterpriseControlBase
{
    private string _title = string.Empty;

    public EnterpriseVisualizationTileControl(string title, Control view)
    {
        _title = title;
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        View = view;
        view.Dock = DockStyle.Fill;
        Controls.Add(view);
        Padding = new Padding(1, 0, 1, 1);
        AccessibleRole = AccessibleRole.Grouping;
        AccessibleName = title;
    }

    public Control View { get; }

    public string Title
    {
        get => _title;
        set { _title = value ?? string.Empty; Invalidate(); }
    }

    private int HeaderHeight => BoldFont.Height + S(12);

    protected override void OnLayout(LayoutEventArgs levent)
    {
        Padding = new Padding(1, HeaderHeight, 1, 1);
        base.OnLayout(levent);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        g.Clear(c.Surface);
        var header = new Rectangle(0, 0, Width, HeaderHeight);
        Chrome.FillHeader(g, header, c.Header, c);
        Chrome.DrawText(g, _title, BoldFont, new Rectangle(S(10), 0, Width - S(20), HeaderHeight), c.Text, ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: c.Header);
        using var pen = new Pen(c.Border);
        g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        g.DrawLine(pen, 0, HeaderHeight - 1, Width, HeaderHeight - 1);
    }
}

/// <summary>Shows several views side by side, each in a titled tile. One to three views share a row; more are placed in a near-square grid.</summary>
public class EnterpriseVisualizationGridControl : EnterpriseControlBase
{
    private readonly List<EnterpriseVisualizationTileControl> _tiles = new();
    private int _gap = 8;

    public EnterpriseVisualizationGridControl()
    {
        Size = new Size(720, 420);
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.Grouping;
    }

    [DefaultValue(8)]
    public int TileGap
    {
        get => _gap;
        set { _gap = Math.Clamp(value, 0, 64); LayoutTiles(); }
    }

    [Browsable(false)]
    internal IReadOnlyList<EnterpriseVisualizationTileControl> Tiles => _tiles;

    /// <summary>Replaces the tiles; the previous views are disposed.</summary>
    public void SetVisualizations(IEnumerable<(string Title, Control View)> views)
    {
        foreach (var tile in _tiles)
        {
            Controls.Remove(tile);
            tile.Dispose();
        }

        _tiles.Clear();
        foreach (var (title, view) in views)
        {
            var tile = new EnterpriseVisualizationTileControl(title, view);
            _tiles.Add(tile);
            Controls.Add(tile);
        }

        LayoutTiles();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutTiles();
    }

    private void LayoutTiles()
    {
        var (rows, columns) = VisualizationLayout.For(_tiles.Count);
        if (rows == 0) return;
        var gap = S(_gap);
        var w = (Width - gap * (columns + 1)) / columns;
        var h = (Height - gap * (rows + 1)) / rows;
        for (var i = 0; i < _tiles.Count; i++)
        {
            var row = i / columns;
            var column = RightToLeft == RightToLeft.Yes ? columns - 1 - i % columns : i % columns;
            _tiles[i].SetBounds(gap + column * (w + gap), gap + row * (h + gap), Math.Max(10, w), Math.Max(10, h));
        }
    }

    protected override void OnPaint(PaintEventArgs e) => e.Graphics.Clear(Parent?.BackColor ?? Colors.Alt);
}
