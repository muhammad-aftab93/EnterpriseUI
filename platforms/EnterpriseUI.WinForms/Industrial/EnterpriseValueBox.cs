using System.ComponentModel;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

public enum ValueBoxMode
{
    /// <summary>A live reading: shown as a value with a unit, never focused.</summary>
    Measurement,

    /// <summary>A number that can be selected and copied but not edited.</summary>
    ReadOnly,

    /// <summary>Text that can be selected and copied but not edited.</summary>
    ReadOnlyText,

    /// <summary>An editable number with range, precision, arrow-key steps and drag-to-change.</summary>
    Numeric,

    /// <summary>Editable text.</summary>
    Text
}

public enum ValueBoxCaptionPosition { Left, Top }

public sealed class ValueBoxChangingEventArgs : CancelEventArgs
{
    public ValueBoxChangingEventArgs(double oldValue, double newValue)
    {
        OldValue = oldValue;
        NewValue = newValue;
    }

    public double OldValue { get; }
    public double NewValue { get; set; }
}

/// <summary>
/// Industrial value field: an editable or read-only number or text with a caption and a unit, range checking and clamping,
/// precision, arrow-key and wheel steps, drag-to-change, Escape to undo, a modified marker against a reference value,
/// a prompt text and an optional range graph. The editing surface is painted by the control, so it looks the same on every theme.
/// </summary>
[DefaultEvent("ValueChanged")]
public class EnterpriseValueBoxControl : EnterpriseControlBase
{
    private readonly ValueFieldModel _field = new();
    private readonly System.Windows.Forms.Timer _caretTimer = new() { Interval = 500 };
    private ValueBoxMode _mode = ValueBoxMode.Numeric;
    private string _buffer = "0";
    private string _caption = string.Empty;
    private int _captionWidth;
    private ValueBoxCaptionPosition _captionPosition = ValueBoxCaptionPosition.Left;
    private string _unit = string.Empty;
    private string _prompt = string.Empty;
    private int _maxLength;
    private char _passwordChar;
    private bool _selectAllOnFocus = true;
    private bool _commitOnEnterOnly;
    private bool _grabChange;
    private bool _showRangeGraph;
    private HorizontalAlignment _textAlign = HorizontalAlignment.Left;
    private Color _modifiedColor = Color.Empty;
    private bool _invalid;
    private bool _editing;
    private int _caret;
    private int _anchor;
    private bool _caretOn = true;
    private bool _grabbing;
    private int _grabStartY;
    private double _grabStartValue;
    private bool _inChange;

    public EnterpriseValueBoxControl()
    {
        Size = new Size(160, 30);
        Cursor = Cursors.IBeam;
        AccessibleRole = AccessibleRole.Text;
        _field.SetValue(0);
        _caretTimer.Tick += (_, _) =>
        {
            _caretOn = !_caretOn;
            if (_editing) Invalidate();
        };
    }

    [DefaultValue(ValueBoxMode.Numeric)]
    public ValueBoxMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            var wasNumber = value is ValueBoxMode.Measurement or ValueBoxMode.ReadOnly or ValueBoxMode.Numeric;
            _buffer = wasNumber ? _field.Text : (_buffer == _field.Text ? string.Empty : _buffer);
            TabStop = value != ValueBoxMode.Measurement;
            Cursor = value is ValueBoxMode.Numeric or ValueBoxMode.Text ? Cursors.IBeam : Cursors.Default;
            Invalidate();
        }
    }

    private bool IsNumber => _mode is ValueBoxMode.Measurement or ValueBoxMode.ReadOnly or ValueBoxMode.Numeric;
    private bool IsEditable => _mode is ValueBoxMode.Numeric or ValueBoxMode.Text && Enabled;

    [DefaultValue(0.0)]
    public double Value
    {
        get => _field.Value;
        set
        {
            if (_inChange) return;
            var old = _field.Value;
            _field.SetValue(Math.Clamp(value, _field.HasRange ? _field.Minimum : double.MinValue, _field.HasRange ? _field.Maximum : double.MaxValue));
            if (!_editing) _buffer = _field.Text;
            _invalid = false;
            Invalidate();
            if (Math.Abs(old - _field.Value) > 1e-12) RaiseValueChanged();
        }
    }

    /// <summary>The displayed text: the formatted number in the numeric modes, the entered text in the text modes.</summary>
    [DefaultValue("")]
    [Localizable(true)]
    public override string Text
    {
        get => IsNumber ? _field.Text : _buffer;
        set
        {
            value ??= string.Empty;
            if (IsNumber)
            {
                if (ValueFieldModel.TryParse(value, out var number)) Value = number;
                return;
            }

            if (_maxLength > 0 && value.Length > _maxLength) value = value.Substring(0, _maxLength);
            if (value == _buffer) return;
            _buffer = value;
            _caret = _anchor = Math.Min(_caret, _buffer.Length);
            Invalidate();
            base.Text = value;
            TextEdited?.Invoke(this, EventArgs.Empty);
        }
    }

    [DefaultValue("")]
    [Localizable(true)]
    public string Caption
    {
        get => _caption;
        set { _caption = value ?? string.Empty; Invalidate(); }
    }

    /// <summary>Width reserved for a left caption in logical pixels; 0 sizes it to the text.</summary>
    [DefaultValue(0)]
    public int CaptionWidth
    {
        get => _captionWidth;
        set { _captionWidth = Math.Clamp(value, 0, 600); Invalidate(); }
    }

    [DefaultValue(ValueBoxCaptionPosition.Left)]
    public ValueBoxCaptionPosition CaptionPosition
    {
        get => _captionPosition;
        set { _captionPosition = value; Invalidate(); }
    }

    [DefaultValue("")]
    [Localizable(true)]
    public string Unit
    {
        get => _unit;
        set { _unit = value ?? string.Empty; Invalidate(); }
    }

    [DefaultValue(0.0)]
    public double Minimum
    {
        get => _field.Minimum;
        set { _field.Minimum = value; ReclampValue(); }
    }

    [DefaultValue(0.0)]
    public double Maximum
    {
        get => _field.Maximum;
        set { _field.Maximum = value; ReclampValue(); }
    }

    /// <summary>Digits after the decimal point.</summary>
    [DefaultValue(0)]
    public int Precision
    {
        get => _field.Precision;
        set
        {
            _field.Precision = Math.Clamp(value, 0, 8);
            _field.SetValue(_field.Value);
            if (!_editing) _buffer = _field.Text;
            Invalidate();
        }
    }

    /// <summary>Arrow-key and wheel step; 0 uses one unit of the last digit.</summary>
    [DefaultValue(0.0)]
    public double Step
    {
        get => _field.Step;
        set => _field.Step = Math.Max(0, value);
    }

    /// <summary>Out-of-range input snaps to the limit; when false it is rejected and the old value is restored.</summary>
    [DefaultValue(true)]
    public bool ClampToRange
    {
        get => _field.ClampToRange;
        set => _field.ClampToRange = value;
    }

    [DefaultValue("")]
    [Localizable(true)]
    public string PromptText
    {
        get => _prompt;
        set { _prompt = value ?? string.Empty; Invalidate(); }
    }

    [DefaultValue(0)]
    public int MaxLength
    {
        get => _maxLength;
        set => _maxLength = Math.Max(0, value);
    }

    [DefaultValue('\0')]
    public char PasswordChar
    {
        get => _passwordChar;
        set { _passwordChar = value; Invalidate(); }
    }

    [DefaultValue(true)]
    public bool SelectAllOnFocus
    {
        get => _selectAllOnFocus;
        set => _selectAllOnFocus = value;
    }

    /// <summary>Value changes are only applied when Enter is pressed or the field loses focus, not while typing.</summary>
    [DefaultValue(false)]
    public bool CommitOnEnterOnly
    {
        get => _commitOnEnterOnly;
        set => _commitOnEnterOnly = value;
    }

    /// <summary>Dragging up or down over a numeric field changes the value: one step per 10 px, ten steps beyond 25 px.</summary>
    [DefaultValue(false)]
    public bool GrabChange
    {
        get => _grabChange;
        set { _grabChange = value; Cursor = value && _mode == ValueBoxMode.Numeric ? Cursors.SizeNS : _mode is ValueBoxMode.Numeric or ValueBoxMode.Text ? Cursors.IBeam : Cursors.Default; }
    }

    /// <summary>Shows a slim bar at the edge of the field that marks where the value lies between the minimum and the maximum.</summary>
    [DefaultValue(false)]
    public bool ShowRangeGraph
    {
        get => _showRangeGraph;
        set { _showRangeGraph = value; Invalidate(); }
    }

    [DefaultValue(HorizontalAlignment.Left)]
    public HorizontalAlignment TextAlign
    {
        get => _textAlign;
        set { _textAlign = value; Invalidate(); }
    }

    /// <summary>Value that counts as unmodified; the field text uses the modified colour while the value differs from it. Without a reference the field is never marked modified.</summary>
    [Browsable(false)]
    public double? ReferenceValue
    {
        get => _field.Reference;
        set { _field.Reference = value; Invalidate(); }
    }

    /// <summary>Text colour of a modified value; empty uses the warning colour of the theme.</summary>
    public Color ModifiedColor
    {
        get => _modifiedColor;
        set { _modifiedColor = value; Invalidate(); }
    }

    private bool ShouldSerializeModifiedColor() => !_modifiedColor.IsEmpty;
    private void ResetModifiedColor() => ModifiedColor = Color.Empty;

    [Browsable(false)]
    public bool IsModified => IsNumber && _field.IsModified;

    [Browsable(false)]
    public bool IsInvalid => _invalid;

    /// <summary>Raised before a value is applied; cancel to keep the old value or change <see cref="ValueBoxChangingEventArgs.NewValue"/>.</summary>
    public event EventHandler<ValueBoxChangingEventArgs>? BeforeValueChanged;

    public event EventHandler? ValueChanged;

    /// <summary>The text changed through typing or <see cref="Text"/>.</summary>
    public event EventHandler? TextEdited;

    public event EventHandler? EnterPressed;

    /// <summary>The entered text could not be used (not a number, or out of range when clamping is off).</summary>
    public event EventHandler? InputRejected;

    public event EventHandler? EditStarted;
    public event EventHandler? EditCompleted;

    /// <summary>Makes the current value the reference, clearing the modified marker.</summary>
    public void AcceptAsReference()
    {
        _field.Reference = _field.Value;
        Invalidate();
    }

    /// <summary>Restores the value from before the current edit.</summary>
    public void Undo()
    {
        if (IsNumber)
        {
            var v = _field.Undo();
            _buffer = _field.Text;
            _caret = _anchor = _buffer.Length;
            _invalid = false;
            Invalidate();
            RaiseValueChanged();
            _ = v;
        }
        else
        {
            _buffer = _undoText;
            _caret = _anchor = _buffer.Length;
            Invalidate();
            TextEdited?.Invoke(this, EventArgs.Empty);
        }
    }

    private string _undoText = string.Empty;

    public void SelectAll()
    {
        _anchor = 0;
        _caret = _buffer.Length;
        Invalidate();
    }

    /// <summary>Steps the value (for a hardware trackball or custom buttons); positive steps raise it.</summary>
    public void Nudge(int steps, bool fast = false)
    {
        if (_mode != ValueBoxMode.Numeric || steps == 0) return;
        var old = _field.Value;
        var next = Math.Clamp(old + steps * _field.EffectiveStep * (fast ? 10 : 1), _field.HasRange ? _field.Minimum : double.MinValue, _field.HasRange ? _field.Maximum : double.MaxValue);
        Apply(next);
        _ = old;
    }

    private void ReclampValue()
    {
        if (_field.HasRange && (_field.Value < _field.Minimum || _field.Value > _field.Maximum)) Value = Math.Clamp(_field.Value, _field.Minimum, _field.Maximum);
        Invalidate();
    }

    private bool Apply(double proposed)
    {
        var old = _field.Value;
        proposed = Math.Round(proposed, _field.Precision, MidpointRounding.AwayFromZero);
        if (Math.Abs(proposed - old) < 1e-12) return false;
        var args = new ValueBoxChangingEventArgs(old, proposed);
        BeforeValueChanged?.Invoke(this, args);
        if (args.Cancel)
        {
            _buffer = _field.Text;
            Invalidate();
            return false;
        }

        _inChange = true;
        try { _field.SetValue(args.NewValue); }
        finally { _inChange = false; }
        _buffer = _editing && !_commitFinal ? _buffer : _field.Text;
        Invalidate();
        RaiseValueChanged();
        return true;
    }

    private bool _commitFinal;

    private void RaiseValueChanged()
    {
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private void CommitText(bool final)
    {
        if (!IsNumber || _mode != ValueBoxMode.Numeric) return;
        if (!ValueFieldModel.TryParse(_buffer, out var parsed))
        {
            _invalid = _buffer.Length > 0 && _buffer != "-" && _buffer != "+";
            if (final)
            {
                _invalid = false;
                _buffer = _field.Text;
                _caret = _anchor = _buffer.Length;
                InputRejected?.Invoke(this, EventArgs.Empty);
            }

            Invalidate();
            return;
        }

        var outside = _field.HasRange && (parsed < _field.Minimum || parsed > _field.Maximum);
        if (outside && !final)
        {
            _invalid = true;
            Invalidate();
            return;
        }

        if (outside)
        {
            if (!_field.ClampToRange)
            {
                _invalid = false;
                _buffer = _field.Text;
                _caret = _anchor = _buffer.Length;
                InputRejected?.Invoke(this, EventArgs.Empty);
                Invalidate();
                return;
            }

            parsed = Math.Clamp(parsed, _field.Minimum, _field.Maximum);
        }

        _invalid = false;
        _commitFinal = final;
        Apply(parsed);
        _commitFinal = false;
        if (final)
        {
            _buffer = _field.Text;
            _caret = _anchor = Math.Min(_caret, _buffer.Length);
        }
    }

    // ---- editing -------------------------------------------------------------------------

    private void Edit(string newBuffer, int caret)
    {
        if (_maxLength > 0 && newBuffer.Length > _maxLength) return;
        _buffer = newBuffer;
        _caret = _anchor = Math.Clamp(caret, 0, _buffer.Length);
        _caretOn = true;
        if (IsNumber)
        {
            if (!_commitOnEnterOnly) CommitText(false);
            else Invalidate();
        }
        else
        {
            base.Text = _buffer;
            TextEdited?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    private void ReplaceSelection(string text)
    {
        var start = Math.Min(_caret, _anchor);
        var end = Math.Max(_caret, _anchor);
        if (IsNumber) text = new string(text.Where(ch => char.IsDigit(ch) || ch is '-' or '+' or '.' or ',' or 'e' or 'E').ToArray());
        if (text.Length == 0 && start == end) return;
        Edit(_buffer.Substring(0, start) + text + _buffer.Substring(end), start + text.Length);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.Enter or Keys.Escape or Keys.Delete or Keys.PageUp or Keys.PageDown:
                return IsEditable || _mode is ValueBoxMode.ReadOnly or ValueBoxMode.ReadOnlyText;
        }

        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var editable = IsEditable;
        var shift = e.Shift;
        switch (e.KeyCode)
        {
            case Keys.A when e.Control:
                SelectAll();
                e.Handled = true;
                return;
            case Keys.C when e.Control:
                CopySelection();
                e.Handled = true;
                return;
            case Keys.X when e.Control && editable:
                CopySelection();
                ReplaceSelection(string.Empty);
                e.Handled = true;
                return;
            case Keys.V when e.Control && editable:
                if (Clipboard.ContainsText()) ReplaceSelection(Clipboard.GetText().Replace("\r", string.Empty).Replace("\n", string.Empty));
                e.Handled = true;
                return;
            case Keys.Left:
                MoveCaret(e.Control ? WordLeft() : _caret - 1, shift);
                break;
            case Keys.Right:
                MoveCaret(e.Control ? WordRight() : _caret + 1, shift);
                break;
            case Keys.Home:
                MoveCaret(0, shift);
                break;
            case Keys.End:
                MoveCaret(_buffer.Length, shift);
                break;
            case Keys.Back when editable:
                if (_caret != _anchor) ReplaceSelection(string.Empty);
                else if (_caret > 0) Edit(_buffer.Remove(_caret - 1, 1), _caret - 1);
                break;
            case Keys.Delete when editable:
                if (_caret != _anchor) ReplaceSelection(string.Empty);
                else if (_caret < _buffer.Length) Edit(_buffer.Remove(_caret, 1), _caret);
                break;
            case Keys.Up when editable && _mode == ValueBoxMode.Numeric:
                Nudge(1, e.Control);
                break;
            case Keys.Down when editable && _mode == ValueBoxMode.Numeric:
                Nudge(-1, e.Control);
                break;
            case Keys.PageUp when editable && _mode == ValueBoxMode.Numeric:
                Nudge(1, true);
                break;
            case Keys.PageDown when editable && _mode == ValueBoxMode.Numeric:
                Nudge(-1, true);
                break;
            case Keys.Enter when editable:
                CommitText(true);
                SelectAll();
                EnterPressed?.Invoke(this, EventArgs.Empty);
                break;
            case Keys.Escape when editable:
                Undo();
                break;
            default:
                return;
        }

        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (!IsEditable || char.IsControl(e.KeyChar)) return;
        if (_mode == ValueBoxMode.Numeric && !(char.IsDigit(e.KeyChar) || e.KeyChar is '-' or '+' or '.' or ',')) { e.Handled = true; return; }
        ReplaceSelection(e.KeyChar.ToString());
        e.Handled = true;
    }

    private void MoveCaret(int position, bool extend)
    {
        _caret = Math.Clamp(position, 0, _buffer.Length);
        if (!extend) _anchor = _caret;
        _caretOn = true;
        Invalidate();
    }

    private int WordLeft()
    {
        var i = Math.Max(0, _caret - 1);
        while (i > 0 && char.IsWhiteSpace(_buffer[i - 1])) i--;
        while (i > 0 && !char.IsWhiteSpace(_buffer[i - 1])) i--;
        return i;
    }

    private int WordRight()
    {
        var i = _caret;
        while (i < _buffer.Length && !char.IsWhiteSpace(_buffer[i])) i++;
        while (i < _buffer.Length && char.IsWhiteSpace(_buffer[i])) i++;
        return i;
    }

    private void CopySelection()
    {
        var start = Math.Min(_caret, _anchor);
        var length = Math.Abs(_caret - _anchor);
        if (length == 0 || _passwordChar != '\0') return;
        try { Clipboard.SetText(_buffer.Substring(start, length)); }
        catch (System.Runtime.InteropServices.ExternalException) { }
    }

    // ---- focus, mouse ---------------------------------------------------------------------

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (_mode == ValueBoxMode.Measurement) return;
        _editing = true;
        _undoText = _buffer;
        _field.BeginEdit();
        _caretOn = true;
        if (IsEditable) _caretTimer.Start();
        if (_selectAllOnFocus && !_mouseFocus) SelectAll();
        EditStarted?.Invoke(this, EventArgs.Empty);
    }

    private bool _mouseFocus;

    protected override void OnLostFocus(EventArgs e)
    {
        if (_editing)
        {
            _caretTimer.Stop();
            CommitText(true);
            _editing = false;
            _anchor = _caret;
            _invalid = false;
            EditCompleted?.Invoke(this, EventArgs.Empty);
        }

        base.OnLostFocus(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || _mode == ValueBoxMode.Measurement) return;
        _mouseFocus = true;
        if (!Focused) Focus();
        _mouseFocus = false;
        if (_grabChange && _mode == ValueBoxMode.Numeric && IsEditable)
        {
            _grabbing = true;
            _grabStartY = e.Y;
            _grabStartValue = _field.Value;
            Capture = true;
            return;
        }

        _caret = CaretFromX(e.X);
        if ((ModifierKeys & Keys.Shift) == 0) _anchor = _caret;
        _selecting = true;
        Capture = true;
        Invalidate();
    }

    private bool _selecting;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_grabbing)
        {
            var steps = ValueFieldModel.GrabSteps(_grabStartY - e.Y, out var fast);
            var next = _grabStartValue + steps * _field.EffectiveStep * (fast ? 10 : 1);
            if (_field.HasRange) next = Math.Clamp(next, _field.Minimum, _field.Maximum);
            Apply(next);
        }
        else if (_selecting)
        {
            _caret = CaretFromX(e.X);
            _caretOn = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_grabbing && Math.Abs(e.Y - _grabStartY) < 3 && _selectAllOnFocus) SelectAll();
        _grabbing = false;
        _selecting = false;
        Capture = false;
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (_mode != ValueBoxMode.Measurement) SelectAll();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_mode == ValueBoxMode.Numeric && Focused && IsEditable) Nudge(e.Delta > 0 ? 1 : -1, (ModifierKeys & Keys.Control) != 0);
    }

    // ---- layout and painting -----------------------------------------------------------------

    private int TextWidth(string text)
    {
        if (text.Length == 0) return 0;
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        var bar = TextRenderer.MeasureText("|", Font, Size.Empty, flags).Width;
        return TextRenderer.MeasureText(text + "|", Font, Size.Empty, flags).Width - bar;
    }

    private string Shown => _passwordChar != '\0' ? new string(_passwordChar, _buffer.Length) : IsNumber && !_editing ? _field.Text : _buffer;

    private Rectangle CaptionRect()
    {
        if (_caption.Length == 0) return Rectangle.Empty;
        if (_captionPosition == ValueBoxCaptionPosition.Top) return new Rectangle(0, 0, Width, Font.Height + S(2));
        var w = _captionWidth > 0 ? S(_captionWidth) : Chrome.MeasureText(_caption, Font) + S(10);
        return new Rectangle(0, 0, Math.Min(w, Width / 2), Height);
    }

    private Rectangle Box()
    {
        var caption = CaptionRect();
        if (caption.IsEmpty) return new Rectangle(0, 0, Width, Height);
        return _captionPosition == ValueBoxCaptionPosition.Top
            ? new Rectangle(0, caption.Bottom, Width, Math.Max(10, Height - caption.Bottom))
            : new Rectangle(caption.Right, 0, Math.Max(10, Width - caption.Width), Height);
    }

    private Rectangle TextRect(Rectangle box)
    {
        var unit = _unit.Length > 0 ? Chrome.MeasureText(_unit, Font) + S(8) : 0;
        var graph = _showRangeGraph ? S(8) : 0;
        var rect = new Rectangle(box.X + S(7), box.Y, Math.Max(4, box.Width - S(14) - unit - graph), box.Height);
        return rect;
    }

    private int TextOrigin(Rectangle text, string shown)
    {
        var w = TextWidth(shown);
        return _textAlign switch
        {
            HorizontalAlignment.Center => text.X + Math.Max(0, (text.Width - w) / 2),
            HorizontalAlignment.Right => text.X + Math.Max(0, text.Width - w),
            _ => text.X
        };
    }

    private int CaretFromX(int x)
    {
        var shown = Shown;
        var origin = TextOrigin(TextRect(Box()), shown);
        var best = 0;
        var bestDistance = int.MaxValue;
        for (var i = 0; i <= shown.Length; i++)
        {
            var d = Math.Abs(origin + TextWidth(shown.Substring(0, i)) - x);
            if (d < bestDistance) { bestDistance = d; best = i; }
        }

        return best;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var h = Font.Height + S(12) + (_caption.Length > 0 && _captionPosition == ValueBoxCaptionPosition.Top ? Font.Height + S(2) : 0);
        return new Size(Math.Max(S(80), Width), h);
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => Text + (_unit.Length > 0 ? " " + _unit : string.Empty), () => IsEditable ? AccessibleStates.None : AccessibleStates.ReadOnly,
            setter: v => Text = v, name: () => _caption.Length > 0 ? _caption : null);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var parentBack = Parent?.BackColor ?? c.Surface;
        g.Clear(parentBack);
        var caption = CaptionRect();
        if (!caption.IsEmpty) Chrome.DrawText(g, _caption, Font, caption, Enabled ? c.Text : c.Disabled, _captionPosition == ValueBoxCaptionPosition.Top ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: parentBack);
        var box = Box();
        var editable = IsEditable;
        var readOnlyLook = _mode is ValueBoxMode.Measurement or ValueBoxMode.ReadOnly or ValueBoxMode.ReadOnlyText;
        var back = readOnlyLook || !Enabled ? Chrome.Blend(c.Surface, c.Alt, 0.7) : Chrome.FieldBack(c);
        if (readOnlyLook)
        {
            Chrome.FillRounded(g, box, back, Chrome.Radius);
            Chrome.DrawRoundedBorder(g, box, Chrome.Blend(c.Border, c.Surface, 0.4), Chrome.Radius);
            if (Focused && _mode != ValueBoxMode.Measurement) Chrome.DrawFocusRing(g, box, c);
        }
        else
        {
            Chrome.DrawInputSurface(g, box, c, back, Focused, IsHovered, _invalid, Enabled);
        }

        var text = TextRect(box);
        var shown = Shown;
        var fore = !Enabled ? c.Disabled : _invalid ? c.Danger : IsModified ? (_modifiedColor.IsEmpty ? c.Warning : _modifiedColor) : c.Text;
        var origin = TextOrigin(text, shown);
        var textBack = back;
        var state = g.Save();
        g.IntersectClip(text);
        if (shown.Length == 0 && !Focused && _prompt.Length > 0)
        {
            Chrome.DrawText(g, _prompt, Font, text, c.Muted, ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: textBack);
        }
        else
        {
            var selStart = Math.Min(_caret, _anchor);
            var selEnd = Math.Max(_caret, _anchor);
            if (_editing && selEnd > selStart)
            {
                var x0 = origin + TextWidth(shown.Substring(0, selStart));
                var x1 = origin + TextWidth(shown.Substring(0, selEnd));
                using var sel = new SolidBrush(c.SelectionBack);
                g.FillRectangle(sel, x0, box.Y + S(4), Math.Max(1, x1 - x0), box.Height - S(8));
            }

            var line = new Rectangle(origin, box.Y, Math.Max(4, text.Right - origin + S(40)), box.Height);
            if (_editing && selEnd > selStart)
            {
                var before = shown.Substring(0, selStart);
                var mid = shown.Substring(selStart, selEnd - selStart);
                var after = shown.Substring(selEnd);
                var x = origin;
                x = DrawPart(g, before, x, box, fore, textBack);
                x = DrawPart(g, mid, x, box, c.SelectionText, c.SelectionBack);
                DrawPart(g, after, x, box, fore, textBack);
            }
            else
            {
                Chrome.DrawText(g, shown, Font, line, fore, ContentAlignment.MiddleLeft, back: textBack);
            }

            if (_editing && editable && _caretOn)
            {
                var cx = origin + TextWidth(shown.Substring(0, Math.Min(_caret, shown.Length)));
                using var pen = new Pen(c.Text, Math.Max(1f, S(1)));
                g.DrawLine(pen, cx, box.Y + S(5), cx, box.Bottom - S(5));
            }
        }

        g.Restore(state);
        if (_unit.Length > 0)
        {
            var unitRect = new Rectangle(box.Right - Chrome.MeasureText(_unit, Font) - S(10) - (_showRangeGraph ? S(8) : 0), box.Y, Chrome.MeasureText(_unit, Font) + S(6), box.Height);
            Chrome.DrawText(g, _unit, Font, unitRect, c.Muted, ContentAlignment.MiddleRight, back: textBack);
        }

        if (_showRangeGraph && _field.HasRange && IsNumber)
        {
            var track = new Rectangle(box.Right - S(8), box.Y + S(4), S(4), box.Height - S(8));
            var fraction = (_field.Value - _field.Minimum) / (_field.Maximum - _field.Minimum);
            Chrome.FillRounded(g, track, Chrome.Blend(c.Surface, c.Border, 0.7), S(2));
            var fill = Math.Max(S(2), (int)(track.Height * Math.Clamp(fraction, 0, 1)));
            Chrome.FillRounded(g, new Rectangle(track.X, track.Bottom - fill, track.Width, fill), IsModified ? c.Warning : c.Primary, S(2));
        }
    }

    private int DrawPart(Graphics g, string part, int x, Rectangle box, Color fore, Color back)
    {
        if (part.Length == 0) return x;
        var w = TextWidth(part);
        Chrome.DrawText(g, part, Font, new Rectangle(x, box.Y, w + S(4), box.Height), fore, ContentAlignment.MiddleLeft, back: back);
        return x + w;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _caretTimer.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>A before value and an after value side by side with an arrow between them; the after value is highlighted when it differs from the before value.</summary>
public class EnterpriseValueComparisonControl : EnterpriseControlBase
{
    private readonly EnterpriseValueBoxControl _before = new() { Mode = ValueBoxMode.ReadOnly, TabStop = false };
    private readonly EnterpriseValueBoxControl _after = new();
    private string _caption = string.Empty;
    private string _unit = string.Empty;
    private bool _readOnlyMode;

    public EnterpriseValueComparisonControl()
    {
        Size = new Size(380, 32);
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        _after.ValueChanged += (_, _) =>
        {
            Invalidate();
            AfterValueChanged?.Invoke(this, EventArgs.Empty);
        };
        _after.EditStarted += (_, _) => EditStarted?.Invoke(this, EventArgs.Empty);
        _after.EditCompleted += (_, _) => EditCompleted?.Invoke(this, EventArgs.Empty);
        Controls.Add(_before);
        Controls.Add(_after);
        LayoutParts();
    }

    [DefaultValue("")]
    [Localizable(true)]
    public string Caption
    {
        get => _caption;
        set { _caption = value ?? string.Empty; LayoutParts(); Invalidate(); }
    }

    [DefaultValue("")]
    [Localizable(true)]
    public string UnitText
    {
        get => _unit;
        set { _unit = value ?? string.Empty; LayoutParts(); Invalidate(); }
    }

    [DefaultValue(0.0)]
    public double BeforeValue
    {
        get => _before.Value;
        set
        {
            _before.Value = value;
            _after.ReferenceValue = value;
            Invalidate();
        }
    }

    [DefaultValue(0.0)]
    public double AfterValue
    {
        get => _after.Value;
        set => _after.Value = value;
    }

    [DefaultValue(0)]
    public int Precision
    {
        get => _after.Precision;
        set { _after.Precision = value; _before.Precision = value; }
    }

    public double Minimum
    {
        get => _after.Minimum;
        set => _after.Minimum = value;
    }

    public double Maximum
    {
        get => _after.Maximum;
        set => _after.Maximum = value;
    }

    /// <summary>Neither value can be edited.</summary>
    [DefaultValue(false)]
    public bool ReadOnlyMode
    {
        get => _readOnlyMode;
        set { _readOnlyMode = value; _after.Mode = value ? ValueBoxMode.ReadOnly : ValueBoxMode.Numeric; }
    }

    [Browsable(false)]
    public bool IsChanged => Math.Abs(_after.Value - _before.Value) > Math.Pow(10, -Precision) / 2;

    [Browsable(false)]
    public EnterpriseValueBoxControl BeforeBox => _before;

    [Browsable(false)]
    public EnterpriseValueBoxControl AfterBox => _after;

    public event EventHandler? AfterValueChanged;
    public event EventHandler? EditStarted;
    public event EventHandler? EditCompleted;

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        LayoutParts();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutParts();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _before.Font = Font;
        _after.Font = Font;
        LayoutParts();
    }

    private (Rectangle caption, Rectangle before, Rectangle arrow, Rectangle after, Rectangle unit) Parts()
    {
        var caption = _caption.Length > 0 ? Math.Min(Width / 3, Chrome.MeasureText(_caption, Font) + S(10)) : 0;
        var unit = _unit.Length > 0 ? Chrome.MeasureText(_unit, Font) + S(8) : 0;
        var arrow = S(28);
        var boxWidth = Math.Max(S(40), (Width - caption - unit - arrow) / 2);
        return (new Rectangle(0, 0, caption, Height), new Rectangle(caption, 0, boxWidth, Height), new Rectangle(caption + boxWidth, 0, arrow, Height),
            new Rectangle(caption + boxWidth + arrow, 0, boxWidth, Height), new Rectangle(caption + boxWidth * 2 + arrow, 0, unit, Height));
    }

    private void LayoutParts()
    {
        if (_before == null || _after == null) return;
        var p = Parts();
        _before.Bounds = p.before;
        _after.Bounds = p.after;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var back = Parent?.BackColor ?? c.Surface;
        g.Clear(back);
        var p = Parts();
        if (_caption.Length > 0) Chrome.DrawText(g, _caption, Font, p.caption, Enabled ? c.Text : c.Disabled, back: back);
        var color = IsChanged ? c.Warning : c.Muted;
        var cx = p.arrow.X + p.arrow.Width / 2;
        var cy = p.arrow.Y + p.arrow.Height / 2;
        var half = S(7);
        using var pen = new Pen(color, Math.Max(1.6f, S(2))) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        var rtl = RightToLeft == RightToLeft.Yes;
        var dir = rtl ? -1 : 1;
        g.DrawLine(pen, cx - half * dir, cy, cx + half * dir, cy);
        g.DrawLine(pen, cx + (half - S(4)) * dir, cy - S(4), cx + half * dir, cy);
        g.DrawLine(pen, cx + (half - S(4)) * dir, cy + S(4), cx + half * dir, cy);
        if (_unit.Length > 0) Chrome.DrawText(g, _unit, Font, p.unit, c.Muted, rightToLeft: RightToLeft, back: back);
    }
}
