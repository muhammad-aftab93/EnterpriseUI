using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Editors;
using EnterpriseUI.Grids;
using EnterpriseUI.Theming;

namespace EnterpriseUI.WinForms;

/// <summary>
/// Spell-check dialog that walks through the misspelled words of a text box or rich text box. Each word is selected in the editor;
/// the user ignores it, changes it to a suggestion or to typed text, or adds it to the dictionary.
/// </summary>
[ToolboxItem(false)]
public sealed class EnterpriseSpellCheckDialog : EnterpriseForm
{
    private static readonly Regex Words = new(@"[\p{L}][\p{L}'’]*", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly TextBoxBase _editor;
    private readonly SpellChecker _checker;
    private readonly HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _changeAll = new(StringComparer.OrdinalIgnoreCase);
    private readonly Label _caption = new() { AutoSize = true, Text = "Not in dictionary:" };
    private readonly EnterpriseInputControl _word = new();
    private readonly Label _suggestCaption = new() { AutoSize = true, Text = "Suggestions:" };
    private readonly EnterpriseListControl _suggestions = new() { ItemHeight = 26, SelectionMode = ListSelectionMode.One, EmptyText = "No suggestions" };
    private readonly EnterpriseButtonControl _ignore = new() { Text = "Ignore", Variant = EnterpriseButtonVariant.Secondary };
    private readonly EnterpriseButtonControl _ignoreAll = new() { Text = "Ignore all", Variant = EnterpriseButtonVariant.Secondary };
    private readonly EnterpriseButtonControl _change = new() { Text = "Change", Variant = EnterpriseButtonVariant.Primary };
    private readonly EnterpriseButtonControl _changeAll2 = new() { Text = "Change all", Variant = EnterpriseButtonVariant.Primary };
    private readonly EnterpriseButtonControl _add = new() { Text = "Add to dictionary", Variant = EnterpriseButtonVariant.Outline };
    private readonly EnterpriseButtonControl _close = new() { Text = "Close", Variant = EnterpriseButtonVariant.Outline };
    private readonly Panel _content = new() { Dock = DockStyle.Fill };
    private int _position;
    private string _current = string.Empty;

    public EnterpriseSpellCheckDialog() : this(new System.Windows.Forms.TextBox()) { }

    public EnterpriseSpellCheckDialog(TextBoxBase editor, SpellChecker? checker = null)
    {
        _editor = editor ?? throw new ArgumentNullException(nameof(editor));
        _checker = checker ?? new SpellChecker();
        Text = "Spelling";
        AllowResize = false;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        TitleBar.ShowIcon = false;
        foreach (Control control in new Control[] { _caption, _word, _suggestCaption, _suggestions, _ignore, _ignoreAll, _change, _changeAll2, _add, _close }) _content.Controls.Add(control);
        Controls.Add(_content);
        _ignore.Click += (_, _) => { _position = _editor.SelectionStart + _editor.SelectionLength; FindNext(); };
        _ignoreAll.Click += (_, _) => { _ignored.Add(_current); _position = _editor.SelectionStart + _editor.SelectionLength; FindNext(); };
        _change.Click += (_, _) => Replace(_word.Text, all: false);
        _changeAll2.Click += (_, _) => Replace(_word.Text, all: true);
        _add.Click += (_, _) => { _checker.Dictionary.Add(_current); _position = _editor.SelectionStart + _editor.SelectionLength; FindNext(); };
        _close.Click += (_, _) => Close();
        _suggestions.ItemClick += (_, i) => { if (i >= 0 && i < _suggestions.Count) _word.Text = _suggestions.Items[i]?.ToString() ?? string.Empty; };
        _suggestions.ItemActivate += (_, i) => { if (i >= 0 && i < _suggestions.Count) Replace(_suggestions.Items[i]?.ToString() ?? string.Empty, all: false); };
        ClientSize = new Size(Scale(500), Scale(300));
        LayoutDialog();
    }

    /// <summary>Number of words changed during the check.</summary>
    public int ChangeCount { get; private set; }

    /// <summary>Checks the whole text starting at the beginning (or at the caret when <paramref name="fromCaret"/> is true) and returns the number of changes.</summary>
    public static int Check(IWin32Window? owner, TextBoxBase editor, SpellChecker? checker = null, bool fromCaret = false)
    {
        using var dialog = new EnterpriseSpellCheckDialog(editor, checker);
        dialog._position = fromCaret ? editor.SelectionStart : 0;
        if (!dialog.FindNext()) return 0;
        if (owner is null) dialog.ShowDialog();
        else dialog.ShowDialog(owner);
        return dialog.ChangeCount;
    }

    private int Scale(int logical) => (int)Math.Round(logical * DeviceDpi / 96.0);

    private void LayoutDialog()
    {
        int S(int v) => Scale(v);
        _caption.Location = new Point(S(16), S(14));
        _word.SetBounds(S(16), S(36), S(330), S(32));
        _suggestCaption.Location = new Point(S(16), S(78));
        _suggestions.SetBounds(S(16), S(100), S(330), S(170));
        var x = S(362);
        var width = S(122);
        foreach (var (button, y) in new[] { (_ignore, 36), (_ignoreAll, 76), (_change, 116), (_changeAll2, 156), (_add, 196), (_close, 236) })
            button.SetBounds(x, S(y), width, S(32));
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        LayoutDialog();
    }

    private bool FindNext()
    {
        var text = _editor.Text;
        while (_position < text.Length)
        {
            var match = Words.Match(text, _position);
            if (!match.Success) break;
            _position = match.Index + match.Length;
            var word = match.Value;
            if (word.Length < 2 || _ignored.Contains(word) || _checker.FindMisspelledWords(word).Count == 0) continue;
            if (_changeAll.TryGetValue(word, out var replacement))
            {
                _editor.Select(match.Index, match.Length);
                _editor.SelectedText = replacement;
                ChangeCount++;
                text = _editor.Text;
                _position = match.Index + replacement.Length;
                continue;
            }

            _current = word;
            _editor.Select(match.Index, match.Length);
            _editor.ScrollToCaret();
            _word.Text = word;
            _suggestions.ClearItems();
            _suggestions.AddRange(_checker.GetSuggestions(word, 6).Cast<object>());
            if (_suggestions.Count > 0)
            {
                _suggestions.SelectedIndex = 0;
                _word.Text = _suggestions.Items[0]?.ToString() ?? word;
            }

            return true;
        }

        if (Visible) EnterpriseMessageBox.ShowMessage("The spelling check is complete.", "Spelling");
        if (Visible) Close();
        return false;
    }

    private void Replace(string replacement, bool all)
    {
        if (_editor.SelectionLength == 0 || replacement.Length == 0) return;
        var start = _editor.SelectionStart;
        _editor.SelectedText = replacement;
        ChangeCount++;
        _position = start + replacement.Length;
        if (all) _changeAll[_current] = replacement;
        FindNext();
    }
}

/// <summary>A failed validation: the control and the message shown next to it.</summary>
public sealed class ValidationFailedEventArgs : EventArgs
{
    public ValidationFailedEventArgs(Control control, string message) { Control = control; Message = message; }
    public Control Control { get; }
    public string Message { get; }
}

/// <summary>
/// Attaches validation rules to controls and shows the errors with a themed icon next to the control. Controls that have a
/// <c>HasError</c> property (the EnterpriseUI editors) also switch to their error border.
/// </summary>
[ToolboxItem(true)]
[DefaultEvent("ValidationFailed")]
[Description("Validates controls and shows errors.")]
public class EnterpriseValidationProvider : Component
{
    private sealed class Rule
    {
        public Rule(Control control, Func<Control, string?> validate) { Control = control; Validate = validate; }
        public Control Control { get; }
        public Func<Control, string?> Validate { get; }
        public EventHandler? Hook { get; set; }
    }

    private readonly List<Rule> _rules = new();
    private readonly Dictionary<Control, string> _errors = new();
    private readonly ErrorProvider _provider = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };
    private readonly EventHandler<ITheme> _themeHandler;
    private Icon? _icon;
    private bool _validateOnChange = true;

    public EnterpriseValidationProvider()
    {
        _themeHandler = (_, _) => ApplyIcon();
        ThemeManager.Instance.ThemeChanged += _themeHandler;
        ApplyIcon();
    }

    public EnterpriseValidationProvider(IContainer container) : this() => (container ?? throw new ArgumentNullException(nameof(container))).Add(this);

    /// <summary>Raised when a control fails validation.</summary>
    [Category("Behavior")] public event EventHandler<ValidationFailedEventArgs>? ValidationFailed;

    /// <summary>Validates a control again whenever its text or value changes, once it has failed.</summary>
    [Category("Behavior"), DefaultValue(true)]
    public bool ValidateOnChange { get => _validateOnChange; set => _validateOnChange = value; }

    /// <summary>The form or container whose controls the provider validates when <see cref="ValidateAll"/> is called without arguments.</summary>
    [Category("Behavior"), DefaultValue(null)]
    public ContainerControl? ContainerControl { get => _provider.ContainerControl; set => _provider.ContainerControl = value; }

    [Browsable(false)] public IReadOnlyDictionary<Control, string> Errors => _errors;
    [Browsable(false)] public bool IsValid => _errors.Count == 0;

    /// <summary>Adds a rule that returns an error message, or null when the control is valid.</summary>
    public void AddRule(Control control, Func<Control, string?> validate)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(validate);
        var rule = new Rule(control, validate);
        rule.Hook = (_, _) =>
        {
            if (_validateOnChange && _errors.ContainsKey(control)) ValidateControl(control);
        };
        control.TextChanged += rule.Hook;
        control.Validating += (_, _) => ValidateControl(control);
        _rules.Add(rule);
    }

    public void Required(Control control, string message = "This field is required.") =>
        AddRule(control, c => ValueOf(c).Trim().Length == 0 ? message : null);

    public void MinLength(Control control, int length, string? message = null) =>
        AddRule(control, c => ValueOf(c).Length < length ? message ?? $"Enter at least {length} characters." : null);

    public void MaxLength(Control control, int length, string? message = null) =>
        AddRule(control, c => ValueOf(c).Length > length ? message ?? $"Enter at most {length} characters." : null);

    public void Pattern(Control control, string pattern, string message = "The value is not in the expected format.") =>
        AddRule(control, c => ValueOf(c).Length == 0 || Regex.IsMatch(ValueOf(c), pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)) ? null : message);

    public void Range(Control control, decimal minimum, decimal maximum, string? message = null) =>
        AddRule(control, c =>
        {
            var text = ValueOf(c);
            if (text.Length == 0) return null;
            return decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.CurrentCulture, out var value) && value >= minimum && value <= maximum
                ? null
                : message ?? $"Enter a number from {minimum} to {maximum}.";
        });

    public void MustBeChecked(Control control, string message = "This box must be checked.") =>
        AddRule(control, c => bool.TryParse(ValueOf(c), out var on) && on ? null : message);

    /// <summary>Runs every rule of one control; returns true when it is valid.</summary>
    public bool ValidateControl(Control control)
    {
        string? error = null;
        foreach (var rule in _rules.Where(r => ReferenceEquals(r.Control, control)))
        {
            error = rule.Validate(control);
            if (error is not null) break;
        }

        SetError(control, error);
        return error is null;
    }

    /// <summary>Runs every rule; returns true when all controls are valid.</summary>
    public bool ValidateAll()
    {
        var valid = true;
        foreach (var control in _rules.Select(r => r.Control).Distinct().ToList()) valid &= ValidateControl(control);
        return valid;
    }

    public void Clear()
    {
        foreach (var control in _errors.Keys.ToList()) SetError(control, null);
    }

    /// <summary>Shows <paramref name="error"/> next to <paramref name="control"/>, or clears it when null; use it for errors that come from outside the rules, such as a failed save.</summary>
    public void SetError(Control control, string? error)
    {
        if (error is null) _errors.Remove(control);
        else _errors[control] = error;
        _provider.SetError(control, error ?? string.Empty);
        foreach (var name in new[] { "HasError", "HasValidationError" })
        {
            if (control.GetType().GetProperty(name) is { CanWrite: true } property && property.PropertyType == typeof(bool))
            {
                property.SetValue(control, error is not null);
                break;
            }
        }

        if (error is not null) ValidationFailed?.Invoke(this, new ValidationFailedEventArgs(control, error));
    }

    private static string ValueOf(Control control) => control switch
    {
        EnterpriseCheckControl check => check.Checked.ToString(),
        CheckBox box => box.Checked.ToString(),
        _ => control.Text ?? string.Empty
    };

    private void ApplyIcon()
    {
        var danger = ColorTranslator.FromHtml(GridPalette.FromTheme(ThemeManager.Instance.CurrentTheme).Danger);
        using var bitmap = new Bitmap(16, 16);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var fill = new SolidBrush(danger);
            g.FillEllipse(fill, 1, 1, 14, 14);
            using var pen = new Pen(Color.White, 2f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            g.DrawLine(pen, 8, 4.5f, 8, 9);
            using var dot = new SolidBrush(Color.White);
            g.FillEllipse(dot, 7, 10.8f, 2.2f, 2.2f);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var temporary = Icon.FromHandle(handle);
            var previous = _icon;
            _icon = (Icon)temporary.Clone();
            _provider.Icon = _icon;
            previous?.Dispose();
        }
        finally { DestroyIcon(handle); }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ThemeManager.Instance.ThemeChanged -= _themeHandler;
            foreach (var rule in _rules)
                if (rule.Hook is not null) rule.Control.TextChanged -= rule.Hook;
            _provider.Dispose();
            _icon?.Dispose();
        }

        base.Dispose(disposing);
    }
}
