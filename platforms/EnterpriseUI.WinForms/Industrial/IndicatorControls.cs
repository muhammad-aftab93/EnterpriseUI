using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

public enum ColorStripAlignment { Bottom, Top, Left, Right, CenterHorizontal, CenterVertical }

/// <summary>A solid coloured strip along one edge or through the centre; marks a row, a state or a section in dense industrial screens.</summary>
public class EnterpriseColorStripControl : EnterpriseControlBase
{
    private Color _color = Color.Empty;
    private int _lineWidth = 3;
    private ColorStripAlignment _alignment = ColorStripAlignment.Bottom;

    public EnterpriseColorStripControl()
    {
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Size = new Size(120, 12);
        AccessibleRole = AccessibleRole.Graphic;
    }

    /// <summary>Colour of the strip; empty uses the accent colour of the theme.</summary>
    public Color IndicatorColor
    {
        get => _color;
        set { _color = value; Invalidate(); }
    }

    private bool ShouldSerializeIndicatorColor() => !_color.IsEmpty;
    private void ResetIndicatorColor() => IndicatorColor = Color.Empty;

    [DefaultValue(3)]
    public int LineWidth
    {
        get => _lineWidth;
        set { _lineWidth = Math.Clamp(value, 1, 64); Invalidate(); }
    }

    [DefaultValue(ColorStripAlignment.Bottom)]
    public ColorStripAlignment LineAlignment
    {
        get => _alignment;
        set { _alignment = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        var color = _color.IsEmpty ? Colors.Primary : _color;
        if (!Enabled) color = Chrome.Blend(color, Colors.Surface, 0.6);
        var w = Math.Min(S(_lineWidth), Math.Max(Width, Height));
        var r = _alignment switch
        {
            ColorStripAlignment.Top => new Rectangle(0, 0, Width, w),
            ColorStripAlignment.Left => new Rectangle(0, 0, w, Height),
            ColorStripAlignment.Right => new Rectangle(Width - w, 0, w, Height),
            ColorStripAlignment.CenterHorizontal => new Rectangle(0, (Height - w) / 2, Width, w),
            ColorStripAlignment.CenterVertical => new Rectangle((Width - w) / 2, 0, w, Height),
            _ => new Rectangle(0, Height - w, Width, w)
        };
        using var brush = new SolidBrush(color);
        g.FillRectangle(brush, r);
    }
}

/// <summary>A lamp with a caption that shows whether a mode or signal is active; the lamp can blink while active.</summary>
public class EnterpriseStatusLampControl : EnterpriseControlBase
{
    private readonly System.Windows.Forms.Timer _blink = new() { Interval = 500 };
    private bool _active;
    private bool _blinkOn = true;
    private bool _blinking;
    private Color _activeColor = Color.Empty;
    private Color _inactiveColor = Color.Empty;
    private int _lampSize = 20;
    private string _text = string.Empty;
    private bool _textOnLeft;

    public EnterpriseStatusLampControl()
    {
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Size = new Size(160, 28);
        AccessibleRole = AccessibleRole.StaticText;
        _blink.Tick += (_, _) =>
        {
            _blinkOn = !_blinkOn;
            Invalidate();
        };
    }

    [DefaultValue(false)]
    public bool IsLit
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            UpdateBlink();
            Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            ActiveChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Lamp colour while active; empty uses the danger colour of the theme.</summary>
    public Color ActiveColor
    {
        get => _activeColor;
        set { _activeColor = value; Invalidate(); }
    }

    /// <summary>Lamp colour while inactive; empty uses a dark tone of the success colour.</summary>
    public Color InactiveColor
    {
        get => _inactiveColor;
        set { _inactiveColor = value; Invalidate(); }
    }

    private bool ShouldSerializeActiveColor() => !_activeColor.IsEmpty;
    private void ResetActiveColor() => ActiveColor = Color.Empty;
    private bool ShouldSerializeInactiveColor() => !_inactiveColor.IsEmpty;
    private void ResetInactiveColor() => InactiveColor = Color.Empty;

    [DefaultValue(20)]
    public int LampSize
    {
        get => _lampSize;
        set { _lampSize = Math.Clamp(value, 8, 96); Invalidate(); }
    }

    [DefaultValue("")]
    [Localizable(true)]
    public override string Text
    {
        get => _text;
        set { _text = value ?? string.Empty; Invalidate(); }
    }

    [DefaultValue(false)]
    public bool TextOnLeft
    {
        get => _textOnLeft;
        set { _textOnLeft = value; Invalidate(); }
    }

    /// <summary>The lamp flashes while it is active.</summary>
    [DefaultValue(false)]
    public bool Blink
    {
        get => _blinking;
        set { _blinking = value; UpdateBlink(); Invalidate(); }
    }

    public event EventHandler? ActiveChanged;

    private void UpdateBlink()
    {
        var run = _blinking && _active && SystemInformation.UIEffectsEnabled;
        _blink.Enabled = run;
        if (!run) _blinkOn = true;
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => _active ? "On" : "Off", name: () => _text);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        var c = Colors;
        var d = Math.Min(S(_lampSize), Math.Min(Height - 2, Width - 2));
        var lamp = new Rectangle(_textOnLeft ? Width - d - 1 : 1, (Height - d) / 2, d, d);
        var on = _active && _blinkOn;
        var baseColor = _active ? (_activeColor.IsEmpty ? c.Danger : _activeColor) : (_inactiveColor.IsEmpty ? Chrome.Blend(c.Success, Color.Black, 0.6) : _inactiveColor);
        if (!on && _active) baseColor = Chrome.Blend(baseColor, c.Surface, 0.65);
        if (!Enabled) baseColor = Chrome.Blend(baseColor, c.Surface, 0.7);
        if (on && !c.HighContrast)
        {
            using var glow = new GraphicsPath();
            glow.AddEllipse(Rectangle.Inflate(lamp, d / 3, d / 3));
            using var glowBrush = new PathGradientBrush(glow) { CenterColor = Color.FromArgb(90, baseColor), SurroundColors = new[] { Color.FromArgb(0, baseColor) } };
            g.FillPath(glowBrush, glow);
        }

        using (var fill = new SolidBrush(baseColor)) g.FillEllipse(fill, lamp);
        if (!c.HighContrast)
        {
            var shine = new Rectangle(lamp.X + d / 6, lamp.Y + d / 8, d * 2 / 3, d / 2);
            using var shineBrush = new LinearGradientBrush(shine, Color.FromArgb(on ? 140 : 50, Color.White), Color.FromArgb(0, Color.White), LinearGradientMode.Vertical);
            g.FillEllipse(shineBrush, shine);
        }

        using (var pen = new Pen(c.HighContrast ? c.Text : Chrome.Blend(baseColor, Color.Black, 0.55))) g.DrawEllipse(pen, lamp.X, lamp.Y, lamp.Width - 1, lamp.Height - 1);
        if (_text.Length == 0) return;
        var text = _textOnLeft ? new Rectangle(0, 0, Width - d - S(8), Height) : new Rectangle(d + S(8), 0, Width - d - S(8), Height);
        Chrome.DrawText(g, _text, Font, text, Enabled ? c.Text : c.Disabled, _textOnLeft ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: Parent?.BackColor ?? c.Surface);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _blink.Dispose();
        base.Dispose(disposing);
    }
}

public enum IndicatorDirection { None, Forward, Backward }

/// <summary>An arrow that travels across the control to show the direction of a movement (a conveyor, a carriage); it keeps running a moment after it is stopped so the arrow leaves cleanly.</summary>
public class EnterpriseDirectionIndicatorControl : EnterpriseControlBase
{
    private readonly System.Windows.Forms.Timer _step = new() { Interval = 100 };
    private readonly System.Windows.Forms.Timer _stopTimer = new() { Interval = 250 };
    private IndicatorDirection _direction = IndicatorDirection.Forward;
    private double _position;
    private bool _running;
    private double _speed = 0.04;

    public EnterpriseDirectionIndicatorControl()
    {
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Size = new Size(120, 36);
        AccessibleRole = AccessibleRole.Animation;
        _step.Tick += (_, _) =>
        {
            _position = (_position + _speed) % 1.0;
            Invalidate();
        };
        _stopTimer.Tick += (_, _) =>
        {
            _stopTimer.Stop();
            _step.Stop();
            _running = false;
            Invalidate();
            RunningChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    [DefaultValue(IndicatorDirection.Forward)]
    public IndicatorDirection ArrowDirection
    {
        get => _direction;
        set { _direction = value; Invalidate(); }
    }

    /// <summary>Distance the arrow moves per tick as a fraction of the control (0.01 to 0.5).</summary>
    [DefaultValue(0.04)]
    public double Speed
    {
        get => _speed;
        set => _speed = Math.Clamp(value, 0.01, 0.5);
    }

    [Browsable(false)]
    public bool IsRunning => _running;

    public event EventHandler? RunningChanged;

    public void Start()
    {
        _stopTimer.Stop();
        if (_running && _step.Enabled) return;
        _running = true;
        if (SystemInformation.UIEffectsEnabled) _step.Start();
        RunningChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    /// <summary>Stops the movement after a short delay.</summary>
    public void Stop()
    {
        if (!_running) return;
        _stopTimer.Stop();
        _stopTimer.Start();
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => _running ? _direction.ToString() : "Stopped", name: () => "Direction");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        if (_direction == IndicatorDirection.None || Width < 8 || Height < 8) return;
        var c = Colors;
        var arrowW = Width * 0.7f;
        var arrowH = Height * 0.6f;
        var top = (Height - arrowH) / 2f;
        var fill = Enabled ? (_running ? c.Primary : Chrome.Blend(c.Primary, c.Surface, 0.55)) : c.Disabled;
        var line = Chrome.Blend(fill, Color.Black, 0.45);
        var travel = Width + arrowW;
        var t = (float)(_running ? _position : 0.3);
        var forward = _direction == IndicatorDirection.Forward != (RightToLeft == RightToLeft.Yes);
        var x = forward ? -arrowW + t * travel : Width - t * travel;
        DrawArrow(g, x, top, arrowW, arrowH, forward, fill, line);
    }

    private void DrawArrow(Graphics g, float x, float y, float w, float h, bool forward, Color fill, Color line)
    {
        var head = w * 0.38f;
        var shaftTop = y + h * 0.28f;
        var shaftBottom = y + h * 0.72f;
        PointF[] points = forward
            ? new[] { new PointF(x, shaftTop), new PointF(x + w - head, shaftTop), new PointF(x + w - head, y), new PointF(x + w, y + h / 2), new PointF(x + w - head, y + h), new PointF(x + w - head, shaftBottom), new PointF(x, shaftBottom) }
            : new[] { new PointF(x + w, shaftTop), new PointF(x + head, shaftTop), new PointF(x + head, y), new PointF(x, y + h / 2), new PointF(x + head, y + h), new PointF(x + head, shaftBottom), new PointF(x + w, shaftBottom) };
        using var brush = new SolidBrush(fill);
        using var pen = new Pen(line, Math.Max(1f, S(1))) { LineJoin = LineJoin.Round };
        g.FillPolygon(brush, points);
        g.DrawPolygon(pen, points);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _step.Dispose();
            _stopTimer.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Remaining time as a number above a row of blocks; the blocks and the number turn to the alarm colour when little time is left.</summary>
public class EnterpriseCountdownBarControl : EnterpriseControlBase
{
    private readonly CountdownBarModel _model = new();
    private int _gap = 2;
    private Color _normalColor = Color.Empty;
    private Color _alarmColor = Color.Empty;

    public EnterpriseCountdownBarControl()
    {
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Size = new Size(220, 64);
        AccessibleRole = AccessibleRole.ProgressBar;
    }

    /// <summary>Remaining time in seconds; negative values become zero.</summary>
    [DefaultValue(66)]
    public int Seconds
    {
        get => _model.Seconds;
        set
        {
            var v = Math.Max(0, value);
            if (v == _model.Seconds) return;
            _model.Seconds = v;
            Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
    }

    [DefaultValue(30)]
    public int BlockCount
    {
        get => _model.BlockCount;
        set { _model.BlockCount = Math.Clamp(value, 1, 200); Invalidate(); }
    }

    [DefaultValue(2)]
    public int SecondsPerBlock
    {
        get => _model.SecondsPerBlock;
        set { _model.SecondsPerBlock = Math.Clamp(value, 1, 3600); Invalidate(); }
    }

    /// <summary>The bar uses the alarm colour at or below this many seconds.</summary>
    [DefaultValue(20)]
    public int AlarmSeconds
    {
        get => _model.AlarmSeconds;
        set { _model.AlarmSeconds = Math.Max(0, value); Invalidate(); }
    }

    /// <summary>Space between the number and the blocks in logical pixels; limited so the blocks keep at least a quarter of the height.</summary>
    [DefaultValue(2)]
    public int NumberGap
    {
        get => _gap;
        set { _gap = Math.Clamp(value, 0, 64); Invalidate(); }
    }

    public Color NormalColor
    {
        get => _normalColor;
        set { _normalColor = value; Invalidate(); }
    }

    public Color AlarmColor
    {
        get => _alarmColor;
        set { _alarmColor = value; Invalidate(); }
    }

    private bool ShouldSerializeNormalColor() => !_normalColor.IsEmpty;
    private void ResetNormalColor() => NormalColor = Color.Empty;
    private bool ShouldSerializeAlarmColor() => !_alarmColor.IsEmpty;
    private void ResetAlarmColor() => AlarmColor = Color.Empty;

    [Browsable(false)]
    public bool IsAlarm => _model.IsAlarm;

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => $"{_model.Seconds} s remaining{(_model.IsAlarm ? ", alarm" : string.Empty)}", name: () => "Remaining time");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        var c = Colors;
        var color = _model.IsAlarm ? (_alarmColor.IsEmpty ? c.Danger : _alarmColor) : (_normalColor.IsEmpty ? c.Primary : _normalColor);
        var digits = _model.Seconds.ToString(CultureInfo.InvariantCulture).Length;
        var size = digits <= 2 ? 1.9f : digits == 3 ? 1.5f : 1.2f;
        using var numberFont = new Font(Font.FontFamily, Font.SizeInPoints * size, FontStyle.Bold);
        var numberHeight = numberFont.Height;
        var gap = Math.Min(S(_gap), Math.Max(0, Height - numberHeight - Height / 4));
        var blocksTop = Math.Min(Height - Math.Max(4, Height / 4), numberHeight + gap);
        Chrome.DrawText(g, _model.Seconds.ToString(CultureInfo.CurrentCulture), numberFont, new Rectangle(0, 0, Width, numberHeight), color, ContentAlignment.MiddleCenter, back: Parent?.BackColor ?? c.Surface);
        var count = _model.BlockCount;
        var blocks = new Rectangle(1, blocksTop, Width - 2, Math.Max(2, Height - blocksTop - 1));
        var pitch = blocks.Width / (float)count;
        var inset = Math.Max(1f, pitch * 0.12f);
        var lit = _model.LitBlocks;
        var off = Chrome.Blend(c.Surface, c.Border, 0.6);
        for (var i = 0; i < count; i++)
        {
            var index = RightToLeft == RightToLeft.Yes ? count - 1 - i : i;
            var r = new RectangleF(blocks.X + index * pitch + inset, blocks.Y, Math.Max(1f, pitch - inset * 2), blocks.Height);
            using var brush = new SolidBrush(i < lit ? color : off);
            g.FillRectangle(brush, r);
        }
    }
}

/// <summary>Vertical colour scale for a thermal image or any value map: a palette between the shown limits, labels and an optional marker for a chosen value.</summary>
public class EnterprisePaletteScaleControl : EnterpriseControlBase
{
    private ThermalPalette _palette = ThermalPalette.Normal;
    private double _minShown = 550;
    private double _maxShown = 650;
    private double? _chosen;
    private bool _highDynamic;
    private int _labelCount = 5;
    private string _unit = "°";
    private double? _hover;

    public EnterprisePaletteScaleControl()
    {
        Size = new Size(76, 240);
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.Graphic;
    }

    [Browsable(false)]
    public ThermalPalette Palette
    {
        get => _highDynamic ? ThermalPalette.HighDynamic : _palette;
        set { _palette = value ?? ThermalPalette.Normal; Invalidate(); }
    }

    /// <summary>Uses the wide palette instead of the normal one.</summary>
    [DefaultValue(false)]
    public bool HighDynamicColorMode
    {
        get => _highDynamic;
        set { _highDynamic = value; Invalidate(); }
    }

    [DefaultValue(550.0)]
    public double MinShownValue
    {
        get => _minShown;
        set { _minShown = value; Invalidate(); }
    }

    [DefaultValue(650.0)]
    public double MaxShownValue
    {
        get => _maxShown;
        set { _maxShown = value; Invalidate(); }
    }

    /// <summary>Value marked with a red line; <see langword="null"/> hides the marker.</summary>
    [Browsable(false)]
    public double? ChosenValue
    {
        get => _chosen;
        set { _chosen = value; Invalidate(); }
    }

    [DefaultValue(5)]
    public int LabelCount
    {
        get => _labelCount;
        set { _labelCount = Math.Clamp(value, 2, 20); Invalidate(); }
    }

    [DefaultValue("°")]
    public string Unit
    {
        get => _unit;
        set { _unit = value ?? string.Empty; Invalidate(); }
    }

    /// <summary>Raised when the pointer moves over the scale; the value under the pointer.</summary>
    public event EventHandler<double>? ValueHovered;

    private Rectangle Bar => new(S(6), S(18), Math.Max(S(10), Width / 3 - S(6)), Math.Max(10, Height - S(36)));

    private double ValueAtY(int y) => _minShown + (1 - Math.Clamp((y - Bar.Y) / (double)Math.Max(1, Bar.Height), 0, 1)) * (_maxShown - _minShown);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var bar = Bar;
        if (e.Y < bar.Y || e.Y > bar.Bottom) { if (_hover != null) { _hover = null; Invalidate(); } return; }
        _hover = ValueAtY(e.Y);
        ValueHovered?.Invoke(this, _hover.Value);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = null;
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => $"{_minShown:0.#} to {_maxShown:0.#}{(_chosen is { } v ? $", marked {v:0.#}" : string.Empty)}", name: () => "Colour scale");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        var c = Colors;
        var palette = Palette;
        var bar = Bar;
        var range = _maxShown - _minShown;
        if (range <= 0 || bar.Height < 4) return;
        var dark = Chrome.Blend(c.Surface, Color.Black, 0.78);
        for (var y = 0; y < bar.Height; y++)
        {
            var value = _maxShown - range * y / Math.Max(1, bar.Height - 1);
            var color = value < palette.Minimum ? Chrome.Blend(Color.FromArgb(palette.ColorAt(palette.Minimum)), dark, Math.Clamp((palette.Minimum - value) / Math.Max(1, palette.Minimum - _minShown), 0, 1))
                : value > palette.Maximum ? Chrome.Blend(Color.FromArgb(palette.ColorAt(palette.Maximum)), dark, Math.Clamp((value - palette.Maximum) / Math.Max(1, _maxShown - palette.Maximum), 0, 1))
                : Color.FromArgb(palette.ColorAt(value));
            using var pen = new Pen(color);
            g.DrawLine(pen, bar.X, bar.Y + y, bar.Right - 1, bar.Y + y);
        }

        using (var border = new Pen(c.Border)) g.DrawRectangle(border, bar.X, bar.Y, bar.Width - 1, bar.Height - 1);
        var small = Font;
        var labelX = bar.Right + S(6);
        foreach (var value in PaletteScaleMath.Labels(_minShown, _maxShown, _labelCount))
        {
            var y = bar.Bottom - 1 - (int)((value - _minShown) / range * (bar.Height - 1));
            using var tick = new Pen(c.Muted);
            g.DrawLine(tick, bar.Right, y, bar.Right + S(4), y);
            Chrome.DrawText(g, value.ToString("0.#", CultureInfo.CurrentCulture) + _unit, small, new Rectangle(labelX, y - small.Height / 2, Width - labelX, small.Height), c.Text, back: Parent?.BackColor ?? c.Surface);
        }

        var marker = _chosen ?? _hover;
        if (marker is { } m && m >= _minShown && m <= _maxShown)
        {
            var y = bar.Bottom - 1 - (int)((m - _minShown) / range * (bar.Height - 1));
            using var pen = new Pen(_chosen != null ? Color.FromArgb(220, 30, 30) : c.Text, Math.Max(2f, S(2)));
            g.DrawLine(pen, bar.X - S(4), y, bar.Right + S(3), y);
            if (_chosen == null) Chrome.DrawText(g, m.ToString("0.#", CultureInfo.CurrentCulture) + _unit, BoldFont, new Rectangle(0, 0, Width, S(16)), c.Text, ContentAlignment.MiddleLeft, back: Parent?.BackColor ?? c.Surface);
        }
    }
}

public enum ConveyorViewMode { FrontToRear, LeftToRight }

/// <summary>Plan view of a roller table with the loads on it: rollers as evenly spaced bars, loads as translucent rectangles (positions and sizes normalised to 0..1).</summary>
public class EnterpriseConveyorViewControl : EnterpriseControlBase
{
    private ConveyorViewMode _mode = ConveyorViewMode.FrontToRear;
    private double _rollerWidth = 0.03;
    private double _rollerGap;
    private Color _rollerColor = Color.Empty;
    private IReadOnlyList<Color> _itemColors = Array.Empty<Color>();
    private IReadOnlyList<double> _positions = Array.Empty<double>();
    private IReadOnlyList<double> _sizes = Array.Empty<double>();

    public EnterpriseConveyorViewControl()
    {
        Size = new Size(240, 160);
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.Graphic;
    }

    [DefaultValue(ConveyorViewMode.FrontToRear)]
    public ConveyorViewMode Mode
    {
        get => _mode;
        set { _mode = value; Invalidate(); }
    }

    /// <summary>Roller width as a fraction of the table (0.005 to 0.5).</summary>
    [DefaultValue(0.03)]
    public double RollerWidth
    {
        get => _rollerWidth;
        set { _rollerWidth = Math.Clamp(value, 0.005, 0.5); Invalidate(); }
    }

    /// <summary>Gap between rollers as a fraction of the table; 0 derives it from the roller width.</summary>
    [DefaultValue(0.0)]
    public double RollerGap
    {
        get => _rollerGap;
        set { _rollerGap = Math.Clamp(value, 0, 0.5); Invalidate(); }
    }

    public Color RollerColor
    {
        get => _rollerColor;
        set { _rollerColor = value; Invalidate(); }
    }

    private bool ShouldSerializeRollerColor() => !_rollerColor.IsEmpty;
    private void ResetRollerColor() => RollerColor = Color.Empty;

    /// <summary>Colours of the loads; missing entries use a translucent accent colour.</summary>
    [Browsable(false)]
    public IReadOnlyList<Color> ItemColors
    {
        get => _itemColors;
        set { _itemColors = value ?? Array.Empty<Color>(); Invalidate(); }
    }

    /// <summary>Position of each load across the table (0..1).</summary>
    [Browsable(false)]
    public IReadOnlyList<double> ItemPositions
    {
        get => _positions;
        set { _positions = value ?? Array.Empty<double>(); Invalidate(); }
    }

    /// <summary>Size of each load across the table (0..1).</summary>
    [Browsable(false)]
    public IReadOnlyList<double> ItemSizes
    {
        get => _sizes;
        set { _sizes = value ?? Array.Empty<double>(); Invalidate(); }
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => $"{Math.Min(_positions.Count, _sizes.Count)} loads", name: () => "Roller table");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        var c = Colors;
        var area = new Rectangle(S(2), S(2), Width - S(4), Height - S(4));
        if (area.Width < 8 || area.Height < 8) return;
        var roller = _rollerColor.IsEmpty ? Chrome.Blend(c.Surface, c.Muted, 0.55) : _rollerColor;
        var rollers = RollerLayout.Rollers(_rollerWidth, _rollerGap);
        var front = _mode == ConveyorViewMode.FrontToRear;
        using (var back = new SolidBrush(Chrome.Blend(c.Surface, c.Border, 0.25))) g.FillRectangle(back, area);
        using (var brush = new SolidBrush(roller))
        {
            foreach (var (start, size) in rollers)
            {
                var r = front
                    ? new RectangleF(area.X + (float)(start * area.Width), area.Y, Math.Max(1f, (float)(size * area.Width)), area.Height)
                    : new RectangleF(area.X, area.Y + (float)(start * area.Height), area.Width, Math.Max(1f, (float)(size * area.Height)));
                g.FillRectangle(brush, r);
            }
        }

        var count = Math.Min(_positions.Count, _sizes.Count);
        for (var i = 0; i < count; i++)
        {
            var color = i < _itemColors.Count ? _itemColors[i] : Color.FromArgb(150, c.Primary);
            if (color.A == 255) color = Color.FromArgb(150, color);
            var start = Math.Clamp(_positions[i], 0, 1);
            var size = Math.Clamp(_sizes[i], 0, 1 - start);
            if (RightToLeft == RightToLeft.Yes && front) start = 1 - start - size;
            var rect = front
                ? new RectangleF(area.X + (float)(start * area.Width), area.Y + area.Height * 0.12f, (float)(size * area.Width), area.Height * 0.76f)
                : new RectangleF(area.X + area.Width * 0.12f, area.Y + (float)(start * area.Height), area.Width * 0.76f, (float)(size * area.Height));
            using var fill = new SolidBrush(color);
            using var line = new Pen(Color.FromArgb(220, Chrome.Blend(Color.FromArgb(255, color), Color.Black, 0.35)));
            g.FillRectangle(fill, rect);
            g.DrawRectangle(line, rect.X, rect.Y, rect.Width, rect.Height);
        }

        using var border = new Pen(c.Border);
        g.DrawRectangle(border, area.X, area.Y, area.Width - 1, area.Height - 1);
    }
}
