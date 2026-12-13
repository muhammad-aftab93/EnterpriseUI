using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace EnterpriseUI.WinForms;

/// <summary>Text input with an input mask such as "(000) 000-0000" or "LL-0000"; digits, letters and literals are validated while typing.</summary>
[DefaultProperty("Mask")]
[DefaultEvent("ValueChanged")]
[ToolboxItem(true)]
[Description("Text box that restricts input with a mask.")]
public class EnterpriseMaskedEditBoxControl : EnterpriseControlBase
{
    private readonly MaskedTextBox _text = new() { BorderStyle = BorderStyle.None, Mask = string.Empty };
    private bool _hasError;

    public EnterpriseMaskedEditBoxControl()
    {
        Size = new Size(260, 34);
        TabStop = false;
        AccessibleRole = AccessibleRole.Text;
        _text.TextChanged += (_, e) =>
        {
            if (_hasError && _text.MaskCompleted) _hasError = false;
            OnTextChanged(e);
            ValueChanged?.Invoke(this, e);
            Invalidate();
        };
        _text.MaskInputRejected += (_, e) =>
        {
            _hasError = true;
            Invalidate();
            MaskInputRejected?.Invoke(this, e);
        };
        _text.GotFocus += (_, _) => Invalidate();
        _text.LostFocus += (_, _) => Invalidate();
        _text.MouseEnter += (_, _) => OnMouseEnter(EventArgs.Empty);
        _text.MouseLeave += (_, _) => OnMouseLeave(EventArgs.Empty);
        Controls.Add(_text);
        OnThemeApplied();
        LayoutText();
    }

    /// <summary>Raised when the text changes.</summary>
    [Category("Property Changed")] public event EventHandler? ValueChanged;

    /// <summary>Raised when a typed character does not fit the mask.</summary>
    [Category("Behavior")] public event MaskInputRejectedEventHandler? MaskInputRejected;

    /// <summary>The mask: 0 digit, 9 optional digit, # digit or sign, L letter, ? optional letter, A letter or digit, a optional letter or digit, &amp; any character, C optional any character; other characters are literals.</summary>
    [Category("Behavior"), DefaultValue(""), Description("The input mask.")]
    public string Mask
    {
        get => _text.Mask;
        set { _text.Mask = value ?? string.Empty; Invalidate(); }
    }

    /// <summary>Character shown where input is still missing.</summary>
    [Category("Behavior"), DefaultValue('_')]
    public char PromptChar
    {
        get => _text.PromptChar;
        set { _text.PromptChar = value; Invalidate(); }
    }

    /// <summary>The text with prompt characters and literals as it is shown.</summary>
    [AllowNull]
    public override string Text
    {
        get => _text.Text;
        set => _text.Text = value ?? string.Empty;
    }

    /// <summary>Only what the user typed, without literals and prompt characters.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Value
    {
        get
        {
            var format = _text.TextMaskFormat;
            _text.TextMaskFormat = MaskFormat.ExcludePromptAndLiterals;
            var value = _text.Text;
            _text.TextMaskFormat = format;
            return value;
        }
    }

    /// <summary>True when every required position of the mask is filled.</summary>
    [Browsable(false)]
    public bool MaskCompleted => _text.MaskCompleted;

    [Category("Behavior"), DefaultValue(false)]
    public bool ReadOnly
    {
        get => _text.ReadOnly;
        set { _text.ReadOnly = value; OnThemeApplied(); Invalidate(); }
    }

    [Category("Appearance"), DefaultValue(false)]
    public bool HasError
    {
        get => _hasError;
        set { _hasError = value; Invalidate(); }
    }

    [Browsable(false)] public MaskedTextBox InnerMaskedTextBox => _text;

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        _text.BackColor = _text.ReadOnly ? Chrome.Blend(Colors.Surface, Colors.Header, 0.5) : Chrome.FieldBack(Colors);
        _text.ForeColor = Colors.Text;
        _text.Font = Font;
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _text.Font = Font;
        LayoutText();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _text.Focus();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutText();
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        _text.RightToLeft = RightToLeft;
        Invalidate();
    }

    private void LayoutText()
    {
        var pad = S(10);
        var h = _text.PreferredHeight;
        _text.SetBounds(pad, Math.Max(0, (Height - h) / 2), Math.Max(10, Width - pad * 2), h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        Chrome.DrawInputSurface(g, new Rectangle(0, 0, Width, Height), Colors, _text.ReadOnly || !Enabled ? Chrome.Blend(Colors.Surface, Colors.Header, 0.5) : Colors.Surface, _text.Focused, IsHovered, _hasError, Enabled);
    }
}

/// <summary>Numeric editor with up and down buttons, minimum, maximum, step, decimal places, thousands separator and a prefix or suffix such as "$" or "%".</summary>
[DefaultProperty("Value")]
[DefaultEvent("ValueChanged")]
[ToolboxItem(true)]
[Description("Numeric up-down editor.")]
public class EnterpriseSpinEditorControl : EnterpriseControlBase
{
    private readonly TextBox _text = new() { BorderStyle = BorderStyle.None };
    private readonly System.Windows.Forms.Timer _repeat = new() { Interval = 400 };
    private decimal _value;
    private decimal _minimum;
    private decimal _maximum = 100m;
    private decimal _increment = 1m;
    private int _decimalPlaces;
    private bool _thousands;
    private string _prefix = string.Empty;
    private string _suffix = string.Empty;
    private bool _showButtons = true;
    private bool _hasError;
    private int _hotButton;
    private int _downButton;
    private bool _syncing;

    public EnterpriseSpinEditorControl()
    {
        Size = new Size(160, 34);
        TabStop = false;
        AccessibleRole = AccessibleRole.SpinButton;
        _text.GotFocus += (_, _) => Invalidate();
        _text.LostFocus += (_, _) => { Commit(); Invalidate(); };
        _text.KeyDown += OnTextKeyDown;
        _text.KeyPress += OnTextKeyPress;
        _text.MouseWheel += (_, e) =>
        {
            if (!_text.Focused || _text.ReadOnly) return;
            Step(e.Delta > 0 ? 1 : -1);
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
        };
        _text.TextChanged += (_, _) =>
        {
            if (!_syncing && _hasError) { _hasError = false; Invalidate(); }
        };
        _repeat.Tick += (_, _) =>
        {
            _repeat.Interval = 60;
            Step(_downButton == 1 ? 1 : -1);
        };
        Controls.Add(_text);
        RefreshText();
        OnThemeApplied();
        LayoutText();
    }

    [Category("Property Changed")] public event EventHandler? ValueChanged;

    [Category("Data"), DefaultValue(typeof(decimal), "0")]
    public decimal Value
    {
        get => _value;
        set
        {
            value = Clamp(value);
            var changed = value != _value;
            _value = value;
            RefreshText();
            if (!changed) return;
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [Category("Data"), DefaultValue(typeof(decimal), "0")]
    public decimal Minimum
    {
        get => _minimum;
        set { _minimum = value; if (_maximum < value) _maximum = value; Value = _value; }
    }

    [Category("Data"), DefaultValue(typeof(decimal), "100")]
    public decimal Maximum
    {
        get => _maximum;
        set { _maximum = value; if (_minimum > value) _minimum = value; Value = _value; }
    }

    /// <summary>The amount added or subtracted by the buttons, arrow keys and mouse wheel.</summary>
    [Category("Data"), DefaultValue(typeof(decimal), "1")]
    public decimal Increment
    {
        get => _increment;
        set => _increment = value <= 0 ? 1m : value;
    }

    [Category("Data"), DefaultValue(0)]
    public int DecimalPlaces
    {
        get => _decimalPlaces;
        set { _decimalPlaces = Math.Max(0, Math.Min(15, value)); RefreshText(); }
    }

    [Category("Appearance"), DefaultValue(false)]
    public bool ThousandsSeparator
    {
        get => _thousands;
        set { _thousands = value; RefreshText(); }
    }

    /// <summary>Text shown before the number, for example a currency symbol.</summary>
    [Category("Appearance"), DefaultValue(""), Localizable(true)]
    public string Prefix
    {
        get => _prefix;
        set { _prefix = value ?? string.Empty; RefreshText(); }
    }

    /// <summary>Text shown after the number, for example "%" or " kg".</summary>
    [Category("Appearance"), DefaultValue(""), Localizable(true)]
    public string Suffix
    {
        get => _suffix;
        set { _suffix = value ?? string.Empty; RefreshText(); }
    }

    [Category("Appearance"), DefaultValue(true)]
    public bool ShowSpinButtons
    {
        get => _showButtons;
        set { _showButtons = value; LayoutText(); Invalidate(); }
    }

    [Category("Appearance"), DefaultValue(HorizontalAlignment.Left)]
    public HorizontalAlignment TextAlign
    {
        get => _text.TextAlign;
        set => _text.TextAlign = value;
    }

    [Category("Behavior"), DefaultValue(false)]
    public bool ReadOnly
    {
        get => _text.ReadOnly;
        set { _text.ReadOnly = value; OnThemeApplied(); Invalidate(); }
    }

    [Category("Appearance"), DefaultValue(false)]
    public bool HasError
    {
        get => _hasError;
        set { _hasError = value; Invalidate(); }
    }

    [AllowNull]
    public override string Text
    {
        get => _text.Text;
        set
        {
            if (TryParse(value ?? string.Empty, out var parsed)) Value = parsed;
            else { _hasError = true; Invalidate(); }
        }
    }

    /// <summary>Adds <paramref name="direction"/> times <see cref="Increment"/> to the value.</summary>
    public void Step(int direction)
    {
        if (_text.ReadOnly || !Enabled) return;
        Commit();
        Value = _value + direction * _increment;
    }

    private decimal Clamp(decimal value) => value < _minimum ? _minimum : value > _maximum ? _maximum : value;

    private string Format(decimal value) => _prefix + value.ToString((_thousands ? "N" : "F") + _decimalPlaces.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentCulture) + _suffix;

    private void RefreshText()
    {
        _syncing = true;
        try { _text.Text = Format(_value); }
        finally { _syncing = false; }
        _hasError = false;
        Invalidate();
    }

    private bool TryParse(string text, out decimal value)
    {
        var raw = text.Trim();
        if (_prefix.Length > 0 && raw.StartsWith(_prefix.Trim(), StringComparison.CurrentCultureIgnoreCase)) raw = raw.Substring(_prefix.Trim().Length);
        if (_suffix.Length > 0 && raw.EndsWith(_suffix.Trim(), StringComparison.CurrentCultureIgnoreCase)) raw = raw.Substring(0, raw.Length - _suffix.Trim().Length);
        return decimal.TryParse(raw.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out value);
    }

    private void Commit()
    {
        if (_text.ReadOnly) return;
        if (TryParse(_text.Text, out var parsed) && parsed >= _minimum && parsed <= _maximum) Value = parsed;
        else
        {
            _hasError = true;
            RefreshTextKeepError();
        }
    }

    private void RefreshTextKeepError()
    {
        _syncing = true;
        try { _text.Text = Format(_value); }
        finally { _syncing = false; }
        _hasError = true;
        Invalidate();
    }

    private void OnTextKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Up: Step(1); break;
            case Keys.Down: Step(-1); break;
            case Keys.PageUp: Step(10); break;
            case Keys.PageDown: Step(-10); break;
            case Keys.Enter: Commit(); break;
            case Keys.Escape: RefreshText(); break;
            default: return;
        }

        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private void OnTextKeyPress(object? sender, KeyPressEventArgs e)
    {
        if (char.IsControl(e.KeyChar) || char.IsDigit(e.KeyChar)) return;
        var info = CultureInfo.CurrentCulture.NumberFormat;
        var allowed = info.NumberDecimalSeparator + info.NumberGroupSeparator + info.NegativeSign + info.PositiveSign + _prefix + _suffix + " ";
        if (allowed.IndexOf(e.KeyChar) < 0 && !char.IsLetter(e.KeyChar)) e.Handled = true;
        else if (char.IsLetter(e.KeyChar) && (_prefix + _suffix).IndexOf(e.KeyChar) < 0) e.Handled = true;
    }

    private Rectangle ButtonsRect => !_showButtons ? Rectangle.Empty : Rtl.Mirror(new Rectangle(Width - S(26), 1, S(25), Math.Max(0, Height - 2)), Width, Rtl.On(this));
    private Rectangle UpRect => new(ButtonsRect.X, ButtonsRect.Y, ButtonsRect.Width, ButtonsRect.Height / 2);
    private Rectangle DownRect => new(ButtonsRect.X, ButtonsRect.Y + ButtonsRect.Height / 2, ButtonsRect.Width, ButtonsRect.Height - ButtonsRect.Height / 2);

    private int HitButton(Point p) => !_showButtons ? 0 : UpRect.Contains(p) ? 1 : DownRect.Contains(p) ? 2 : 0;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hot = HitButton(e.Location);
        if (hot == _hotButton) return;
        _hotButton = hot;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hotButton = 0;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _text.Focus();
        if (e.Button != MouseButtons.Left) return;
        var button = HitButton(e.Location);
        if (button == 0) return;
        _downButton = button;
        Step(button == 1 ? 1 : -1);
        _repeat.Interval = 400;
        _repeat.Start();
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _repeat.Stop();
        _downButton = 0;
        Capture = false;
        Invalidate();
    }

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        _text.BackColor = _text.ReadOnly ? Chrome.Blend(Colors.Surface, Colors.Header, 0.5) : Chrome.FieldBack(Colors);
        _text.ForeColor = Colors.Text;
        _text.Font = Font;
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _text.Font = Font;
        LayoutText();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _text.Focus();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutText();
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        _text.RightToLeft = RightToLeft;
        LayoutText();
    }

    private void LayoutText()
    {
        var left = S(10);
        var right = (_showButtons ? S(28) : 0) + S(8);
        var h = _text.PreferredHeight;
        var x = Rtl.On(this) ? right : left;
        _text.SetBounds(x, Math.Max(0, (Height - h) / 2), Math.Max(10, Width - left - right), h);
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => _text.Text, () => AccessibleStates.None);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        var rect = new Rectangle(0, 0, Width, Height);
        Chrome.DrawInputSurface(g, rect, Colors, _text.ReadOnly || !Enabled ? Chrome.Blend(Colors.Surface, Colors.Header, 0.5) : Colors.Surface, _text.Focused, IsHovered, _hasError, Enabled);
        if (!_showButtons) return;

        var radius = S(Math.Min(3, Chrome.Radius));
        foreach (var (button, area, direction) in new[] { (1, UpRect, ChevronDirection.Up), (2, DownRect, ChevronDirection.Down) })
        {
            var enabled = Enabled && !_text.ReadOnly && (button == 1 ? _value < _maximum : _value > _minimum);
            if (enabled && (_hotButton == button || _downButton == button))
                Chrome.FillRounded(g, Rectangle.Inflate(area, -S(2), -1), _downButton == button ? Chrome.Blend(Colors.Surface, Colors.Primary, 0.28) : Colors.HoverBack, radius);
            Chrome.DrawChevron(g, area, direction, enabled ? Colors.Text : Colors.Disabled, 1.4f);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _repeat.Dispose();
        base.Dispose(disposing);
    }
}
