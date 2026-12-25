using System.ComponentModel;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

public enum ItemSliderStyle { Default, ScrollBar }

/// <summary>
/// A row (or column) of choices with an animated selector that slides to the chosen item. Items that do not fit scroll under the selector;
/// arrow keys, Home and End, the mouse wheel and typing the first letter of an item select it. A pending change can be cancelled in <see cref="SelectedIndexChanging"/>.
/// </summary>
[DefaultEvent("SelectedIndexChanged")]
public class EnterpriseItemSliderControl : EnterpriseControlBase
{
    private readonly ItemSelectorModel _model = new();
    private readonly ValueAnimator _selector = new();
    private Orientation _orientation = Orientation.Horizontal;
    private int _itemSize;
    private int _borderSize = 5;
    private ItemSliderStyle _style = ItemSliderStyle.Default;
    private bool _showFocus = true;
    private bool _searchByKey = true;
    private bool _animateOnClick = true;
    private int _scroll;
    private int _hover = -1;
    private int _dragStart;
    private int _dragScroll;
    private bool _panning;
    private bool _moved;

    public EnterpriseItemSliderControl()
    {
        Size = new Size(360, 40);
        AccessibleRole = AccessibleRole.Slider;
        _model.Changed += (_, _) =>
        {
            EnsureVisible();
            _selector.AnimateTo(_model.SelectedIndex, _animateOnClick ? 180 : 0);
            Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        };
        _model.Selecting += (_, e) =>
        {
            var args = new ItemSelectingEventArgs(e.OldIndex, e.NewIndex);
            SelectedIndexChanging?.Invoke(this, args);
            e.Cancel = args.Cancel;
        };
        _selector.Updated += (_, _) => Invalidate();
    }

    [Browsable(false)]
    public IReadOnlyList<string> Items => _model.Items;

    public void SetItems(IEnumerable<string> items, int selectedIndex = 0)
    {
        _model.SetItems(items, selectedIndex);
        _selector.Jump(_model.SelectedIndex);
        _scroll = 0;
        EnsureVisible();
        Invalidate();
    }

    [DefaultValue(-1)]
    public int SelectedIndex
    {
        get => _model.SelectedIndex;
        set
        {
            if (_model.Select(value)) SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [Browsable(false)]
    public string? SelectedItem => _model.SelectedItem;

    [DefaultValue(Orientation.Horizontal)]
    public Orientation Orientation
    {
        get => _orientation;
        set { _orientation = value; _scroll = 0; Invalidate(); }
    }

    /// <summary>Fixed size of every item along the slider in logical pixels; 0 sizes each item to its text.</summary>
    [DefaultValue(0)]
    public int ItemSize
    {
        get => _itemSize;
        set { _itemSize = Math.Clamp(value, 0, 600); Invalidate(); }
    }

    /// <summary>Margin at both ends of the track in logical pixels.</summary>
    [DefaultValue(5)]
    public int BorderSize
    {
        get => _borderSize;
        set { _borderSize = Math.Clamp(value, 0, 64); Invalidate(); }
    }

    [DefaultValue(ItemSliderStyle.Default)]
    public ItemSliderStyle SliderStyle
    {
        get => _style;
        set { _style = value; Invalidate(); }
    }

    [DefaultValue(true)]
    public bool ShowFocus
    {
        get => _showFocus;
        set { _showFocus = value; Invalidate(); }
    }

    /// <summary>Typing a letter selects the next item that starts with it.</summary>
    [DefaultValue(true)]
    public bool ContentSearchByKeypress
    {
        get => _searchByKey;
        set => _searchByKey = value;
    }

    [DefaultValue(true)]
    public bool AnimationOnClickEnabled
    {
        get => _animateOnClick;
        set => _animateOnClick = value;
    }

    /// <summary>Raised before the selection changes; set <see cref="ItemSelectingEventArgs.Cancel"/> to keep the old item.</summary>
    public event EventHandler<ItemSelectingEventArgs>? SelectedIndexChanging;

    public event EventHandler? SelectedIndexChanged;

    private bool Vertical => _orientation == Orientation.Vertical;

    private int Extent => Vertical ? Height : Width;

    private int ItemLength(int index) => _itemSize > 0 ? S(_itemSize) : Chrome.MeasureText(_model.Items[index], Font) + S(24);

    private List<(int start, int length)> Slots()
    {
        var slots = new List<(int, int)>(_model.Items.Count);
        var x = S(_borderSize) - _scroll;
        var rtl = !Vertical && RightToLeft == RightToLeft.Yes;
        var lengths = Enumerable.Range(0, _model.Items.Count).Select(ItemLength).ToList();
        if (rtl)
        {
            x = Width - S(_borderSize) + _scroll;
            foreach (var l in lengths)
            {
                slots.Add((x - l, l));
                x -= l;
            }

            return slots;
        }

        foreach (var l in lengths)
        {
            slots.Add((x, l));
            x += l;
        }

        return slots;
    }

    private int ContentLength => Enumerable.Range(0, _model.Items.Count).Sum(ItemLength) + S(_borderSize) * 2;

    private void EnsureVisible()
    {
        if (_model.SelectedIndex < 0) return;
        var maxScroll = Math.Max(0, ContentLength - Extent);
        _scroll = Math.Clamp(_scroll, 0, maxScroll);
        var slots = Slots();
        if (_model.SelectedIndex >= slots.Count) return;
        var (start, length) = slots[_model.SelectedIndex];
        var rtl = !Vertical && RightToLeft == RightToLeft.Yes;
        if (!rtl)
        {
            if (start < S(_borderSize)) _scroll = Math.Max(0, _scroll - (S(_borderSize) - start));
            else if (start + length > Extent - S(_borderSize)) _scroll = Math.Min(maxScroll, _scroll + start + length - (Extent - S(_borderSize)));
        }
        else
        {
            if (start + length > Width - S(_borderSize)) _scroll = Math.Max(0, _scroll - (start + length - (Width - S(_borderSize))));
            else if (start < S(_borderSize)) _scroll = Math.Min(maxScroll, _scroll + S(_borderSize) - start);
        }
    }

    private Rectangle SlotRect((int start, int length) slot) =>
        Vertical ? new Rectangle(S(2), slot.start, Width - S(4), slot.length) : new Rectangle(slot.start, S(2), slot.length, Height - S(4));

    private int IndexAt(Point p)
    {
        var slots = Slots();
        for (var i = 0; i < slots.Count; i++)
            if (SlotRect(slots[i]).Contains(p)) return i;
        return -1;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        EnsureVisible();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        _panning = ContentLength > Extent;
        _dragStart = Vertical ? e.Y : e.X;
        _dragScroll = _scroll;
        _moved = false;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture && _panning)
        {
            var delta = (Vertical ? e.Y : e.X) - _dragStart;
            if (Math.Abs(delta) > S(4)) _moved = true;
            if (_moved)
            {
                var sign = !Vertical && RightToLeft == RightToLeft.Yes ? 1 : -1;
                _scroll = Math.Clamp(_dragScroll + sign * delta, 0, Math.Max(0, ContentLength - Extent));
                Invalidate();
            }

            return;
        }

        var hover = IndexAt(e.Location);
        if (hover != _hover)
        {
            _hover = hover;
            Invalidate();
        }

        Cursor = hover >= 0 ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!Capture) return;
        Capture = false;
        if (_moved) return;
        var index = IndexAt(e.Location);
        if (index >= 0 && _model.Select(index)) SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (ContentLength > Extent)
        {
            _scroll = Math.Clamp(_scroll - Math.Sign(e.Delta) * S(40), 0, ContentLength - Extent);
            Invalidate();
        }
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End:
                return true;
        }

        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var rtl = !Vertical && RightToLeft == RightToLeft.Yes;
        var before = _model.SelectedIndex;
        var moved = e.KeyCode switch
        {
            Keys.Left => _model.Move(rtl ? 1 : -1),
            Keys.Right => _model.Move(rtl ? -1 : 1),
            Keys.Up => _model.Move(-1),
            Keys.Down => _model.Move(1),
            Keys.Home => _model.Select(0),
            Keys.End => _model.Select(_model.Items.Count - 1),
            _ => false
        };
        if (e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End) e.Handled = true;
        if (moved && before != _model.SelectedIndex) SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (_searchByKey && !char.IsControl(e.KeyChar) && _model.SelectByPrefix(e.KeyChar)) SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => _model.SelectedItem, name: () => "Item slider");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var surface = Parent?.BackColor ?? c.Surface;
        g.Clear(surface);
        var track = new Rectangle(0, 0, Width, Height);
        var radius = Chrome.Radius;
        Chrome.FillRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), Chrome.Blend(c.Surface, c.Alt, 0.8), radius);
        Chrome.DrawRoundedBorder(g, new Rectangle(0, 0, Width, Height), c.Border, radius);
        var slots = Slots();
        var state = g.Save();
        g.IntersectClip(new Rectangle(S(1), S(1), Width - S(2), Height - S(2)));
        var position = Math.Clamp(_selector.Value, 0, Math.Max(0, slots.Count - 1));
        Rectangle selector = Rectangle.Empty;
        if (slots.Count > 0 && _model.SelectedIndex >= 0)
        {
            var lo = (int)Math.Floor(position);
            var hi = Math.Min(slots.Count - 1, lo + 1);
            var t = position - lo;
            var a = SlotRect(slots[lo]);
            var b = SlotRect(slots[hi]);
            selector = new Rectangle((int)Math.Round(a.X + (b.X - a.X) * t), (int)Math.Round(a.Y + (b.Y - a.Y) * t), (int)Math.Round(a.Width + (b.Width - a.Width) * t), (int)Math.Round(a.Height + (b.Height - a.Height) * t));
        }

        for (var i = 0; i < slots.Count; i++)
        {
            var r = SlotRect(slots[i]);
            if (r.Right < 0 || r.X > Width || r.Bottom < 0 || r.Y > Height) continue;
            if (i == _hover && i != _model.SelectedIndex) Chrome.FillRounded(g, Rectangle.Inflate(r, -S(1), -S(1)), c.HoverBack, Math.Max(2, radius - 1));
        }

        if (!selector.IsEmpty)
        {
            if (_style == ItemSliderStyle.ScrollBar)
            {
                var bar = Vertical ? new Rectangle(selector.X, selector.Y, S(4), selector.Height) : new Rectangle(selector.X, selector.Bottom - S(4), selector.Width, S(4));
                Chrome.FillRounded(g, bar, c.Primary, S(2));
            }
            else
            {
                Chrome.FillRounded(g, Rectangle.Inflate(selector, -S(1), -S(1)), c.Primary, Math.Max(2, radius - 1));
            }
        }

        for (var i = 0; i < slots.Count; i++)
        {
            var r = SlotRect(slots[i]);
            if (r.Right < 0 || r.X > Width || r.Bottom < 0 || r.Y > Height) continue;
            var coverage = selector.IsEmpty ? 0 : Rectangle.Intersect(r, selector).Width * Rectangle.Intersect(r, selector).Height / (double)Math.Max(1, r.Width * r.Height);
            var onSelector = _style == ItemSliderStyle.Default && coverage > 0.5;
            var fore = !Enabled ? c.Disabled : onSelector ? c.PrimaryText : c.Text;
            var back = onSelector ? c.Primary : i == _hover ? c.HoverBack : Chrome.Blend(c.Surface, c.Alt, 0.8);
            Chrome.DrawText(g, _model.Items[i], Font, r, fore, ContentAlignment.MiddleCenter, rightToLeft: RightToLeft, back: back);
        }

        g.Restore(state);
        if (_showFocus && Focused) Chrome.DrawFocusRing(g, track, c, radius);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _selector.Dispose();
        base.Dispose(disposing);
    }
}

public sealed class SpanSliderEventArgs : EventArgs
{
    public SpanSliderEventArgs(double relative, double value)
    {
        Relative = relative;
        Value = value;
    }

    /// <summary>Position between 0 and 1 on the scale.</summary>
    public double Relative { get; }

    /// <summary>Position in scale units.</summary>
    public double Value { get; }
}

/// <summary>A horizontal scale with two triangle handles that select a start and an end point; the handles move with the mouse or the arrow keys and never cross.</summary>
[DefaultEvent("EndPointChanged")]
public class EnterpriseSpanSliderControl : EnterpriseControlBase
{
    private double _min;
    private double _max = 100;
    private double _start;
    private double _end = 100;
    private double _step = 1;
    private bool _showValues = true;
    private int _active = 1;
    private int _drag = -1;
    private Color _startColor = Color.Empty;
    private Color _endColor = Color.Empty;
    private Color _scaleColor = Color.Empty;
    private string _unit = string.Empty;

    public EnterpriseSpanSliderControl()
    {
        Size = new Size(360, 64);
        AccessibleRole = AccessibleRole.Slider;
    }

    [DefaultValue(0.0)]
    public double Minimum
    {
        get => _min;
        set { _min = value; if (_max <= _min) _max = _min + 1; ClampValues(); Invalidate(); }
    }

    [DefaultValue(100.0)]
    public double Maximum
    {
        get => _max;
        set { _max = Math.Max(value, _min + 1e-9); ClampValues(); Invalidate(); }
    }

    /// <summary>Value of the start handle ("bottom" value).</summary>
    [DefaultValue(0.0)]
    public double StartValue
    {
        get => _start;
        set => SetStart(value);
    }

    /// <summary>Value of the end handle ("top" value).</summary>
    [DefaultValue(100.0)]
    public double EndValue
    {
        get => _end;
        set => SetEnd(value);
    }

    /// <summary>Arrow-key step in scale units; Shift multiplies it by ten.</summary>
    [DefaultValue(1.0)]
    public double Step
    {
        get => _step;
        set => _step = Math.Max(1e-6, value);
    }

    [DefaultValue(true)]
    public bool DrawValueText
    {
        get => _showValues;
        set { _showValues = value; Invalidate(); }
    }

    [DefaultValue("")]
    public string Unit
    {
        get => _unit;
        set { _unit = value ?? string.Empty; Invalidate(); }
    }

    public Color StartColor { get => _startColor; set { _startColor = value; Invalidate(); } }
    public Color EndColor { get => _endColor; set { _endColor = value; Invalidate(); } }
    public Color ScaleColor { get => _scaleColor; set { _scaleColor = value; Invalidate(); } }

    private bool ShouldSerializeStartColor() => !_startColor.IsEmpty;
    private void ResetStartColor() => StartColor = Color.Empty;
    private bool ShouldSerializeEndColor() => !_endColor.IsEmpty;
    private void ResetEndColor() => EndColor = Color.Empty;
    private bool ShouldSerializeScaleColor() => !_scaleColor.IsEmpty;
    private void ResetScaleColor() => ScaleColor = Color.Empty;

    public event EventHandler<SpanSliderEventArgs>? StartPointChanged;
    public event EventHandler<SpanSliderEventArgs>? EndPointChanged;

    /// <summary>The start and end handle reached the same position, so the selected span is zero.</summary>
    public event EventHandler? ScaleZero;

    private double Relative(double v) => Math.Clamp((v - _min) / (_max - _min), 0, 1);

    private void ClampValues()
    {
        _start = Math.Clamp(_start, _min, _max);
        _end = Math.Clamp(_end, _start, _max);
    }

    private void SetStart(double value)
    {
        value = Math.Clamp(value, _min, _end);
        if (Math.Abs(value - _start) < 1e-12) return;
        _start = value;
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        StartPointChanged?.Invoke(this, new SpanSliderEventArgs(Relative(_start), _start));
        if (Math.Abs(_end - _start) < 1e-12) ScaleZero?.Invoke(this, EventArgs.Empty);
    }

    private void SetEnd(double value)
    {
        value = Math.Clamp(value, _start, _max);
        if (Math.Abs(value - _end) < 1e-12) return;
        _end = value;
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        EndPointChanged?.Invoke(this, new SpanSliderEventArgs(Relative(_end), _end));
        if (Math.Abs(_end - _start) < 1e-12) ScaleZero?.Invoke(this, EventArgs.Empty);
    }

    private Rectangle Scale => new(S(16), Height / 2 - S(5), Math.Max(10, Width - S(32)), S(10));

    private float XOf(double value)
    {
        var f = (float)Relative(value);
        if (RightToLeft == RightToLeft.Yes) f = 1 - f;
        return Scale.X + f * Scale.Width;
    }

    private double ValueAtX(int x)
    {
        var f = Math.Clamp((x - Scale.X) / (double)Scale.Width, 0, 1);
        if (RightToLeft == RightToLeft.Yes) f = 1 - f;
        return _min + f * (_max - _min);
    }

    private int HandleAt(Point p)
    {
        var grip = S(11);
        var endNear = Math.Abs(p.X - XOf(_end)) <= grip && p.Y < Height / 2 + S(4);
        var startNear = Math.Abs(p.X - XOf(_start)) <= grip && p.Y >= Height / 2 - S(4);
        if (endNear && startNear) return p.Y < Height / 2 ? 1 : 0;
        return endNear ? 1 : startNear ? 0 : -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        var h = HandleAt(e.Location);
        if (h < 0) h = Math.Abs(e.X - XOf(_start)) <= Math.Abs(e.X - XOf(_end)) && e.Y >= Height / 2 ? 0 : 1;
        _drag = h;
        _active = h;
        Capture = true;
        Move(h, ValueAtX(e.X));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag >= 0) Move(_drag, ValueAtX(e.X));
        else Cursor = HandleAt(e.Location) >= 0 ? Cursors.SizeWE : Cursors.Default;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _drag = -1;
        Capture = false;
    }

    private void Move(int handle, double value)
    {
        if (handle == 0) SetStart(value);
        else SetEnd(value);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End:
                return true;
        }

        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = _step * (e.Shift ? 10 : 1);
        var rtl = RightToLeft == RightToLeft.Yes ? -1 : 1;
        switch (e.KeyCode)
        {
            case Keys.Up: _active = 1; break;
            case Keys.Down: _active = 0; break;
            case Keys.Left: Move(_active, (_active == 0 ? _start : _end) - step * rtl); break;
            case Keys.Right: Move(_active, (_active == 0 ? _start : _end) + step * rtl); break;
            case Keys.Home: Move(_active, _min); break;
            case Keys.End: Move(_active, _max); break;
            default: return;
        }

        e.Handled = true;
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => $"{_start.ToString("0.##", CultureInfo.CurrentCulture)} to {_end.ToString("0.##", CultureInfo.CurrentCulture)}{(_unit.Length > 0 ? " " + _unit : string.Empty)}", name: () => "Time scale");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var surface = Parent?.BackColor ?? c.Surface;
        g.Clear(surface);
        var scale = Scale;
        var scaleColor = _scaleColor.IsEmpty ? Chrome.Blend(c.Surface, c.Border, 0.8) : _scaleColor;
        Chrome.FillRounded(g, scale, scaleColor, scale.Height / 2);
        var x0 = XOf(_start);
        var x1 = XOf(_end);
        var left = Math.Min(x0, x1);
        var right = Math.Max(x0, x1);
        Chrome.FillRounded(g, new Rectangle((int)left, scale.Y, Math.Max(1, (int)(right - left)), scale.Height), Chrome.Blend(c.Primary, c.Surface, 0.35), scale.Height / 2);
        Chrome.DrawRoundedBorder(g, scale, c.Border, scale.Height / 2);

        DrawHandle(g, x1, scale.Y - S(2), true, _endColor.IsEmpty ? c.Primary : _endColor, _active == 1 && Focused);
        DrawHandle(g, x0, scale.Bottom + S(2), false, _startColor.IsEmpty ? c.Success : _startColor, _active == 0 && Focused);
        if (_showValues)
        {
            var unit = _unit.Length > 0 ? " " + _unit : string.Empty;
            Chrome.DrawText(g, _end.ToString("0.##", CultureInfo.CurrentCulture) + unit, Font, new Rectangle((int)x1 - S(40), 0, S(80), scale.Y - S(14)), c.Text, ContentAlignment.MiddleCenter, back: surface);
            Chrome.DrawText(g, _start.ToString("0.##", CultureInfo.CurrentCulture) + unit, Font, new Rectangle((int)x0 - S(40), scale.Bottom + S(14), S(80), Height - scale.Bottom - S(14)), c.Text, ContentAlignment.MiddleCenter, back: surface);
        }
    }

    private void DrawHandle(Graphics g, float x, float y, bool pointsDown, Color color, bool focused)
    {
        var w = S(9);
        var h = S(11);
        var points = pointsDown
            ? new[] { new PointF(x - w, y - h), new PointF(x + w, y - h), new PointF(x, y) }
            : new[] { new PointF(x - w, y + h), new PointF(x + w, y + h), new PointF(x, y) };
        using var brush = new SolidBrush(color);
        using var pen = new Pen(focused ? Colors.FocusRing : Chrome.Blend(color, Color.Black, 0.45), focused ? Math.Max(2f, S(2)) : 1f);
        g.FillPolygon(brush, points);
        g.DrawPolygon(pen, points);
    }
}

/// <summary>
/// A ruler of numbers (highest on the left or top) for choosing a setpoint: the current value is centred under a red line, a target and a pending value are highlighted,
/// and clicking an entry or turning the wheel asks for a new value through <see cref="ValueRequested"/>.
/// </summary>
[DefaultEvent("ValueRequested")]
public class EnterpriseValueStripControl : EnterpriseControlBase
{
    private readonly ValueStripModel _model = new();
    private readonly ValueAnimator _scroll = new();
    private Orientation _orientation = Orientation.Horizontal;
    private int _itemLength = 44;
    private double? _newValue;
    private int _hover = -1;

    public EnterpriseValueStripControl()
    {
        Size = new Size(420, 56);
        AccessibleRole = AccessibleRole.Slider;
        _scroll.Updated += (_, _) => Invalidate();
        _scroll.Jump(_model.IndexOf(_model.Current));
    }

    [DefaultValue(-10.0)]
    public double Minimum
    {
        get => _model.Minimum;
        set { _model.Minimum = value; Reset(); }
    }

    [DefaultValue(10.0)]
    public double Maximum
    {
        get => _model.Maximum;
        set { _model.Maximum = value; Reset(); }
    }

    [DefaultValue(1.0)]
    public double Step
    {
        get => _model.Step;
        set { _model.Step = Math.Max(1e-6, value); Reset(); }
    }

    /// <summary>Positive values are written with a plus sign.</summary>
    [DefaultValue(true)]
    public bool ShowSign
    {
        get => _model.ShowSign;
        set { _model.ShowSign = value; Invalidate(); }
    }

    [DefaultValue(0.0)]
    public double CurrentValue
    {
        get => _model.Current;
        set
        {
            _model.Current = _model.Snap(Math.Clamp(value, _model.Minimum, _model.Maximum));
            _scroll.AnimateTo(_model.IndexOf(_model.Current), 220);
            Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
    }

    /// <summary>Value the process is driven toward; <see langword="null"/> shows no target.</summary>
    [Browsable(false)]
    public double? TargetValue
    {
        get => _model.Target;
        set { _model.Target = value; Invalidate(); }
    }

    /// <summary>Value the operator picked that has not been applied yet.</summary>
    [Browsable(false)]
    public double? NewValue
    {
        get => _newValue;
        set { _newValue = value; Invalidate(); }
    }

    [DefaultValue(Orientation.Horizontal)]
    public Orientation Orientation
    {
        get => _orientation;
        set { _orientation = value; Invalidate(); }
    }

    /// <summary>Size of one entry along the ruler in logical pixels.</summary>
    [DefaultValue(44)]
    public int ItemLength
    {
        get => _itemLength;
        set { _itemLength = Math.Clamp(value, 16, 300); Invalidate(); }
    }

    /// <summary>The operator picked a value (click, Enter on the focused entry or wheel).</summary>
    public event EventHandler<double>? ValueRequested;

    private void Reset()
    {
        _model.Current = Math.Clamp(_model.Current, _model.Minimum, _model.Maximum);
        _scroll.Jump(_model.IndexOf(_model.Current));
        Invalidate();
    }

    private bool Vertical => _orientation == Orientation.Vertical;

    private Rectangle EntryRect(int index)
    {
        var length = S(_itemLength);
        var center = (Vertical ? Height : Width) / 2f;
        var offset = center + (float)((index - _scroll.Value) * length) - length / 2f;
        if (!Vertical && RightToLeft == RightToLeft.Yes) offset = Width - offset - length;
        return Vertical ? new Rectangle(S(2), (int)offset, Width - S(4), length) : new Rectangle((int)offset, S(2), length, Height - S(4));
    }

    private int IndexAt(Point p)
    {
        for (var i = 0; i < _model.Count; i++)
        {
            var r = EntryRect(i);
            if (r.Contains(p)) return i;
        }

        return -1;
    }

    private void Request(double value)
    {
        value = _model.Snap(Math.Clamp(value, _model.Minimum, _model.Maximum));
        _newValue = value;
        Invalidate();
        ValueRequested?.Invoke(this, value);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        var i = IndexAt(e.Location);
        if (e.Button == MouseButtons.Left && i >= 0) Request(_model.ValueAt(i));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var i = IndexAt(e.Location);
        if (i == _hover) return;
        _hover = i;
        Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Request((_newValue ?? _model.Current) + Math.Sign(e.Delta) * _model.Step);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.Enter:
                return true;
        }

        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var basis = _newValue ?? _model.Current;
        var rtl = !Vertical && RightToLeft == RightToLeft.Yes;
        switch (e.KeyCode)
        {
            case Keys.Right: Request(basis + _model.Step * (rtl ? 1 : -1)); break;
            case Keys.Left: Request(basis + _model.Step * (rtl ? -1 : 1)); break;
            case Keys.Down: Request(basis - _model.Step); break;
            case Keys.Up: Request(basis + _model.Step); break;
            case Keys.Home: Request(_model.Maximum); break;
            case Keys.End: Request(_model.Minimum); break;
            case Keys.Enter when _newValue != null: ValueRequested?.Invoke(this, _newValue.Value); break;
            default: return;
        }

        e.Handled = true;
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => _model.Format(_model.Current), name: () => "Setpoint ruler");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var surface = Parent?.BackColor ?? c.Surface;
        g.Clear(surface);
        var radius = Chrome.Radius;
        Chrome.FillRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), Chrome.Blend(c.Surface, c.Alt, 0.8), radius);
        var state = g.Save();
        g.IntersectClip(new Rectangle(1, 1, Width - 2, Height - 2));
        var targetIndex = _model.Target is { } t ? _model.IndexOf(t) : -1;
        var newIndex = _newValue is { } n ? _model.IndexOf(n) : -1;
        var plain = Chrome.Blend(c.Surface, c.Alt, 0.8);
        var backs = new Color[_model.Count];
        for (var i = 0; i < _model.Count; i++)
        {
            var r = EntryRect(i);
            backs[i] = i == newIndex ? c.Primary : i == targetIndex ? Chrome.Blend(c.Surface, c.Primary, 0.3) : i == _hover ? c.HoverBack : Color.Empty;
            if (r.Right < 0 || r.X > Width || r.Bottom < 0 || r.Y > Height || backs[i].IsEmpty) continue;
            Chrome.FillRounded(g, Rectangle.Inflate(r, -S(1), -S(2)), backs[i], Math.Max(2, radius - 1));
        }

        using (var marker = new Pen(Color.FromArgb(225, 40, 40), Math.Max(2f, S(2))))
        {
            var tip = S(11);
            if (Vertical)
            {
                g.DrawLine(marker, S(3), Height / 2, S(3) + tip, Height / 2);
                g.DrawLine(marker, Width - S(3) - tip, Height / 2, Width - S(3), Height / 2);
            }
            else
            {
                g.DrawLine(marker, Width / 2, S(3), Width / 2, S(3) + tip);
                g.DrawLine(marker, Width / 2, Height - S(3) - tip, Width / 2, Height - S(3));
            }
        }

        for (var i = 0; i < _model.Count; i++)
        {
            var r = EntryRect(i);
            if (r.Right < 0 || r.X > Width || r.Bottom < 0 || r.Y > Height) continue;
            var back = backs[i].IsEmpty ? plain : backs[i];
            var fore = i == newIndex ? c.PrimaryText : c.Text;
            Chrome.DrawText(g, _model.Format(_model.ValueAt(i)), i == _model.IndexOf(_model.Current) ? BoldFont : Font, r, Enabled ? fore : c.Disabled, ContentAlignment.MiddleCenter, rightToLeft: RightToLeft, back: back);
            using var tick = new Pen(Color.FromArgb(90, c.Border));
            if (Vertical) g.DrawLine(tick, r.X + S(4), r.Bottom - 1, r.Right - S(4), r.Bottom - 1);
            else g.DrawLine(tick, r.Right - 1, r.Y + S(6), r.Right - 1, r.Bottom - S(6));
        }

        g.Restore(state);
        Chrome.DrawRoundedBorder(g, new Rectangle(0, 0, Width, Height), c.Border, radius);
        if (Focused) Chrome.DrawFocusRing(g, new Rectangle(0, 0, Width, Height), c, radius);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _scroll.Dispose();
        base.Dispose(disposing);
    }
}
