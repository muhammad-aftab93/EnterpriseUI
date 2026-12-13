using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using EnterpriseUI.Theming;

namespace EnterpriseUI.WinForms;

/// <summary>Accumulates typed characters for type-ahead search; the prefix restarts after a short pause.</summary>
internal sealed class TypeAheadBuffer
{
    private string _text = string.Empty;
    private long _at;

    /// <summary>True while a typed prefix is still being built, so a space belongs to the search.</summary>
    public bool Active => _text.Length > 0 && (Stopwatch.GetTimestamp() - _at) * 1000d / Stopwatch.Frequency <= 800;

    /// <summary>Returns the prefix to search for, or null when the character is not searchable.</summary>
    public string? Append(char ch)
    {
        if (char.IsControl(ch) || (ch == ' ' && _text.Length == 0)) return null;
        var now = Stopwatch.GetTimestamp();
        if (_text.Length > 0 && (now - _at) * 1000d / Stopwatch.Frequency > 800) _text = string.Empty;
        _at = now;
        return _text += ch;
    }
}

/// <summary>Shared right-to-left geometry helpers for painted data controls.</summary>
internal static class DataRtl
{
    public static bool IsRtl(Control control) => control.RightToLeft == RightToLeft.Yes;

    /// <summary>Mirrors a rectangle inside the horizontal span [left, right).</summary>
    public static Rectangle Mirror(Rectangle r, int left, int right) => new(left + right - r.Right, r.Y, r.Width, r.Height);

    /// <summary>Mirrors an x coordinate inside the horizontal span [left, right); applying it twice returns the input.</summary>
    public static int MirrorX(int x, int left, int right) => left + right - x;
}

/// <summary>Thin themed scroll bar: tinted track and a rounded thumb that darkens on hover and while dragged.</summary>
public sealed class EnterpriseScrollBar : Control
{
    private int _minimum;
    private int _maximum = 100;
    private int _largeChange = 10;
    private int _smallChange = 1;
    private int _value;
    private bool _thumbHover;
    private bool _dragging;
    private int _dragOffset;
    private ControlColors _colors = ControlColors.FromTheme(EnterpriseUI.Theming.ThemeManager.Instance.CurrentTheme);

    public EnterpriseScrollBar() : this(Orientation.Vertical)
    {
    }

    public EnterpriseScrollBar(Orientation orientation)
    {
        Orientation = orientation;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.ScrollBar;
        AccessibleName = orientation == Orientation.Vertical ? "Vertical scroll bar" : "Horizontal scroll bar";
    }

    public Orientation Orientation { get; }

    public int Minimum { get => _minimum; set { _minimum = value; Clamp(); Invalidate(); } }
    public int Maximum { get => _maximum; set { _maximum = value; Clamp(); Invalidate(); } }
    public int LargeChange { get => _largeChange; set { _largeChange = Math.Max(1, value); Clamp(); Invalidate(); } }
    public int SmallChange { get => _smallChange; set => _smallChange = Math.Max(1, value); }

    /// <summary>Largest reachable value, as for the standard scroll bar.</summary>
    public int MaxValue => Math.Max(_minimum, _maximum - _largeChange + 1);

    public int Value
    {
        get => _value;
        set
        {
            value = Math.Clamp(value, _minimum, MaxValue);
            if (value == _value) return;
            _value = value;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? ValueChanged;

    protected override bool IsInputKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        return key is Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown ||
            (Vertical ? key is Keys.Up or Keys.Down : key is Keys.Left or Keys.Right) || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var delta = e.KeyCode switch
        {
            Keys.Home => _minimum - _value,
            Keys.End => MaxValue - _value,
            Keys.PageUp => -_largeChange,
            Keys.PageDown => _largeChange,
            Keys.Up when Vertical => -_smallChange,
            Keys.Down when Vertical => _smallChange,
            Keys.Left when !Vertical => IsRtl ? _smallChange : -_smallChange,
            Keys.Right when !Vertical => IsRtl ? -_smallChange : _smallChange,
            _ => 0
        };
        if (delta == 0) return;
        Value = (int)Math.Clamp((long)_value + delta, _minimum, MaxValue);
        e.Handled = true;
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ScrollBarAccessibleObject(this);

    private sealed class ScrollBarAccessibleObject : ControlAccessibleObject
    {
        private readonly EnterpriseScrollBar _owner;

        public ScrollBarAccessibleObject(EnterpriseScrollBar owner) : base(owner) => _owner = owner;

        public override AccessibleRole Role => AccessibleRole.ScrollBar;
        public override string? Name { get => _owner.AccessibleName; set => _owner.AccessibleName = value; }
        public override string? Description => $"{_owner.Orientation} scroll bar, {_owner.Minimum} to {_owner.MaxValue}";
        public override string? Value
        {
            get => _owner.Value.ToString(System.Globalization.CultureInfo.CurrentCulture);
            set
            {
                if (int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.CurrentCulture, out var parsed))
                    _owner.Value = parsed;
            }
        }
    }

    public void ApplyColors(ControlColors colors)
    {
        _colors = colors;
        Invalidate();
    }

    private bool Vertical => Orientation == Orientation.Vertical;

    // Only the horizontal bar mirrors: value 0 sits at the right edge in RTL.
    private bool IsRtl => !Vertical && DataRtl.IsRtl(this);

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        Invalidate();
    }

    private int TrackLength => Math.Max(1, Vertical ? Height : Width);

    private int Scaled(int logical) => (int)Math.Round(logical * DeviceDpi / 96d);

    /// <summary>Thumb rectangle as painted and hit-tested (mirrored for a right-to-left horizontal bar).</summary>
    private Rectangle ThumbRect()
    {
        var thumb = ThumbRectLtr();
        return IsRtl ? DataRtl.Mirror(thumb, 0, Width) : thumb;
    }

    private int LtrX(int x) => IsRtl ? DataRtl.MirrorX(x, 0, Width) : x;

    private Rectangle ThumbRectLtr()
    {
        var range = Math.Max(1, _maximum - _minimum + 1);
        var margin = Scaled(2);
        var minThumb = Scaled(24);
        var track = TrackLength - margin * 2;
        var length = Math.Clamp((int)Math.Round(track * Math.Min(1d, _largeChange / (double)range)), Math.Min(minThumb, track), Math.Max(minThumb, track));
        var scrollable = Math.Max(1, MaxValue - _minimum);
        var offset = (int)Math.Round((track - length) * ((_value - _minimum) / (double)scrollable));
        var thickness = Math.Max(3, (Vertical ? Width : Height) - margin * 2);
        return Vertical ? new Rectangle(margin, margin + offset, thickness, length) : new Rectangle(margin + offset, margin, length, thickness);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var shape = _colors.HighContrast ? ScrollbarShape.Square : Chrome.Style.Scrollbar;
        g.Clear(shape == ScrollbarShape.Thin ? _colors.Surface : Chrome.Blend(_colors.Surface, _colors.Alt, 0.7));
        if (MaxValue <= _minimum) return;

        var thumb = ThumbRect();
        var color = _dragging ? _colors.Primary : _thumbHover ? Chrome.Blend(_colors.Muted, _colors.Primary, 0.4) : Chrome.Blend(_colors.Surface, _colors.Muted, _colors.HighContrast ? 1 : 0.55);
        if (shape == ScrollbarShape.Thin)
        {
            var thin = Math.Max(3, Scaled(_thumbHover || _dragging ? 6 : 4));
            thumb = Vertical
                ? new Rectangle(thumb.X + (thumb.Width - thin) / 2, thumb.Y, thin, thumb.Height)
                : new Rectangle(thumb.X, thumb.Y + (thumb.Height - thin) / 2, thumb.Width, thin);
        }

        Chrome.FillRounded(g, thumb, color, shape == ScrollbarShape.Square ? 0 : Math.Min(thumb.Width, thumb.Height) / 2);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            var thumb = ThumbRectLtr();
            var margin = Scaled(2);
            var track = TrackLength - margin * 2 - (Vertical ? thumb.Height : thumb.Width);
            var position = (Vertical ? e.Y : LtrX(e.X)) - _dragOffset - margin;
            if (track > 0) Value = _minimum + (int)Math.Round(Math.Clamp(position / (double)track, 0, 1) * (MaxValue - _minimum));
            return;
        }

        var hover = ThumbRect().Contains(e.Location);
        if (hover != _thumbHover)
        {
            _thumbHover = hover;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || MaxValue <= _minimum) return;
        Focus();

        var thumb = ThumbRectLtr();
        var ltr = new Point(LtrX(e.X), e.Y);
        if (thumb.Contains(ltr))
        {
            _dragging = true;
            _dragOffset = Vertical ? e.Y - thumb.Y : ltr.X - thumb.X;
            Capture = true;
            Invalidate();
            return;
        }

        var before = Vertical ? e.Y < thumb.Y : ltr.X < thumb.X;
        Value += before ? -_largeChange : _largeChange;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_thumbHover) { _thumbHover = false; Invalidate(); }
    }

    private void Clamp()
    {
        var clamped = Math.Clamp(_value, _minimum, MaxValue);
        if (clamped != _value)
        {
            _value = clamped;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}

/// <summary>Base of controls whose content can be larger than the view: themed scroll bars, wheel handling and scroll-into-view.</summary>
public abstract class EnterpriseScrollableControl : EnterpriseControlBase
{
    private readonly EnterpriseScrollBar _vertical = new(Orientation.Vertical) { Visible = false, TabStop = false };
    private readonly EnterpriseScrollBar _horizontal = new(Orientation.Horizontal) { Visible = false, TabStop = false };
    private bool _updating;
    private int _wheelRemainder;

    protected EnterpriseScrollableControl()
    {
        _vertical.ValueChanged += (_, _) => { if (!_updating) OnScrolled(); };
        _horizontal.ValueChanged += (_, _) => { if (!_updating) OnScrolled(); };
        Controls.Add(_vertical);
        Controls.Add(_horizontal);
        _vertical.ApplyColors(Colors);
        _horizontal.ApplyColors(Colors);
    }

    /// <summary>Full size of the content in pixels.</summary>
    protected abstract Size ContentSize { get; }

    protected int ScrollBarSize => S(12);
    protected virtual int LineHeight => S(24);
    public int ScrollY => _vertical.Visible ? _vertical.Value : 0;
    public int ScrollX => _horizontal.Visible ? _horizontal.Value : 0;

    /// <summary>Area of the content view: inside the frame and clear of the visible scroll bars (the vertical bar is on the left in RTL).</summary>
    protected Rectangle ViewPort
    {
        get
        {
            var inner = InnerBounds;
            var barX = _vertical.Visible && IsRtl ? ScrollBarSize : 0;
            return new Rectangle(inner.X + barX, inner.Y, Math.Max(0, inner.Width - (_vertical.Visible ? ScrollBarSize : 0)), Math.Max(0, inner.Height - (_horizontal.Visible ? ScrollBarSize : 0)));
        }
    }

    /// <summary>True when the control (resolved through its parents) lays out right to left.</summary>
    protected bool IsRtl => DataRtl.IsRtl(this);

    /// <summary>Mirrors a rectangle across the view port in RTL; unchanged in LTR. Applying it twice returns the input.</summary>
    protected Rectangle MirrorInView(Rectangle r)
    {
        if (!IsRtl) return r;
        var view = ViewPort;
        return DataRtl.Mirror(r, view.X, view.Right);
    }

    /// <summary>Mirrors an x coordinate across the view port in RTL; unchanged in LTR.</summary>
    protected int MirrorXInView(int x)
    {
        if (!IsRtl) return x;
        var view = ViewPort;
        return DataRtl.MirrorX(x, view.X, view.Right);
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        UpdateScrollBars();
    }

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        _vertical.ApplyColors(Colors);
        _horizontal.ApplyColors(Colors);
    }

    protected virtual void OnScrolled() => Invalidate();

    /// <summary>Recomputes scroll ranges; call whenever the content size or the control size changes.</summary>
    protected void UpdateScrollBars()
    {
        if (Width <= 0 || Height <= 0) return;
        _updating = true;
        try
        {
            var content = ContentSize;
            var inner = InnerBounds;
            bool needV = false, needH = false;
            for (var pass = 0; pass < 2; pass++)
            {
                needV = content.Height > inner.Height - (needH ? ScrollBarSize : 0);
                needH = content.Width > inner.Width - (needV ? ScrollBarSize : 0);
            }

            _vertical.Visible = needV;
            _horizontal.Visible = needH;
            var view = ViewPort;

            if (needV)
            {
                _vertical.SetBounds(IsRtl ? inner.X : inner.Right - ScrollBarSize, inner.Y, ScrollBarSize, view.Height);
                _vertical.Minimum = 0;
                _vertical.Maximum = Math.Max(0, content.Height - 1);
                _vertical.LargeChange = Math.Max(1, view.Height);
                _vertical.SmallChange = LineHeight;
            }
            else
            {
                _vertical.Value = 0;
            }

            if (needH)
            {
                _horizontal.SetBounds(view.X, inner.Bottom - ScrollBarSize, view.Width, ScrollBarSize);
                _horizontal.Minimum = 0;
                _horizontal.Maximum = Math.Max(0, content.Width - 1);
                _horizontal.LargeChange = Math.Max(1, view.Width);
                _horizontal.SmallChange = S(24);
            }
            else
            {
                _horizontal.Value = 0;
            }
        }
        finally
        {
            _updating = false;
        }

        Invalidate();
    }

    public void ScrollTo(int x, int y)
    {
        if (_horizontal.Visible) _horizontal.Value = x;
        if (_vertical.Visible) _vertical.Value = y;
    }

    /// <summary>Scrolls minimally so the rectangle (in content coordinates) is inside the view.</summary>
    protected void EnsureVisible(Rectangle content)
    {
        var view = ViewPort;
        if (_vertical.Visible)
        {
            if (content.Top < _vertical.Value) _vertical.Value = content.Top;
            else if (content.Bottom > _vertical.Value + view.Height) _vertical.Value = content.Bottom - view.Height;
        }

        if (_horizontal.Visible)
        {
            if (content.Left < _horizontal.Value) _horizontal.Value = content.Left;
            else if (content.Right > _horizontal.Value + view.Width) _horizontal.Value = content.Right - view.Width;
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        var lines = Math.Max(1, SystemInformation.MouseWheelScrollLines);
        _wheelRemainder += e.Delta;
        var notches = _wheelRemainder / 120;
        if (notches == 0) return;
        _wheelRemainder -= notches * 120;
        var delta = -notches * lines * LineHeight;
        if ((ModifierKeys & Keys.Shift) == Keys.Shift && _horizontal.Visible) _horizontal.Value += delta;
        else if (_vertical.Visible) _vertical.Value += delta;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateScrollBars();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateScrollBars();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        UpdateScrollBars();
    }
}
