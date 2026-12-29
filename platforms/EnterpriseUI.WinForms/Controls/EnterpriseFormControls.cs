using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Theming;

namespace EnterpriseUI.WinForms;

public enum EnterpriseButtonVariant
{
    Primary,
    Secondary,
    Success,
    Danger,
    Outline
}

internal static class FormChrome
{
    public static Color TextOn(Color back) => (0.299 * back.R + 0.587 * back.G + 0.114 * back.B) > 160 ? Color.FromArgb(32, 32, 32) : Color.White;

    public static Color VariantColor(ControlColors c, EnterpriseButtonVariant variant) => variant switch
    {
        EnterpriseButtonVariant.Success => c.Success,
        EnterpriseButtonVariant.Danger => c.Danger,
        EnterpriseButtonVariant.Secondary => Chrome.Blend(c.Muted, c.Text, 0.25),
        EnterpriseButtonVariant.Outline => c.Surface,
        _ => c.Primary
    };

    /// <summary>Rounded button face with hover, pressed and focus states shared by all button-like controls.</summary>
    public static void PaintFace(Graphics g, Rectangle rect, ControlColors colors, Color fill, bool outline, bool hovered, bool pressed, bool focused, bool enabled)
    {
        var face = fill;
        var themed = fill == colors.Primary && !outline && !colors.HighContrast;
        if (!enabled) face = Chrome.Blend(colors.Surface, colors.Border, 0.35);
        else if (pressed) face = themed ? colors.PrimaryActive : Chrome.Blend(fill, Color.Black, 0.18);
        else if (hovered) face = outline ? Chrome.Blend(colors.Surface, fill == colors.Surface ? colors.Primary : fill, 0.12) : themed ? colors.PrimaryHover : Chrome.Blend(fill, Color.White, 0.14);

        var radius = Chrome.ButtonRadius;
        var style = Chrome.Style;
        if (style.ButtonFill != SurfaceFill.Flat && enabled && !outline && !colors.HighContrast) Chrome.FillSurface(g, rect, face, radius, style.ButtonFill, colors);
        else Chrome.FillRounded(g, rect, face, radius);
        var border = !enabled ? colors.Border : outline ? colors.Primary : style.ButtonFill != SurfaceFill.Flat && !colors.HighContrast ? Chrome.Blend(face, Color.Black, 0.30) : face;
        Chrome.DrawRoundedBorder(g, rect, border, radius, outline ? 1.5f : Math.Max(1f, style.ButtonBorderWidth));
        if (focused)
        {
            using var path = Chrome.RoundedRect(Rectangle.Inflate(rect, -3, -3), Math.Max(1, radius - 1));
            using var pen = new Pen(outline ? colors.FocusRing : Color.FromArgb(200, TextOn(face)), 1.25f) { DashStyle = DashStyle.Dot };
            g.DrawPath(pen, path);
        }
    }
}

/// <summary>Themed text box with a prefix glyph, a clear button, a focus ring and a validation border.</summary>
public class EnterpriseTextBoxControl : EnterpriseControlBase
{
    private readonly TextBox _inner = new() { BorderStyle = BorderStyle.None };
    private Font? _glyphFont;
    private bool _clearHot;
    private bool _hasError;

    public EnterpriseTextBoxControl()
    {
        Size = new Size(280, 34);
        TabStop = false;
        _inner.TextChanged += (_, e) =>
        {
            Invalidate();
            OnTextChanged(e);
            ValueChanged?.Invoke(this, e);
        };
        _inner.GotFocus += (_, _) => Invalidate();
        _inner.LostFocus += (_, _) => Invalidate();
        Controls.Add(_inner);
        SyncInnerAccessibility();
        OnThemeApplied();
        LayoutInner();
    }

    public string PrefixGlyph { get; set; } = "✎";

    /// <summary>Shows the clear button; Esc also clears the text while the box has focus.</summary>
    public bool ShowClearButton { get; set; } = true;

    public bool HasValidationError
    {
        get => _hasError;
        set { _hasError = value; Invalidate(); }
    }

    public string PlaceholderText
    {
        get => _inner.PlaceholderText;
        set => _inner.PlaceholderText = value;
    }

    [AllowNull]
    public override string Text
    {
        get => _inner.Text;
        set
        {
            _inner.Text = value ?? string.Empty;
            Invalidate();
        }
    }

    public event EventHandler? ValueChanged;

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        _inner.BackColor = Chrome.FieldBack(Colors);
        _inner.ForeColor = Colors.Text;
        _inner.Font = Font;
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _inner.Font = Font;
        _glyphFont?.Dispose();
        _glyphFont = null;
        LayoutInner();
    }

    public new string? AccessibleName
    {
        get => base.AccessibleName;
        set { base.AccessibleName = value; SyncInnerAccessibility(); }
    }

    public new string? AccessibleDescription
    {
        get => base.AccessibleDescription;
        set { base.AccessibleDescription = value; SyncInnerAccessibility(); }
    }

    private void SyncInnerAccessibility()
    {
        _inner.AccessibleName = AccessibleName;
        _inner.AccessibleDescription = AccessibleDescription;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _inner.Focus();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutInner();
    }

    private bool ClearVisible => ShowClearButton && _inner.Text.Length > 0 && Enabled;

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && _inner.Focused && ClearVisible)
        {
            _inner.Clear();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void LayoutInner()
    {
        var start = PrefixGlyph.Length > 0 ? S(32) : S(10);
        var end = S(30);
        var left = Rtl.On(this) ? end : start;
        var right = Rtl.On(this) ? start : end;
        var h = _inner.PreferredHeight;
        _inner.SetBounds(left, Math.Max(0, (Height - h) / 2), Math.Max(10, Width - left - right), h);
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        _inner.RightToLeft = RightToLeft;
        LayoutInner();
        Invalidate();
    }

    private Rectangle ClearRect => Rtl.Mirror(new Rectangle(Width - S(30), 0, S(28), Height), Width, Rtl.On(this));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hot = ClearVisible && ClearRect.Contains(e.Location);
        if (hot != _clearHot)
        {
            _clearHot = hot;
            Cursor = hot ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (ClearVisible && ClearRect.Contains(e.Location)) _inner.Clear();
        _inner.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        var rect = new Rectangle(0, 0, Width, Height);
        var focused = _inner.Focused;
        Chrome.DrawInputSurface(g, rect, Colors, Enabled ? Colors.Surface : Chrome.Blend(Colors.Surface, Colors.Header, 0.5), focused, IsHovered, _hasError, Enabled);

        if (PrefixGlyph.Length > 0)
        {
            _glyphFont ??= new Font("Segoe UI Symbol", Font.Size);
            TextRenderer.DrawText(g, PrefixGlyph, _glyphFont, Rtl.Mirror(new Rectangle(S(6), 0, S(24), Height), Width, Rtl.On(this)), focused ? Colors.Primary : Colors.Muted, Chrome.TextFlags(ContentAlignment.MiddleCenter));
        }

        if (ClearVisible)
        {
            var c = ClearRect;
            var size = S(5);
            using var pen = new Pen(_clearHot ? Colors.Text : Colors.Muted, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var cx = c.X + c.Width / 2;
            var cy = c.Y + c.Height / 2;
            g.DrawLine(pen, cx - size, cy - size, cx + size, cy + size);
            g.DrawLine(pen, cx - size, cy + size, cx + size, cy - size);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _glyphFont?.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Text box with a command button on the left and on the right; F3 and F4 (or Alt+Down) activate them from the keyboard, and the right button can open a file dialog.</summary>
public class EnterpriseButtonTextBoxControl : EnterpriseControlBase
{
    private readonly TextBox _inner = new() { BorderStyle = BorderStyle.None, PlaceholderText = "Select a path..." };
    private string _leftText = "🔍";
    private string _rightText = "Browse";
    private int _hotButton;
    private int _downButton;

    public EnterpriseButtonTextBoxControl()
    {
        Size = new Size(320, 34);
        TabStop = false;
        _inner.TextChanged += (_, e) =>
        {
            Invalidate();
            OnTextChanged(e);
        };
        _inner.GotFocus += (_, _) => Invalidate();
        _inner.LostFocus += (_, _) => Invalidate();
        _inner.KeyDown += (_, e) =>
        {
            var button = e.KeyCode switch
            {
                Keys.F3 => 1,
                Keys.F4 => 2,
                Keys.Down when e.Alt => 2,
                _ => 0
            };
            if (button == 0 || (button == 1 ? LeftWidth : RightWidth) == 0) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            ActivateButton(button);
        };
        Controls.Add(_inner);
        SyncInnerAccessibility();
        OnThemeApplied();
        LayoutInner();
    }

    public bool EnableFileBrowseOnRightClick { get; set; }

    [AllowNull]
    public override string Text
    {
        get => _inner.Text;
        set => _inner.Text = value ?? string.Empty;
    }

    public string LeftButtonText
    {
        get => _leftText;
        set { _leftText = value ?? string.Empty; LayoutInner(); Invalidate(); }
    }

    public string RightButtonText
    {
        get => _rightText;
        set { _rightText = value ?? string.Empty; LayoutInner(); Invalidate(); }
    }

    public event EventHandler? LeftButtonClick;
    public event EventHandler? RightButtonClick;

    public new string? AccessibleName
    {
        get => base.AccessibleName;
        set { base.AccessibleName = value; SyncInnerAccessibility(); }
    }

    public new string? AccessibleDescription
    {
        get => base.AccessibleDescription;
        set { base.AccessibleDescription = value; SyncInnerAccessibility(); }
    }

    private void SyncInnerAccessibility()
    {
        _inner.AccessibleName = AccessibleName;
        _inner.AccessibleDescription = AccessibleDescription;
    }

    private int LeftWidth => _leftText.Length == 0 ? 0 : S(36);
    private int RightWidth => _rightText.Length == 0 ? 0 : Math.Max(S(40), Chrome.MeasureText(_rightText, Font) + S(24));

    private Rectangle LeftRect => Rtl.Mirror(new Rectangle(1, 1, LeftWidth, Height - 2), Width, Rtl.On(this));
    private Rectangle RightRect => Rtl.Mirror(new Rectangle(Width - 1 - RightWidth, 1, RightWidth, Height - 2), Width, Rtl.On(this));

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        _inner.BackColor = Chrome.FieldBack(Colors);
        _inner.ForeColor = Colors.Text;
        _inner.Font = Font;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _inner.Focus();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutInner();
    }

    private void LayoutInner()
    {
        var left = LeftWidth + S(10);
        var right = RightWidth + S(10);
        if (Rtl.On(this)) (left, right) = (right, left);
        var h = _inner.PreferredHeight;
        _inner.SetBounds(left, Math.Max(0, (Height - h) / 2), Math.Max(10, Width - left - right), h);
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        _inner.RightToLeft = RightToLeft;
        LayoutInner();
        Invalidate();
    }

    private int ButtonAt(Point p) => LeftWidth > 0 && LeftRect.Contains(p) ? 1 : RightWidth > 0 && RightRect.Contains(p) ? 2 : 0;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hot = ButtonAt(e.Location);
        if (hot != _hotButton)
        {
            _hotButton = hot;
            Cursor = hot > 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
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
        _downButton = e.Button == MouseButtons.Left ? ButtonAt(e.Location) : 0;
        if (_downButton == 0) _inner.Focus();
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var released = ButtonAt(e.Location);
        var pressed = _downButton;
        _downButton = 0;
        Invalidate();
        if (released == 0 || released != pressed) return;
        ActivateButton(released);
    }

    private void ActivateButton(int button)
    {
        if (button == 1)
        {
            LeftButtonClick?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (EnableFileBrowseOnRightClick)
        {
            using var dialog = new EnterpriseFileDialog { Title = "Select file", Filter = "All files (*.*)|*.*", FileName = Text };
            if (dialog.ShowOpenDialog(this) == DialogResult.OK) Text = dialog.FileName;
        }

        RightButtonClick?.Invoke(this, EventArgs.Empty);
    }

    private IReadOnlyList<AccessiblePart> AccessibleParts()
    {
        var parts = new List<AccessiblePart>(2);
        if (LeftWidth > 0) parts.Add(new AccessiblePart { Name = _leftText, Bounds = LeftRect, Invoke = () => ActivateButton(1) });
        if (RightWidth > 0) parts.Add(new AccessiblePart { Name = _rightText, Bounds = RightRect, Invoke = () => ActivateButton(2) });
        return parts;
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new PartsAccessibleObject(this, AccessibleParts, () => new Control[] { _inner }, () => _inner.Text);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        var rect = new Rectangle(0, 0, Width, Height);
        var focused = _inner.Focused;
        Chrome.DrawInputSurface(g, rect, Colors, Enabled ? Colors.Surface : Chrome.Blend(Colors.Surface, Colors.Header, 0.5), focused, IsHovered, false, Enabled);

        var state = g.Save();
        var inset = focused ? 2 : 1;
        using (var clip = Chrome.RoundedRect(Rectangle.Inflate(rect, -inset, -inset), Math.Max(0, Chrome.Radius - inset))) g.SetClip(clip);
        if (LeftWidth > 0)
        {
            using var back = new SolidBrush(Chrome.Blend(Colors.Surface, Colors.Primary, _hotButton == 1 || _downButton == 1 ? 0.22 : 0.1));
            g.FillRectangle(back, LeftRect);
            TextRenderer.DrawText(g, _leftText, Font, LeftRect, Colors.Primary, Chrome.TextFlags(ContentAlignment.MiddleCenter));
        }

        if (RightWidth > 0)
        {
            var fill = _downButton == 2 ? Chrome.Blend(Colors.Primary, Color.Black, 0.18) : _hotButton == 2 ? Chrome.Blend(Colors.Primary, Color.White, 0.14) : Colors.Primary;
            using var back = new SolidBrush(fill);
            g.FillRectangle(back, RightRect);
            TextRenderer.DrawText(g, _rightText, Font, RightRect, Colors.PrimaryText, Chrome.TextFlags(ContentAlignment.MiddleCenter));
        }

        g.Restore(state);
    }
}

/// <summary>Button that fires repeatedly while it is held down.</summary>
public class EnterpriseRepeatButtonControl : EnterpriseControlBase
{
    private readonly System.Windows.Forms.Timer _repeatTimer;
    private bool _pressed;
    private int _interval = 90;
    private int _delay;
    private bool _showRepeatCount = true;

    public EnterpriseRepeatButtonControl()
    {
        Size = new Size(170, 34);
        Cursor = Cursors.Hand;
        Text = "⏩ Hold to Repeat (0)";
        AccessibleRole = AccessibleRole.PushButton;
        _repeatTimer = new System.Windows.Forms.Timer { Interval = _interval };
        _repeatTimer.Tick += (_, _) => OnRepeatTimer();
    }

    public int RepeatCount { get; private set; }

    /// <summary>Milliseconds between two repeats while the button is held; at least 10.</summary>
    [Category("Behavior"), Description("Milliseconds between two repeats while the button is held.")]
    [DefaultValue(90)]
    public int Interval
    {
        get => _interval;
        set
        {
            _interval = Math.Max(10, value);
            if (_repeatTimer.Enabled && _delay <= 0) _repeatTimer.Interval = _interval;
        }
    }

    /// <summary>Milliseconds from the first fire on press to the first repeat; 0 starts repeating after one <see cref="Interval"/>.</summary>
    [Category("Behavior"), Description("Milliseconds from the first fire to the first repeat; 0 repeats after one interval.")]
    [DefaultValue(0)]
    public int Delay
    {
        get => _delay;
        set => _delay = Math.Max(0, value);
    }

    /// <summary>Shows the number of repeats in <see cref="Control.Text"/> as "Hold to Repeat (n)"; turn off to keep your own caption.</summary>
    [Category("Behavior"), Description("Rewrites the text with the number of repeats.")]
    [DefaultValue(true)]
    public bool ShowRepeatCount
    {
        get => _showRepeatCount;
        set => _showRepeatCount = value;
    }

    /// <summary>The same as <see cref="Interval"/>.</summary>
    [Browsable(false), EditorBrowsable(EditorBrowsableState.Advanced), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int RepeatInterval
    {
        get => Interval;
        set => Interval = value;
    }

    public event Action<int>? RepeatedClick;

    private void StartRepeating()
    {
        _repeatTimer.Interval = _delay > 0 ? _delay : _interval;
        _repeatTimer.Start();
    }

    private void OnRepeatTimer()
    {
        _repeatTimer.Interval = _interval;
        FireTick();
    }

    private void FireTick()
    {
        RepeatCount++;
        if (_showRepeatCount) Text = $"⏩ Hold to Repeat ({RepeatCount})";
        RepeatedClick?.Invoke(RepeatCount);
    }

    private void Release()
    {
        _repeatTimer.Stop();
        if (!_pressed) return;
        _pressed = false;
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ActionAccessibleObject(this, FireTick, () => "Press", () => RepeatCount.ToString(System.Globalization.CultureInfo.CurrentCulture));

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is not (Keys.Enter or Keys.Space) || !Enabled) return;
        e.Handled = true;
        if (_pressed) return;
        _pressed = true;
        FireTick();
        StartRepeating();
        Invalidate();
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.KeyCode is Keys.Enter or Keys.Space) Release();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Release();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        Focus();
        _pressed = true;
        FireTick();
        StartRepeating();
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Release();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Release();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        var tint = Chrome.Blend(Colors.Surface, Colors.Primary, _pressed ? 0.3 : IsHovered ? 0.2 : 0.12);
        FormChrome.PaintFace(g, new Rectangle(0, 0, Width, Height), Colors, tint, true, false, false, Focused, Enabled);
        Chrome.DrawText(g, Text, BoldFont, new Rectangle(S(8), 0, Math.Max(0, Width - S(16)), Height), Enabled ? Colors.Primary : Colors.Disabled, ContentAlignment.MiddleCenter);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _repeatTimer.Stop();
            _repeatTimer.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Pill-shaped on/off switch with labels.</summary>
public class EnterpriseToggleSwitchControl : EnterpriseControlBase
{
    private bool _isOn = true;

    public EnterpriseToggleSwitchControl()
    {
        Size = new Size(76, 30);
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.CheckButton;
    }

    public string OnText { get; set; } = "ON";
    public string OffText { get; set; } = "OFF";

    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (_isOn == value) return;
            _isOn = value;
            Invalidate();
            if (IsHandleCreated)
            {
                AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            }

            Toggled?.Invoke(_isOn);
        }
    }

    public event Action<bool>? Toggled;

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ActionAccessibleObject(this, () => IsOn = !_isOn, () => "Toggle", () => _isOn ? OnText : OffText, () => _isOn ? AccessibleStates.Checked : AccessibleStates.None);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        Focus();
        IsOn = !_isOn;
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) == Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode != Keys.Space || !Enabled) return;
        IsOn = !_isOn;
        e.Handled = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        var track = new Rectangle(1, 1, Width - 2, Height - 2);
        var fill = !Enabled ? Chrome.Blend(Colors.Surface, Colors.Border, 0.5) : _isOn ? Colors.Primary : Chrome.Blend(Colors.Surface, Colors.Muted, 0.55);
        if (IsHovered && Enabled) fill = Chrome.Blend(fill, Color.White, 0.08);
        Chrome.FillRounded(g, track, fill, track.Height / 2);
        if (Focused)
        {
            using var path = Chrome.RoundedRect(Rectangle.Inflate(track, 1, 1), track.Height / 2);
            using var pen = new Pen(Colors.FocusRing, 1.5f);
            g.DrawPath(pen, path);
        }

        var thumb = track.Height - S(8);
        var rtl = Rtl.On(this);
        var thumbX = _isOn != rtl ? track.Right - thumb - S(4) : track.X + S(4);
        using (var brush = new SolidBrush(_isOn ? Colors.PrimaryText : Colors.Surface)) g.FillEllipse(brush, thumbX, track.Y + S(4), thumb, thumb);

        var labelRect = _isOn != rtl
            ? new Rectangle(track.X + S(8), track.Y, Math.Max(0, track.Width - thumb - S(20)), track.Height)
            : new Rectangle(track.X + thumb + S(12), track.Y, Math.Max(0, track.Width - thumb - S(20)), track.Height);
        Chrome.DrawText(g, _isOn ? OnText : OffText, BoldFont, labelRect, Colors.PrimaryText, ContentAlignment.MiddleCenter, rightToLeft: RightToLeft);
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        Invalidate();
    }
}

/// <summary>Drop-down list that shows every font name in its own typeface.</summary>
public class EnterpriseFontDropDownControl : ComboBox, IThemeableControl
{
    private readonly EventHandler<ITheme> _themeHandler;
    private ControlColors _colors = ControlColors.FromTheme(ThemeManager.Instance.CurrentTheme);

    public EnterpriseFontDropDownControl()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        ItemHeight = (int)Math.Round(24 * DeviceDpi / 96f);
        Width = 240;
        foreach (var font in new[] { "Segoe UI", "Consolas", "Arial", "Calibri", "Cambria", "Georgia", "Tahoma", "Trebuchet MS", "Verdana", "Courier New" }) Items.Add(font);
        SelectedIndex = 0;
        ApplyColors();
        _themeHandler = (_, theme) => OnThemeChanged(theme);
        ThemeManager.Instance.ThemeChanged += _themeHandler;
    }

    public string? ThemeOverride { get; set; }

    public void OnThemeChanged(ITheme newTheme)
    {
        _colors = ControlColors.FromTheme(newTheme);
        if (IsHandleCreated && InvokeRequired) BeginInvoke(new Action(ApplyColors));
        else ApplyColors();
    }

    private void ApplyColors()
    {
        BackColor = _colors.Surface;
        ForeColor = _colors.Text;
        Invalidate();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ItemHeight = (int)Math.Round(24 * DeviceDpi / 96f);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        var g = e.Graphics;
        var scale = DeviceDpi / 96f;
        var selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
        var back = selected ? _colors.SelectionBack : _colors.Surface;
        using (var brush = new SolidBrush(back)) g.FillRectangle(brush, e.Bounds);
        if (e.Index < 0 || e.Index >= Items.Count) return;

        var name = Items[e.Index]?.ToString() ?? "Segoe UI";
        Font preview;
        try
        {
            preview = new Font(name, 9.5f);
        }
        catch (ArgumentException)
        {
            preview = (Font)Font.Clone();
        }

        using (preview)
        {
            var inset = (int)Math.Round(6 * scale);
            var rtl = RightToLeft == RightToLeft.Yes;
            var area = rtl
                ? new Rectangle(e.Bounds.X + 2, e.Bounds.Y, Math.Max(0, e.Bounds.Width - inset - 2), e.Bounds.Height)
                : new Rectangle(e.Bounds.X + inset, e.Bounds.Y, Math.Max(0, e.Bounds.Width - inset - 2), e.Bounds.Height);
            Chrome.DrawText(g, $"{name} (AaBbCc)", preview, area, selected ? _colors.SelectionText : _colors.Text, rightToLeft: RightToLeft);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeManager.Instance.ThemeChanged -= _themeHandler;
        base.Dispose(disposing);
    }
}

/// <summary>Container with a clickable header that collapses and expands its content.</summary>
public class EnterpriseCollapsiblePanelControl : Panel, IThemeableControl
{
    private sealed class Header : Control
    {
        private readonly EnterpriseCollapsiblePanelControl _owner;
        private bool _hot;

        public Header(EnterpriseCollapsiblePanelControl owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
        }

        public void NotifyState()
        {
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        }

        protected override AccessibleObject CreateAccessibilityInstance() => new ActionAccessibleObject(
            this,
            () => _owner.IsExpanded = !_owner.IsExpanded,
            () => _owner.IsExpanded ? "Collapse" : "Expand",
            null,
            () => AccessibleStates.Focusable | (_owner.IsExpanded ? AccessibleStates.Expanded : AccessibleStates.Collapsed));

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hot = true; Invalidate(); }
        protected override void OnRightToLeftChanged(EventArgs e) { base.OnRightToLeftChanged(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hot = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Left) _owner.IsExpanded = !_owner.IsExpanded;
        }

        protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Enter or Keys.Space || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is not (Keys.Enter or Keys.Space)) return;
            _owner.IsExpanded = !_owner.IsExpanded;
            e.Handled = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var colors = _owner._colors;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(_hot ? Chrome.Blend(colors.Header, colors.Primary, 0.1) : colors.Header);
            if (_owner.IsExpanded)
            {
                using var pen = new Pen(colors.Border);
                g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
            }

            var scale = DeviceDpi / 96f;
            var rtl = Rtl.On(this);
            var chevronArea = Rtl.Mirror(new Rectangle((int)(6 * scale), 0, (int)(22 * scale), Height), Width, rtl);
            Chrome.DrawChevron(g, chevronArea, _owner.IsExpanded ? ChevronDirection.Down : rtl ? ChevronDirection.Left : ChevronDirection.Right, colors.Muted);
            using var bold = new Font(Font, FontStyle.Bold);
            var titleArea = Rtl.Mirror(new Rectangle((int)(32 * scale), 0, Math.Max(0, Width - (int)(40 * scale)), Height), Width, rtl);
            Chrome.DrawText(g, Text, bold, titleArea, colors.Text, rightToLeft: RightToLeft);
            if (Focused)
            {
                using var focus = new Pen(colors.FocusRing) { DashStyle = DashStyle.Dot };
                g.DrawRectangle(focus, 2, 2, Width - 5, Height - 5);
            }
        }
    }

    private const int HeaderHeight = 34;
    private readonly Header _header;
    private readonly Panel _contentHost;
    private readonly EventHandler<ITheme> _themeHandler;
    private ControlColors _colors = ControlColors.FromTheme(ThemeManager.Instance.CurrentTheme);
    private bool _isExpanded = true;
    private int _expandedHeight = 140;

    public EnterpriseCollapsiblePanelControl()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(460, 140);
        Padding = new Padding(1);
        Font = new Font("Segoe UI", 10f);
        _header = new Header(this) { Dock = DockStyle.Top, Height = HeaderHeight, Text = "Details" };
        _contentHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10) };
        Controls.Add(_contentHost);
        Controls.Add(_header);
        ApplyColors();
        _themeHandler = (_, theme) => OnThemeChanged(theme);
        ThemeManager.Instance.ThemeChanged += _themeHandler;
    }

    public string? ThemeOverride { get; set; }
    public Panel ContentPanel => _contentHost;
    public event Action<bool>? ExpandedChanged;

    public string HeaderTitle
    {
        get => _header.Text;
        set => _header.Text = value;
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            if (_isExpanded)
            {
                Height = _expandedHeight;
                _contentHost.Visible = true;
            }
            else
            {
                _expandedHeight = Math.Max(Height, 100);
                _contentHost.Visible = false;
                Height = _header.Height + Padding.Vertical;
            }

            _header.Invalidate();
            _header.NotifyState();
            ExpandedChanged?.Invoke(_isExpanded);
        }
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        FitHeaderHeight();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        FitHeaderHeight();
    }

    // Grows the header with the font (and DPI) without ever shrinking an already scaled height.
    private void FitHeaderHeight()
    {
        if (_header is null) return;
        var wanted = _header.Font.Height + (int)Math.Round(14 * DeviceDpi / 96f);
        if (wanted <= _header.Height) return;
        _header.Height = wanted;
        if (!_isExpanded) Height = _header.Height + Padding.Vertical;
    }

    public void OnThemeChanged(ITheme newTheme)
    {
        _colors = ControlColors.FromTheme(newTheme);
        if (IsHandleCreated && InvokeRequired) BeginInvoke(new Action(ApplyColors));
        else ApplyColors();
    }

    private void ApplyColors()
    {
        BackColor = _colors.Border;
        _contentHost.BackColor = _colors.Surface;
        _contentHost.ForeColor = _colors.Text;
        ForeColor = _colors.Text;
        _header.Invalidate();
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeManager.Instance.ThemeChanged -= _themeHandler;
        base.Dispose(disposing);
    }
}
