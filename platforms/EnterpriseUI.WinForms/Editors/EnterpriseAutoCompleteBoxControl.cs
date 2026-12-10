using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using EnterpriseUI.Editors;
using TextBox = System.Windows.Forms.TextBox;

namespace EnterpriseUI.WinForms;

/// <summary>
/// Text box that suggests matches while the user types. In tokenized mode every accepted entry becomes a removable chip,
/// so the control edits a list such as e-mail recipients or tags.
/// </summary>
[DefaultProperty("Text")]
[DefaultEvent("TokensChanged")]
[ToolboxItem(true)]
[Description("Text box with suggestions and optional tokens.")]
public class EnterpriseAutoCompleteBoxControl : EnterpriseControlBase
{
    private readonly EnterpriseAutoCompleteBox _model = new();
    private readonly TextBox _text = new() { BorderStyle = BorderStyle.None };
    private readonly List<(Rectangle Chip, Rectangle Close, string Token)> _chips = new();
    private ToolStripDropDown? _popup;
    private EnterpriseListControl? _list;
    private bool _tokenized;
    private bool _allowCustom = true;
    private bool _hasError;
    private bool _layoutBusy;
    private int _minChars = 1;
    private int _maxItems = 8;
    private int _hotClose = -1;
    private bool _syncing;

    public EnterpriseAutoCompleteBoxControl()
    {
        Size = new Size(300, 34);
        TabStop = false;
        AccessibleRole = AccessibleRole.ComboBox;
        _text.GotFocus += (_, _) => Invalidate();
        _text.LostFocus += (_, _) =>
        {
            ClosePopup();
            Invalidate();
        };
        _text.TextChanged += OnTextBoxChanged;
        _text.KeyDown += OnTextBoxKeyDown;
        _text.KeyPress += OnTextBoxKeyPress;
        _text.MouseEnter += (_, _) => OnMouseEnter(EventArgs.Empty);
        _text.MouseLeave += (_, _) => OnMouseLeave(EventArgs.Empty);
        Controls.Add(_text);
        OnThemeApplied();
        RelayoutChips();
    }

    /// <summary>Raised when a token is added or removed.</summary>
    [Category("Behavior")] public event EventHandler? TokensChanged;

    /// <summary>Raised when the user accepts a suggestion.</summary>
    [Category("Behavior")] public event EventHandler<string>? SuggestionSelected;

    /// <summary>The candidate entries.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IList<string> Suggestions => _model.SuggestionsSource;

    [Browsable(false)] public IReadOnlyList<string> Tokens => _model.SelectedTokens;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public EnterpriseAutoCompleteBox Model => _model;

    /// <summary>Turns accepted entries into chips; the text box then holds only the entry being typed.</summary>
    [Category("Behavior"), DefaultValue(false)]
    public bool TokenizedMode
    {
        get => _tokenized;
        set { _tokenized = value; RelayoutChips(); Invalidate(); }
    }

    /// <summary>Matches only the start of the suggestions instead of any part.</summary>
    [Category("Behavior"), DefaultValue(false)]
    public bool StartsWithMode { get => _model.StartsWithMode; set => _model.StartsWithMode = value; }

    /// <summary>Lets the user add entries that are not in <see cref="Suggestions"/>.</summary>
    [Category("Behavior"), DefaultValue(true)]
    public bool AllowCustomTokens { get => _allowCustom; set => _allowCustom = value; }

    /// <summary>The character that ends a token while typing.</summary>
    [Category("Behavior"), DefaultValue(';')]
    public char TokenDelimiter { get => _model.TokenDelimiter; set => _model.TokenDelimiter = value; }

    [Category("Behavior"), DefaultValue(1)]
    public int MinimumCharacters { get => _minChars; set => _minChars = Math.Max(0, value); }

    [Category("Behavior"), DefaultValue(8)]
    public int MaxDropDownItems { get => _maxItems; set => _maxItems = Math.Max(1, value); }

    [Category("Appearance"), DefaultValue(""), Localizable(true)]
    public string PlaceholderText { get => _text.PlaceholderText; set => _text.PlaceholderText = value ?? string.Empty; }

    [Category("Behavior"), DefaultValue(false)]
    public bool ReadOnly
    {
        get => _text.ReadOnly;
        set { _text.ReadOnly = value; OnThemeApplied(); Invalidate(); }
    }

    [Category("Appearance"), DefaultValue(false)]
    public bool HasError { get => _hasError; set { _hasError = value; Invalidate(); } }

    /// <summary>The entry being typed.</summary>
    [AllowNull]
    public override string Text
    {
        get => _text.Text;
        set => _text.Text = value ?? string.Empty;
    }

    [Browsable(false)] public TextBox InnerTextBox => _text;

    public void AddToken(string token)
    {
        var value = token?.Trim();
        if (string.IsNullOrEmpty(value) || _model.SelectedTokens.Contains(value, StringComparer.OrdinalIgnoreCase)) return;
        if (!_allowCustom && !_model.SuggestionsSource.Contains(value, StringComparer.OrdinalIgnoreCase)) return;
        _model.AddToken(value);
        RelayoutChips();
        Invalidate();
        TokensChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool RemoveToken(string token)
    {
        var index = _model.SelectedTokens.FindIndex(t => string.Equals(t, token, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return false;
        _model.SelectedTokens.RemoveAt(index);
        RelayoutChips();
        Invalidate();
        TokensChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void ClearTokens()
    {
        if (_model.SelectedTokens.Count == 0) return;
        _model.SelectedTokens.Clear();
        RelayoutChips();
        Invalidate();
        TokensChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---- suggestions ----

    private void OnTextBoxChanged(object? sender, EventArgs e)
    {
        if (_syncing) return;
        if (_hasError) _hasError = false;
        _model.SearchText = _text.Text;
        OnTextChanged(e);
        if (_text.ReadOnly || !_text.Focused) { RelayoutChips(); Invalidate(); return; }
        ShowSuggestions();
        RelayoutChips();
        Invalidate();
    }

    private IReadOnlyList<string> Matches() =>
        _text.Text.Trim().Length < _minChars
            ? Array.Empty<string>()
            : _model.GetFilteredSuggestions().Where(s => !_tokenized || !_model.SelectedTokens.Contains(s, StringComparer.OrdinalIgnoreCase)).Take(200).ToList();

    private void ShowSuggestions()
    {
        var matches = Matches();
        if (matches.Count == 0) { ClosePopup(); return; }
        if (_popup is not null && _list is not null)
        {
            var current = _list.Items.Select(i => i.ToString()).ToList();
            if (current.SequenceEqual(matches)) return;
            ClosePopup();
        }

        var list = new EnterpriseListControl { ItemHeight = 28, SelectionMode = ListSelectionMode.One };
        list.AddRange(matches.Cast<object>());
        list.SelectedIndex = 0;
        list.ItemClick += (_, i) => Accept(i);
        list.ItemActivate += (_, i) => Accept(i);
        list.Size = new Size(Math.Max(Width, S(160)), Math.Min(matches.Count, _maxItems) * S(28) + 2);
        _list = list;
        _popup = EditorPopup.Show(this, new Rectangle(0, 0, Width, Height), list, _ =>
        {
            _popup = null;
            _list = null;
        }, focus: false);
    }

    private void ClosePopup()
    {
        var popup = _popup;
        _popup = null;
        _list = null;
        popup?.Close();
    }

    private void Accept(int index)
    {
        if (_list is null || index < 0 || index >= _list.Count) return;
        var value = _list.Items[index]?.ToString() ?? string.Empty;
        ClosePopup();
        CommitValue(value);
        SuggestionSelected?.Invoke(this, value);
    }

    private void CommitValue(string value)
    {
        if (_tokenized)
        {
            _syncing = true;
            try { _text.Text = string.Empty; }
            finally { _syncing = false; }
            AddToken(value);
            return;
        }

        _syncing = true;
        try
        {
            _text.Text = value;
            _text.SelectionStart = value.Length;
        }
        finally { _syncing = false; }

        _model.SearchText = value;
        Invalidate();
    }

    private void OnTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Down:
                if (_list is null) ShowSuggestions();
                else if (_list.Count > 0) _list.SelectedIndex = Math.Min(_list.Count - 1, _list.SelectedIndex + 1);
                break;
            case Keys.Up when _list is not null:
                _list.SelectedIndex = Math.Max(0, _list.SelectedIndex - 1);
                break;
            case Keys.Enter or Keys.Tab when _list is not null && _list.SelectedIndex >= 0:
                Accept(_list.SelectedIndex);
                break;
            case Keys.Enter when _tokenized && _text.Text.Trim().Length > 0:
                var entry = _text.Text.Trim();
                _syncing = true;
                try { _text.Text = string.Empty; }
                finally { _syncing = false; }
                AddToken(entry);
                break;
            case Keys.Escape when _popup is not null:
                ClosePopup();
                break;
            case Keys.Back when _tokenized && _text.Text.Length == 0 && _model.SelectedTokens.Count > 0 && !_text.ReadOnly:
                RemoveToken(_model.SelectedTokens[^1]);
                break;
            default:
                return;
        }

        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private void OnTextBoxKeyPress(object? sender, KeyPressEventArgs e)
    {
        if (!_tokenized || (e.KeyChar != TokenDelimiter && e.KeyChar != ',') || _text.Text.Trim().Length == 0) return;
        var entry = _text.Text.Trim();
        e.Handled = true;
        _syncing = true;
        try { _text.Text = string.Empty; }
        finally { _syncing = false; }
        ClosePopup();
        AddToken(entry);
    }

    // ---- layout and painting ----

    private int ChipHeight => Math.Max(S(20), Font.Height + S(6));
    private int Gap => S(4);
    private int Margin2 => S(6);

    private void RelayoutChips()
    {
        if (_layoutBusy) return;
        _layoutBusy = true;
        try
        {
            _chips.Clear();
            var rtl = Rtl.On(this);
            var textHeight = _text.PreferredHeight;
            if (!_tokenized || _model.SelectedTokens.Count == 0)
            {
                var pad = S(10);
                _text.SetBounds(pad, Math.Max(0, (Math.Max(Height, S(34)) - textHeight) / 2), Math.Max(10, Width - pad * 2), textHeight);
                if (_tokenized && Height != S(34) && !Dock.HasFlag(DockStyle.Fill)) Height = Math.Max(S(34), Height);
                return;
            }

            var left = Margin2;
            var right = Width - Margin2;
            var x = left;
            var y = Margin2;
            var rowHeight = Math.Max(ChipHeight, textHeight);
            foreach (var token in _model.SelectedTokens)
            {
                var width = Chrome.MeasureText(token, Font) + S(34);
                if (x + width > right && x > left)
                {
                    x = left;
                    y += rowHeight + Gap;
                }

                var chip = new Rectangle(x, y + (rowHeight - ChipHeight) / 2, Math.Min(width, right - left), ChipHeight);
                var close = new Rectangle(chip.Right - S(22), chip.Y, S(22), chip.Height);
                _chips.Add((rtl ? Rtl.Mirror(chip, Width) : chip, rtl ? Rtl.Mirror(close, Width) : close, token));
                x += chip.Width + Gap;
            }

            var minText = S(70);
            if (x + minText > right)
            {
                x = left;
                y += rowHeight + Gap;
            }

            var textRect = new Rectangle(x, y + (rowHeight - textHeight) / 2, Math.Max(S(20), right - x), textHeight);
            _text.Bounds = rtl ? Rtl.Mirror(textRect, Width) : textRect;
            var wanted = Math.Max(S(34), y + rowHeight + Margin2);
            if (Height != wanted && Dock is not (DockStyle.Fill or DockStyle.Left or DockStyle.Right)) Height = wanted;
        }
        finally { _layoutBusy = false; }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RelayoutChips();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _text.Font = Font;
        RelayoutChips();
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        _text.RightToLeft = RightToLeft;
        RelayoutChips();
        Invalidate();
    }

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        _text.BackColor = _text.ReadOnly ? Chrome.Blend(Colors.Surface, Colors.Header, 0.5) : Chrome.FieldBack(Colors);
        _text.ForeColor = Colors.Text;
        _text.Font = Font;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _text.Focus();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hot = _chips.FindIndex(c => c.Close.Contains(e.Location));
        if (hot == _hotClose) return;
        _hotClose = hot;
        Cursor = hot >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hotClose = -1;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _text.Focus();
        if (e.Button != MouseButtons.Left || _text.ReadOnly) return;
        var hit = _chips.FindIndex(c => c.Close.Contains(e.Location));
        if (hit >= 0) RemoveToken(_chips[hit].Token);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        var rect = new Rectangle(0, 0, Width, Height);
        Chrome.DrawInputSurface(g, rect, Colors, _text.ReadOnly || !Enabled ? Chrome.Blend(Colors.Surface, Colors.Header, 0.5) : Colors.Surface, _text.Focused, IsHovered, _hasError, Enabled);

        var radius = Math.Min(ChipHeight / 2, S(Chrome.ButtonRadius > 100 ? 100 : Chrome.ButtonRadius));
        for (var i = 0; i < _chips.Count; i++)
        {
            var (chip, close, token) = _chips[i];
            Chrome.FillRounded(g, chip, Chrome.Blend(Colors.Surface, Colors.Primary, 0.18), radius);
            Chrome.DrawRoundedBorder(g, chip, Chrome.Blend(Colors.Surface, Colors.Primary, 0.45), radius);
            var rtl = Rtl.On(this);
            var textArea = rtl ? new Rectangle(chip.X + S(22), chip.Y, Math.Max(0, chip.Width - S(30)), chip.Height) : new Rectangle(chip.X + S(10), chip.Y, Math.Max(0, chip.Width - S(30)), chip.Height);
            Chrome.DrawText(g, token, Font, textArea, Colors.Text, rightToLeft: RightToLeft);
            if (_hotClose == i) Chrome.FillRounded(g, Rectangle.Inflate(close, -S(4), -S(4)), Colors.HoverBack, S(8));
            var cx = close.X + close.Width / 2f;
            var cy = close.Y + close.Height / 2f;
            var arm = S(3);
            using var pen = new Pen(_text.ReadOnly ? Colors.Disabled : Colors.Muted, 1.4f);
            g.DrawLine(pen, cx - arm, cy - arm, cx + arm, cy + arm);
            g.DrawLine(pen, cx - arm, cy + arm, cx + arm, cy - arm);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ClosePopup();
        base.Dispose(disposing);
    }
}
