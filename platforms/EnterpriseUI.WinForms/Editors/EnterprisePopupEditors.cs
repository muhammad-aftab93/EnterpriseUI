using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using EnterpriseUI.Editors;

namespace EnterpriseUI.WinForms;

/// <summary>Shows a control in a themed pop-up under an owner; shared by the editors that do not derive from the drop-down editor base.</summary>
internal static class EditorPopup
{
    public static ToolStripDropDown Show(Control owner, Rectangle anchor, Control content, Action<ToolStripDropDownCloseReason>? closed = null, bool focus = true)
    {
        var host = new ToolStripControlHost(content) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = content.Size };
        var drop = new ToolStripDropDown { Padding = Padding.Empty, Margin = Padding.Empty, DropShadowEnabled = true, AutoSize = true, RightToLeft = owner.RightToLeft };
        drop.Items.Add(host);
        drop.Closed += (_, e) =>
        {
            closed?.Invoke(e.CloseReason);
            void Cleanup() => drop.Dispose();
            if (owner.IsDisposed || owner.Disposing || !owner.IsHandleCreated) { Cleanup(); return; }
            try { owner.BeginInvoke(new Action(Cleanup)); }
            catch (InvalidOperationException) { Cleanup(); }
        };
        drop.Show(ChoicePopup.PopupLocation(owner, anchor, drop.GetPreferredSize(Size.Empty)));
        if (focus) content.Focus();
        return drop;
    }
}

/// <summary>Duration editor: type "1d 02:30:00", "90m" or "2.03:04:05", or open the pop-up to set days, hours, minutes and seconds.</summary>
[DefaultProperty("Value")]
[DefaultEvent("ValueChanged")]
[ToolboxItem(true)]
[Description("Drop-down editor for a TimeSpan.")]
public class EnterpriseTimeSpanPickerControl : EnterpriseDropDownEditorBase
{
    private static readonly Regex Units = new(@"^\s*(?:(?<d>\d+)\s*d)?\s*(?:(?<h>\d+)\s*h)?\s*(?:(?<m>\d+)\s*m)?\s*(?:(?<s>\d+)\s*s)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private readonly EnterpriseTimeSpanPicker _model = new();

    public EnterpriseTimeSpanPickerControl()
    {
        _model.PropertyChanged += (_, _) =>
        {
            RefreshText();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        };
        RefreshText();
    }

    [Category("Property Changed")] public event EventHandler? ValueChanged;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public EnterpriseTimeSpanPicker Model => _model;

    [Category("Data")]
    public TimeSpan Value { get => _model.Value; set => _model.Value = Clamp(value); }

    private bool ShouldSerializeValue() => _model.Value != TimeSpan.Zero;
    private void ResetValue() => _model.Value = TimeSpan.Zero;

    [Category("Behavior")] public TimeSpan Minimum { get => _model.Minimum; set { _model.Minimum = value; _model.Value = Clamp(_model.Value); } }
    [Category("Behavior")] public TimeSpan Maximum { get => _model.Maximum; set { _model.Maximum = value; _model.Value = Clamp(_model.Value); } }

    /// <summary>The amount the up and down keys add or subtract.</summary>
    [Category("Behavior")] public TimeSpan Step { get => _model.Step; set => _model.Step = value <= TimeSpan.Zero ? TimeSpan.FromMinutes(1) : value; }

    private bool ShouldSerializeMinimum() => _model.Minimum != TimeSpan.Zero;
    private void ResetMinimum() => _model.Minimum = TimeSpan.Zero;
    private bool ShouldSerializeMaximum() => _model.Maximum != TimeSpan.FromDays(365);
    private void ResetMaximum() => _model.Maximum = TimeSpan.FromDays(365);
    private bool ShouldSerializeStep() => _model.Step != TimeSpan.FromMinutes(15);
    private void ResetStep() => _model.Step = TimeSpan.FromMinutes(15);

    private TimeSpan Clamp(TimeSpan value) => value < _model.Minimum ? _model.Minimum : value > _model.Maximum ? _model.Maximum : value;

    /// <summary>Text of a duration: "hh:mm:ss", with a leading "Nd " when it is a day or longer.</summary>
    public static string Format(TimeSpan value)
    {
        var sign = value < TimeSpan.Zero ? "-" : string.Empty;
        value = value.Duration();
        var time = $"{value.Hours:00}:{value.Minutes:00}:{value.Seconds:00}";
        return value.Days > 0 ? $"{sign}{value.Days}d {time}" : sign + time;
    }

    /// <summary>Parses "1d 02:30:00", "2.03:04:05", "02:30" or unit text such as "1d 2h 30m".</summary>
    public static bool TryParse(string text, out TimeSpan value)
    {
        value = default;
        var trimmed = text.Trim();
        if (trimmed.Length == 0) return false;
        var match = Regex.Match(trimmed, @"^(?<d>\d+)\s*d\s+(?<t>\d{1,2}:\d{2}(?::\d{2})?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (match.Success && int.TryParse(match.Groups["d"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var days) && TimeSpan.TryParse(match.Groups["t"].Value, CultureInfo.InvariantCulture, out var time))
        {
            value = TimeSpan.FromDays(days) + time;
            return true;
        }

        if (TimeSpan.TryParse(trimmed, CultureInfo.CurrentCulture, out value)) return true;
        var units = Units.Match(trimmed);
        if (!units.Success || !units.Groups.Cast<Group>().Skip(1).Any(g => g.Success)) return false;
        int Part(string name) => units.Groups[name].Success ? int.Parse(units.Groups[name].Value, CultureInfo.InvariantCulture) : 0;
        value = new TimeSpan(Part("d"), Part("h"), Part("m"), Part("s"));
        return true;
    }

    protected override bool TryCommitText(string text)
    {
        if (!TryParse(text, out var parsed) || parsed < _model.Minimum || parsed > _model.Maximum) return false;
        _model.Value = parsed;
        return true;
    }

    protected override void RefreshText() => SetDisplayText(Format(_model.Value));
    protected override void StepValue(int direction) => _model.AddMinutes(direction * _model.Step.TotalMinutes);

    protected override Control CreatePopupContent() => new TimeSpanPanel(_model.Value, _model.Minimum, _model.Maximum, value => _model.Value = Clamp(value));

    private sealed class TimeSpanPanel : EnterpriseControlBase
    {
        private readonly EnterpriseSpinEditorControl _days = new() { Minimum = 0, Maximum = 9999, Width = 80 };
        private readonly EnterpriseSpinEditorControl _hours = new() { Minimum = 0, Maximum = 23, Width = 80 };
        private readonly EnterpriseSpinEditorControl _minutes = new() { Minimum = 0, Maximum = 59, Width = 80 };
        private readonly EnterpriseSpinEditorControl _seconds = new() { Minimum = 0, Maximum = 59, Width = 80 };
        private readonly Action<TimeSpan> _apply;
        private bool _loading = true;

        public TimeSpanPanel(TimeSpan value, TimeSpan minimum, TimeSpan maximum, Action<TimeSpan> apply)
        {
            _ = minimum;
            _days.Maximum = Math.Max(0, (decimal)maximum.TotalDays);
            _apply = apply;
            var negative = value < TimeSpan.Zero;
            value = negative ? TimeSpan.Zero : value;
            _days.Value = value.Days;
            _hours.Value = value.Hours;
            _minutes.Value = value.Minutes;
            _seconds.Value = value.Seconds;
            Size = new Size(S(240), S(124));
            TabStop = true;
            var captions = new[] { "Days", "Hours", "Minutes", "Seconds" };
            var editors = new[] { _days, _hours, _minutes, _seconds };
            for (var i = 0; i < editors.Length; i++)
            {
                editors[i].Height = S(30);
                editors[i].ValueChanged += (_, _) => Apply();
                Controls.Add(editors[i]);
            }

            _captions = captions;
            LayoutEditors();
            _loading = false;
        }

        private readonly string[] _captions;

        private void LayoutEditors()
        {
            var editors = new[] { _days, _hours, _minutes, _seconds };
            var cellW = (Width - S(8)) / 2;
            for (var i = 0; i < 4; i++)
            {
                var col = i % 2;
                var row = i / 2;
                editors[i].SetBounds(S(4) + col * cellW + S(4), S(8) + row * S(56) + S(18), cellW - S(8), S(30));
            }
        }

        private void Apply()
        {
            if (_loading) return;
            _apply(new TimeSpan((int)_days.Value, (int)_hours.Value, (int)_minutes.Value, (int)_seconds.Value));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_captions is not null) LayoutEditors();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Chrome.Prepare(g);
            g.Clear(Colors.Surface);
            using (var border = new Pen(Colors.Border)) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            var cellW = (Width - S(8)) / 2;
            for (var i = 0; i < 4; i++)
                Chrome.DrawText(g, _captions[i], Font, new Rectangle(S(8) + i % 2 * cellW, S(8) + i / 2 * S(56), cellW - S(8), S(18)), Colors.Muted);
        }
    }
}

/// <summary>Color editor with a swatch and the hex value; the pop-up offers a palette, recent colors and the full color dialog.</summary>
[DefaultProperty("Value")]
[DefaultEvent("ValueChanged")]
[ToolboxItem(true)]
[Description("Drop-down editor for a color.")]
public class EnterpriseColorBoxControl : EnterpriseControlBase
{
    private readonly ColorPicker _model = new();
    private Color _value = Color.Empty;
    private bool _hasError;
    private bool _readOnly;
    private ToolStripDropDown? _popup;
    private long _closedAt;

    public EnterpriseColorBoxControl()
    {
        Size = new Size(200, 34);
        AccessibleRole = AccessibleRole.ComboBox;
    }

    [Category("Property Changed")] public event EventHandler? ValueChanged;

    /// <summary>The selected color; <see cref="Color.Empty"/> means none.</summary>
    [Category("Data"), DefaultValue(typeof(Color), "")]
    public Color Value
    {
        get => _value;
        set
        {
            if (_value == value) return;
            _value = value;
            if (!value.IsEmpty)
            {
                var hex = ToHex(value);
                _model.RecentColors.RemoveAll(c => string.Equals(c, hex, StringComparison.OrdinalIgnoreCase));
                _model.RecentColors.Insert(0, hex);
                if (_model.RecentColors.Count > 8) _model.RecentColors.RemoveRange(8, _model.RecentColors.Count - 8);
            }

            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ColorPicker Model => _model;

    [Category("Behavior"), DefaultValue(false)]
    public bool ReadOnly { get => _readOnly; set { _readOnly = value; Invalidate(); } }

    [Category("Appearance"), DefaultValue(false)]
    public bool HasError { get => _hasError; set { _hasError = value; Invalidate(); } }

    [Category("Appearance"), DefaultValue("None"), Localizable(true)]
    public string EmptyText { get; set; } = "None";

    [AllowNull]
    public override string Text
    {
        get => _value.IsEmpty ? string.Empty : ToHex(_value);
        set
        {
            if (string.IsNullOrWhiteSpace(value)) Value = Color.Empty;
            else if (TryParse(value, out var color)) Value = color;
            else { _hasError = true; Invalidate(); }
        }
    }

    public static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    public static bool TryParse(string text, out Color color)
    {
        color = Color.Empty;
        var trimmed = text.Trim();
        try
        {
            if (trimmed.StartsWith("#", StringComparison.Ordinal) && (trimmed.Length == 7 || trimmed.Length == 4))
            {
                if (trimmed.Length == 4) trimmed = "#" + string.Concat(trimmed.Skip(1).Select(c => new string(c, 2)));
                color = Color.FromArgb(255, ColorTranslator.FromHtml(trimmed));
                return true;
            }

            var named = Color.FromName(trimmed);
            if (named.IsKnownColor) { color = named; return true; }
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException) { }

        return false;
    }

    public void ShowDropDown()
    {
        if (!Enabled || _readOnly || _popup is not null) return;
        var panel = new ColorPalettePanel(Colors, _model.RecentColors.Select(h => TryParse(h, out var c) ? c : Color.Empty).Where(c => !c.IsEmpty).ToList(), _value, picked =>
        {
            _popup?.Close();
            Value = picked;
        }, () =>
        {
            _popup?.Close();
            using var dialog = new EnterpriseColorDialog();
            if (!_value.IsEmpty) dialog.SelectedColor = _value;
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) Value = dialog.SelectedColor;
        }, () =>
        {
            _popup?.Close();
            Value = Color.Empty;
        });
        Invalidate();
        _popup = EditorPopup.Show(this, new Rectangle(0, 0, Width, Height), panel, _ =>
        {
            _popup = null;
            _closedAt = Environment.TickCount64;
            Invalidate();
        });
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Down or Keys.F4 or Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.F4 or Keys.Enter or Keys.Space || (e.KeyCode == Keys.Down && e.Alt))
        {
            ShowDropDown();
            e.Handled = true;
        }
        else if (e.KeyCode is Keys.Delete or Keys.Back && !_readOnly)
        {
            Value = Color.Empty;
            e.Handled = true;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        if (_popup is not null) _popup.Close();
        else if (Environment.TickCount64 - _closedAt > 250) ShowDropDown();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ValueAccessibleObject(this, () => _value.IsEmpty ? EmptyText : ToHex(_value), () => AccessibleStates.None);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        var rect = new Rectangle(0, 0, Width, Height);
        Chrome.DrawInputSurface(g, rect, Colors, Enabled ? Colors.Surface : Chrome.Blend(Colors.Surface, Colors.Header, 0.5), Focused || _popup is not null, IsHovered, _hasError, Enabled);
        var rtl = Rtl.On(this);
        var swatch = Rtl.Mirror(new Rectangle(S(8), (Height - S(18)) / 2, S(26), S(18)), Width, rtl);
        PaintSwatch(g, swatch, _value, Colors, S(Math.Min(3, Chrome.Radius)));
        var text = _value.IsEmpty ? EmptyText : ToHex(_value);
        Chrome.DrawText(g, text, Font, Rtl.Mirror(new Rectangle(S(42), 0, Math.Max(0, Width - S(76)), Height), Width, rtl), _value.IsEmpty || !Enabled ? Colors.Muted : Colors.Text, rightToLeft: RightToLeft);
        Chrome.DrawChevron(g, Rtl.Mirror(new Rectangle(Width - S(30), 0, S(24), Height), Width, rtl), _popup is null ? ChevronDirection.Down : ChevronDirection.Up, Colors.Muted);
    }

    internal static void PaintSwatch(Graphics g, Rectangle area, Color color, ControlColors colors, int radius)
    {
        if (color.IsEmpty)
        {
            Chrome.FillRounded(g, area, colors.Surface, radius);
            using var pen = new Pen(colors.Danger, 1.5f);
            g.DrawLine(pen, area.X + 2, area.Bottom - 3, area.Right - 3, area.Y + 2);
        }
        else Chrome.FillRounded(g, area, color, radius);
        Chrome.DrawRoundedBorder(g, area, colors.Border, radius);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _popup?.Close();
        base.Dispose(disposing);
    }

    private sealed class ColorPalettePanel : EnterpriseControlBase
    {
        private static readonly string[] Hues = { "#D13438", "#F7630C", "#FFB900", "#107C10", "#038387", "#0078D4", "#5C2D91", "#E3008C" };
        private const int Columns = 8;
        private readonly List<Color> _swatches = new();
        private readonly List<Color> _recent;
        private readonly Color _selected;
        private readonly Action<Color> _pick;
        private readonly Action _more;
        private readonly Action _none;
        private int _hot = -1;

        public ColorPalettePanel(ControlColors _, List<Color> recent, Color selected, Action<Color> pick, Action more, Action none)
        {
            _recent = recent;
            _selected = selected;
            _pick = pick;
            _more = more;
            _none = none;
            for (var i = 0; i < Columns; i++) _swatches.Add(Chrome.Blend(Color.White, Color.Black, i / (double)(Columns - 1)));
            foreach (var amount in new[] { 0.55, 0.3, 0.0, -0.3 })
                foreach (var hue in Hues)
                {
                    var color = ColorTranslator.FromHtml(hue);
                    _swatches.Add(amount > 0 ? Chrome.Blend(color, Color.White, amount) : amount < 0 ? Chrome.Blend(color, Color.Black, -amount) : color);
                }

            TabStop = true;
            Size = new Size(Pad * 2 + Columns * Cell, TitleH + 5 * Cell + (recent.Count > 0 ? TitleH + Cell : 0) + FooterH + Pad);
        }

        private int Pad => S(8);
        private int Cell => S(26);
        private int TitleH => S(22);
        private int FooterH => S(34);
        private int RecentTop => TitleH + 5 * Cell + Pad / 2;
        private Rectangle SwatchRect(int index) => new(Pad + index % Columns * Cell, TitleH + index / Columns * Cell, Cell, Cell);
        private Rectangle RecentRect(int index) => new(Pad + index * Cell, RecentTop + TitleH, Cell, Cell);
        private Rectangle MoreRect => new(Pad, Height - FooterH, Width - Pad * 2 - S(64), FooterH - S(6));
        private Rectangle NoneRect => new(Width - Pad - S(60), Height - FooterH, S(60), FooterH - S(6));

        private int Hit(Point p)
        {
            for (var i = 0; i < _swatches.Count; i++) if (SwatchRect(i).Contains(p)) return i;
            for (var i = 0; i < _recent.Count; i++) if (RecentRect(i).Contains(p)) return 100 + i;
            return MoreRect.Contains(p) ? 200 : NoneRect.Contains(p) ? 201 : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var hit = Hit(e.Location);
            if (hit == _hot) return;
            _hot = hit;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hot = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var hit = Hit(e.Location);
            if (hit is >= 0 and < 100) _pick(_swatches[hit]);
            else if (hit is >= 100 and < 200) _pick(_recent[hit - 100]);
            else if (hit == 200) _more();
            else if (hit == 201) _none();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Chrome.Prepare(g);
            g.Clear(Colors.Surface);
            using (var border = new Pen(Colors.Border)) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            Chrome.DrawText(g, "Palette", BoldFont, new Rectangle(Pad, 0, Width - Pad * 2, TitleH), Colors.Muted);
            for (var i = 0; i < _swatches.Count; i++) PaintCell(g, SwatchRect(i), _swatches[i], _hot == i);
            if (_recent.Count > 0)
            {
                Chrome.DrawText(g, "Recent", BoldFont, new Rectangle(Pad, RecentTop, Width - Pad * 2, TitleH), Colors.Muted);
                for (var i = 0; i < _recent.Count; i++) PaintCell(g, RecentRect(i), _recent[i], _hot == 100 + i);
            }

            foreach (var (rect, text, index) in new[] { (MoreRect, "More colors...", 200), (NoneRect, "None", 201) })
            {
                if (_hot == index) Chrome.FillRounded(g, rect, Colors.HoverBack, Chrome.Radius);
                Chrome.DrawText(g, text, Font, rect, Colors.Primary, ContentAlignment.MiddleCenter);
            }
        }

        private void PaintCell(Graphics g, Rectangle cell, Color color, bool hot)
        {
            var swatch = Rectangle.Inflate(cell, -S(3), -S(3));
            Chrome.FillRounded(g, swatch, color, S(2));
            Chrome.DrawRoundedBorder(g, swatch, Colors.Border, S(2));
            var selected = !_selected.IsEmpty && _selected.ToArgb() == color.ToArgb();
            if (selected || hot) Chrome.DrawRoundedBorder(g, Rectangle.Inflate(cell, -S(1), -S(1)), selected ? Colors.FocusRing : Colors.Muted, S(3), selected ? 2f : 1f);
        }
    }
}

/// <summary>Numeric editor with a calculator pop-up; typed text may also be an expression such as "12*(3+4)".</summary>
[DefaultProperty("Value")]
[DefaultEvent("ValueChanged")]
[ToolboxItem(true)]
[Description("Drop-down editor with a calculator.")]
public class EnterpriseCalculatorDropDownControl : EnterpriseDropDownEditorBase
{
    private readonly EnterpriseCalculatorDropDown _engine = new();
    private decimal _value;

    public EnterpriseCalculatorDropDownControl() => RefreshText();

    [Category("Property Changed")] public event EventHandler? ValueChanged;

    [Category("Data"), DefaultValue(typeof(decimal), "0")]
    public decimal Value
    {
        get => _value;
        set
        {
            if (value == _value) { RefreshText(); return; }
            _value = value;
            _engine.Value = value;
            RefreshText();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [Browsable(false)] public IReadOnlyList<string> History => _engine.CalculationHistory;

    protected override bool TryCommitText(string text)
    {
        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out var number)) { Value = number; return true; }
        try
        {
            Value = _engine.EvaluateExpression(text.Replace(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, ".", StringComparison.Ordinal));
            return true;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or DivideByZeroException or OverflowException or ArgumentException)
        {
            return false;
        }
    }

    protected override void RefreshText() => SetDisplayText(_value.ToString("0.############################", CultureInfo.CurrentCulture));
    protected override void StepValue(int direction) => Value = _value + direction;

    protected override Control CreatePopupContent()
    {
        var pad = new EnterpriseCalculatorPad { Value = _value, Size = new Size(Math.Max(S(250), Width), S(340)) };
        pad.ValueChanged += (_, _) => Value = pad.Value;
        return pad;
    }
}

/// <summary>Drop-down list whose items have check boxes; the text lists the checked items. Items are any objects shown through <see cref="DisplayMember"/>.</summary>
[DefaultEvent("CheckedItemsChanged")]
[ToolboxItem(true)]
[Description("Drop-down list with check boxes.")]
public class EnterpriseCheckedDropDownListControl : EnterpriseDropDownEditorBase
{
    private sealed class Entry
    {
        public Entry(string text, object? source, bool isAll = false) { Text = text; Source = source; IsAll = isAll; }
        public string Text { get; }
        public object? Source { get; }
        public bool IsAll { get; }
    }

    private readonly List<object> _items = new();
    private readonly HashSet<object> _checked = new();
    private string _displayMember = string.Empty;
    private bool _showAll = true;
    private int _maxNames = 3;

    public EnterpriseCheckedDropDownListControl()
    {
        ReadOnly = true;
        PlaceholderText = "Select...";
        RefreshText();
    }

    [Category("Behavior")] public event EventHandler? CheckedItemsChanged;

    /// <summary>The property of the items shown as text; empty uses ToString.</summary>
    [Category("Data"), DefaultValue("")]
    public string DisplayMember { get => _displayMember; set { _displayMember = value ?? string.Empty; RefreshText(); } }

    /// <summary>Adds a "(Select all)" row at the top of the list.</summary>
    [Category("Behavior"), DefaultValue(true)]
    public bool ShowCheckAllItem { get => _showAll; set => _showAll = value; }

    /// <summary>How many item names the text lists before it shows a count instead.</summary>
    [Category("Behavior"), DefaultValue(3)]
    public int MaxDisplayedNames { get => _maxNames; set { _maxNames = Math.Max(1, value); RefreshText(); } }

    [Browsable(false)] public IReadOnlyList<object> Items => _items;
    [Browsable(false)] public IReadOnlyList<object> CheckedItems => _items.Where(_checked.Contains).ToList();

    public void SetItems(IEnumerable<object> items)
    {
        _items.Clear();
        _checked.Clear();
        _items.AddRange(items);
        RefreshText();
        CheckedItemsChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool GetItemChecked(object item) => _checked.Contains(item);

    public void SetItemChecked(object item, bool value)
    {
        if (!_items.Contains(item) || _checked.Contains(item) == value) return;
        if (value) _checked.Add(item);
        else _checked.Remove(item);
        RefreshText();
        CheckedItemsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void CheckAll()
    {
        foreach (var item in _items) _checked.Add(item);
        RefreshText();
        CheckedItemsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void UncheckAll()
    {
        _checked.Clear();
        RefreshText();
        CheckedItemsChanged?.Invoke(this, EventArgs.Empty);
    }

    private string TextOf(object item) => MemberAccess.Text(item, _displayMember.Length == 0 ? null : _displayMember) is { Length: > 0 } text ? text : Convert.ToString(item, CultureInfo.CurrentCulture) ?? string.Empty;

    protected override bool TryCommitText(string text) => true;

    protected override void RefreshText()
    {
        var items = CheckedItems;
        if (items.Count == 0) SetDisplayText(string.Empty);
        else if (items.Count == _items.Count && items.Count > 1) SetDisplayText("All (" + items.Count.ToString(CultureInfo.CurrentCulture) + ")");
        else if (items.Count <= _maxNames) SetDisplayText(string.Join(", ", items.Select(TextOf)));
        else SetDisplayText(items.Count.ToString(CultureInfo.CurrentCulture) + " items selected");
    }

    protected override Control CreatePopupContent()
    {
        var list = new EnterpriseCheckedListBoxControl { ItemHeight = 28, DisplayMember = nameof(Entry.Text), SelectionMode = ListSelectionMode.One };
        var entries = new List<Entry>();
        if (_showAll && _items.Count > 1) entries.Add(new Entry("(Select all)", null, true));
        entries.AddRange(_items.Select(item => new Entry(TextOf(item), item)));
        list.AddRange(entries.Cast<object>());
        var syncing = true;
        void SyncAll()
        {
            if (!_showAll || _items.Count <= 1) return;
            var all = _items.All(_checked.Contains);
            if (list.GetItemChecked(0) != all) list.SetItemChecked(0, all);
        }

        for (var i = 0; i < entries.Count; i++) if (!entries[i].IsAll && _checked.Contains(entries[i].Source!)) list.SetItemChecked(i, true);
        SyncAll();
        syncing = false;

        list.ItemCheck += (_, args) =>
        {
            if (syncing || args.Index < 0 || args.Index >= entries.Count) return;
            var entry = entries[args.Index];
            var on = args.NewValue == CheckState.Checked;
            syncing = true;
            try
            {
                if (entry.IsAll)
                {
                    for (var i = 0; i < entries.Count; i++)
                    {
                        if (entries[i].IsAll) continue;
                        if (on) _checked.Add(entries[i].Source!);
                        else _checked.Remove(entries[i].Source!);
                        list.SetItemChecked(i, on);
                    }
                }
                else
                {
                    if (on) _checked.Add(entry.Source!);
                    else _checked.Remove(entry.Source!);
                    var all = _items.All(_checked.Contains);
                    if (_showAll && _items.Count > 1 && list.GetItemChecked(0) != all) list.SetItemChecked(0, all);
                }
            }
            finally { syncing = false; }

            RefreshText();
            CheckedItemsChanged?.Invoke(this, EventArgs.Empty);
        };

        var rows = Math.Min(Math.Max(1, entries.Count), 8);
        list.Size = new Size(Math.Max(Width, S(200)), rows * S(28) + 2);
        return list;
    }
}

/// <summary>Combo box whose pop-up shows several columns; typing filters the rows. Bind <see cref="DataSource"/> and add columns with <see cref="AddColumn"/>.</summary>
[DefaultEvent("SelectionChanged")]
[ToolboxItem(true)]
[Description("Combo box with a multi-column drop-down.")]
public class EnterpriseMultiColumnComboBoxControl : EnterpriseDropDownEditorBase
{
    private readonly List<(string Field, string Title, int Width)> _columns = new();
    private IList? _data;
    private object? _selected;
    private string _displayMember = string.Empty;
    private string _valueMember = string.Empty;
    private EnterpriseListViewControl? _grid;
    private bool _autoFilter = true;
    private bool _updating;

    public EnterpriseMultiColumnComboBoxControl()
    {
        Size = new Size(260, 34);
        InnerTextBox.TextChanged += (_, _) =>
        {
            if (_updating || ReadOnly || !_autoFilter) return;
            if (!IsDropDownOpen && InnerTextBox.Focused) ShowDropDown();
            ApplyFilter();
        };
        InnerTextBox.KeyDown += (_, e) =>
        {
            if (_grid is null || !IsDropDownOpen) return;
            switch (e.KeyCode)
            {
                case Keys.Down: MoveSelection(1); e.Handled = true; e.SuppressKeyPress = true; break;
                case Keys.Up: MoveSelection(-1); e.Handled = true; e.SuppressKeyPress = true; break;
                case Keys.Enter when _grid.Items.Count > 0:
                    PickCurrent();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    break;
            }
        };
    }

    [Category("Behavior")] public event EventHandler? SelectionChanged;

    /// <summary>The rows: any list of objects; columns read their properties by name.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IList? DataSource
    {
        get => _data;
        set { _data = value; _selected = null; RefreshText(); }
    }

    /// <summary>The property shown in the text part; defaults to the first column.</summary>
    [Category("Data"), DefaultValue("")]
    public string DisplayMember { get => _displayMember; set { _displayMember = value ?? string.Empty; RefreshText(); } }

    [Category("Data"), DefaultValue("")]
    public string ValueMember { get => _valueMember; set => _valueMember = value ?? string.Empty; }

    /// <summary>Filters the rows while the user types.</summary>
    [Category("Behavior"), DefaultValue(true)]
    public bool AutoFilter { get => _autoFilter; set => _autoFilter = value; }

    [Category("Layout"), DefaultValue(420)] public int DropDownWidth { get; set; } = 420;
    [Category("Layout"), DefaultValue(260)] public int DropDownHeight { get; set; } = 260;

    public void AddColumn(string field, string title, int width = 120) => _columns.Add((field, title, width));

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public object? SelectedItem
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value)) return;
            _selected = value;
            RefreshText();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [Browsable(false)]
    public object? SelectedValue => _selected is null ? null : _valueMember.Length == 0 ? _selected : MemberAccess.Read(_selected, _valueMember);

    private string DisplayField => _displayMember.Length > 0 ? _displayMember : _columns.Count > 0 ? _columns[0].Field : string.Empty;

    private string TextOf(object row) => DisplayField.Length == 0 ? Convert.ToString(row, CultureInfo.CurrentCulture) ?? string.Empty : MemberAccess.Text(row, DisplayField);

    protected override bool TryCommitText(string text)
    {
        if (text.Length == 0) { SelectedItem = null; return true; }
        if (_data is null) return false;
        foreach (var row in _data)
        {
            if (row is not null && string.Equals(TextOf(row), text, StringComparison.CurrentCultureIgnoreCase)) { SelectedItem = row; return true; }
        }

        return false;
    }

    protected override void RefreshText()
    {
        _updating = true;
        try { SetDisplayText(_selected is null ? string.Empty : TextOf(_selected)); }
        finally { _updating = false; }
    }

    protected override Control CreatePopupContent()
    {
        var grid = new EnterpriseListViewControl { View = ListViewMode.Details, RowHeight = 28, SelectionMode = ListSelectionMode.One, EmptyText = "No matches" };
        if (_columns.Count == 0 && _data is { Count: > 0 } && _data[0] is { } sample)
            foreach (var property in TypeDescriptor.GetProperties(sample).Cast<PropertyDescriptor>().Take(4)) grid.AddColumn(property.DisplayName, 120, property.Name);
        foreach (var (field, title, width) in _columns) grid.AddColumn(title, width, field);
        if (_data is not null)
        {
            foreach (var row in _data)
            {
                if (row is null) continue;
                var cells = grid.Columns.Select(column => MemberAccess.Text(row, column.Field)).ToArray();
                var item = new EnterpriseListViewItem(cells.Length > 0 ? cells[0] : TextOf(row), cells.Skip(1).ToArray()) { Tag = row };
                grid.Items.Add(item);
            }
        }

        grid.ItemActivate += (_, item) => Pick(item);
        grid.Size = new Size(Math.Max(Width, S(DropDownWidth)), S(DropDownHeight));
        _grid = grid;
        ApplyFilter();
        if (_selected is not null)
        {
            var current = grid.Items.FirstOrDefault(i => ReferenceEquals(i.Tag, _selected));
            if (current is not null) grid.SelectItem(current);
        }

        DropDownClosed += OnClosed;
        void OnClosed(object? sender, EventArgs e)
        {
            DropDownClosed -= OnClosed;
            _grid = null;
        }

        return grid;
    }

    private void ApplyFilter()
    {
        if (_grid is null) return;
        var text = InnerTextBox.Text.Trim();
        var selectedText = _selected is null ? string.Empty : TextOf(_selected);
        if (!_autoFilter || text.Length == 0 || string.Equals(text, selectedText, StringComparison.CurrentCultureIgnoreCase)) _grid.Filter = null;
        else
        {
            var grid = _grid;
            _grid.Filter = item => Enumerable.Range(0, grid.Columns.Count).Any(i => grid.GetCellText(item, i).IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0);
        }
    }

    private void MoveSelection(int direction)
    {
        if (_grid is null || _grid.Items.Count == 0) return;
        var visible = _grid.Items.Where(i => _grid.Filter is null || _grid.Filter(i)).ToList();
        if (visible.Count == 0) return;
        var index = _grid.SelectedItem is { } current ? visible.IndexOf(current) : -1;
        _grid.SelectItem(visible[Math.Max(0, Math.Min(visible.Count - 1, index + direction))]);
    }

    private void PickCurrent()
    {
        if (_grid?.SelectedItem is { } item) Pick(item);
        else if (_grid is not null && _grid.Items.FirstOrDefault(i => _grid.Filter is null || _grid.Filter(i)) is { } first) Pick(first);
    }

    private void Pick(EnterpriseListViewItem item)
    {
        SelectedItem = item.Tag;
        CloseDropDown();
    }
}
