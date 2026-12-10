using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using EnterpriseUI.Editors;
using EnterpriseUI.RichText;

namespace EnterpriseUI.WinForms;

/// <summary>
/// Word-processor style editor: character formatting (font, size, bold, italic, underline, strikethrough, color), paragraph
/// alignment, bullets, indent, undo, find, word count and spell check, over a themed rich text box. The content converts to and from the
/// platform-neutral <see cref="RichTextDocument"/> and reads and writes RTF and plain text files.
/// </summary>
[DefaultProperty("Rtf")]
[ToolboxItem(true)]
[Description("Rich text editor with a formatting toolbar.")]
public class EnterpriseRichTextEditorControl : EnterpriseContainerBase
{
    private const int WmSetRedraw = 0x000B;
    private readonly ToolStrip _bar = new() { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top, CanOverflow = true, Padding = new Padding(4, 2, 4, 2) };
    private readonly RichTextBox _editor = new() { BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, AcceptsTab = true, DetectUrls = true, HideSelection = false, EnableAutoDragDrop = true };
    private readonly ToolStripButton _bold;
    private readonly ToolStripButton _italic;
    private readonly ToolStripButton _underline;
    private readonly ToolStripButton _strike;
    private readonly ToolStripButton _left;
    private readonly ToolStripButton _center;
    private readonly ToolStripButton _right;
    private readonly ToolStripButton _bullets;
    private readonly ToolStripComboBox _fonts = new() { Width = 140, DropDownStyle = ComboBoxStyle.DropDown, ToolTipText = "Font" };
    private readonly ToolStripComboBox _sizes = new() { Width = 54, DropDownStyle = ComboBoxStyle.DropDown, ToolTipText = "Font size" };
    private readonly ToolStripTextBox _find = new() { Width = 110, ToolTipText = "Find text" };
    private readonly ToolStripLabel _count = new() { Alignment = ToolStripItemAlignment.Right };
    private readonly Panel _frame = new() { Dock = DockStyle.Fill, Padding = new Padding(1) };
    private bool _syncing;
    private bool _showToolbar = true;
    private int _findPosition;

    public EnterpriseRichTextEditorControl()
    {
        Size = new Size(640, 400);
        AccessibleRole = AccessibleRole.Text;
        AccessibleName = "Rich text editor";
        _editor.Font = new Font("Segoe UI", 11f);
        _bold = Toggle("B", "Bold (Ctrl+B)", FontStyle.Bold, FontStyle.Bold);
        _italic = Toggle("I", "Italic (Ctrl+I)", FontStyle.Italic, FontStyle.Italic);
        _underline = Toggle("U", "Underline (Ctrl+U)", FontStyle.Underline, FontStyle.Underline);
        _strike = Toggle("S", "Strikethrough", FontStyle.Strikeout, FontStyle.Strikeout);
        _left = Align("\u2261", "Align left", HorizontalAlignment.Left);
        _center = Align("\u2630", "Center", HorizontalAlignment.Center);
        _right = Align("\u2262", "Align right", HorizontalAlignment.Right);
        _bullets = new ToolStripButton("\u2022") { ToolTipText = "Bullets", CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text };
        _bullets.Click += (_, _) => { _editor.SelectionBullet = _bullets.Checked; _editor.Focus(); };
        BuildToolbar();
        _frame.Controls.Add(_editor);
        Controls.Add(_frame);
        Controls.Add(_bar);
        _editor.SelectionChanged += (_, _) => SyncToolbar();
        _editor.TextChanged += (_, e) =>
        {
            UpdateCount();
            OnTextChanged(e);
            TextEdited?.Invoke(this, EventArgs.Empty);
        };
        _editor.KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.F) { _find.Focus(); e.Handled = e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.F7) { CheckSpelling(); e.Handled = e.SuppressKeyPress = true; }
        };
        UpdateCount();
        ApplyTheme();
    }

    /// <summary>Raised when the text or its formatting changed.</summary>
    [Category("Property Changed")] public event EventHandler? TextEdited;

    /// <summary>Dictionary used by <see cref="CheckSpelling"/>; add words to <see cref="SpellChecker.Dictionary"/>.</summary>
    [Browsable(false)] public SpellChecker SpellChecker { get; set; } = new();

    [Browsable(false)] public RichTextBox InnerEditor => _editor;

    [AllowNull]
    public override string Text
    {
        get => _editor.Text;
        set => _editor.Text = value ?? string.Empty;
    }

    [Category("Data"), DefaultValue("")]
    public string Rtf
    {
        get => _editor.Rtf ?? string.Empty;
        set => _editor.Rtf = value;
    }

    [Category("Behavior"), DefaultValue(false)]
    public bool ReadOnly
    {
        get => _editor.ReadOnly;
        set { _editor.ReadOnly = value; ApplyTheme(); }
    }

    [Category("Behavior"), DefaultValue(true)]
    public bool WordWrap { get => _editor.WordWrap; set => _editor.WordWrap = value; }

    [Category("Appearance"), DefaultValue(true)]
    public bool ShowToolbar { get => _showToolbar; set { _showToolbar = value; _bar.Visible = value; } }

    [Browsable(false)] public bool CanUndo => _editor.CanUndo;

    // ---- document model ----

    /// <summary>The content as a platform-neutral document (runs with bold, italic, underline, color and size).</summary>
    public RichTextDocument ToDocument()
    {
        var document = new RichTextDocument();
        var text = _editor.Text;
        if (text.Length == 0) return document;
        var selectionStart = _editor.SelectionStart;
        var selectionLength = _editor.SelectionLength;
        SetRedraw(false);
        try
        {
            var lineStart = 0;
            var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            foreach (var line in lines)
            {
                var paragraph = new ParagraphBlock();
                if (line.Length > 0)
                {
                    _editor.Select(lineStart, 1);
                    paragraph.Alignment = _editor.SelectionAlignment switch { HorizontalAlignment.Center => "center", HorizontalAlignment.Right => "right", _ => "left" };
                }

                TextRun? run = null;
                (bool Bold, bool Italic, bool Underline, string? Color, double Size) key = default;
                for (var i = 0; i < line.Length; i++)
                {
                    _editor.Select(lineStart + i, 1);
                    var font = _editor.SelectionFont ?? _editor.Font;
                    var color = _editor.SelectionColor;
                    var current = (font.Bold, font.Italic, font.Underline, color.ToArgb() == _editor.ForeColor.ToArgb() ? null : $"#{color.R:X2}{color.G:X2}{color.B:X2}", Math.Round(font.SizeInPoints * 96 / 72, 1));
                    if (run is null || !current.Equals(key))
                    {
                        run = new TextRun { Bold = current.Bold, Italic = current.Italic, Underline = current.Underline, Color = current.Item4, FontSize = current.Item5 };
                        paragraph.Runs.Add(run);
                        key = current;
                    }

                    run.Text += line[i];
                }

                document.Paragraphs.Add(paragraph);
                lineStart += line.Length + 1;
            }
        }
        finally
        {
            _editor.Select(selectionStart, selectionLength);
            SetRedraw(true);
        }

        return document;
    }

    /// <summary>Replaces the content with <paramref name="document"/>.</summary>
    public void LoadDocument(RichTextDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        SetRedraw(false);
        try
        {
            _editor.Clear();
            for (var p = 0; p < document.Paragraphs.Count; p++)
            {
                var paragraph = document.Paragraphs[p];
                var paragraphStart = _editor.TextLength;
                foreach (var run in paragraph.Runs)
                {
                    _editor.Select(_editor.TextLength, 0);
                    var style = (run.Bold ? FontStyle.Bold : 0) | (run.Italic ? FontStyle.Italic : 0) | (run.Underline ? FontStyle.Underline : 0);
                    var size = (float)Math.Max(4, run.FontSize * 72 / 96);
                    using var font = new Font(_editor.Font.FontFamily, size, style);
                    _editor.SelectionFont = font;
                    _editor.SelectionColor = TryColor(run.Color) ?? _editor.ForeColor;
                    _editor.SelectedText = run.Text;
                }

                _editor.Select(paragraphStart, Math.Max(0, _editor.TextLength - paragraphStart));
                _editor.SelectionAlignment = paragraph.Alignment switch { "center" => HorizontalAlignment.Center, "right" => HorizontalAlignment.Right, _ => HorizontalAlignment.Left };
                _editor.Select(_editor.TextLength, 0);
                if (p < document.Paragraphs.Count - 1) _editor.SelectedText = "\n";
            }

            _editor.Select(0, 0);
        }
        finally { SetRedraw(true); }
    }

    private static Color? TryColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        try { return ColorTranslator.FromHtml(hex); }
        catch (Exception ex) when (ex is ArgumentException or FormatException) { return null; }
    }

    // ---- files ----

    /// <summary>Loads an .rtf file as rich text and any other file as plain text.</summary>
    public void LoadFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (string.Equals(Path.GetExtension(path), ".rtf", StringComparison.OrdinalIgnoreCase)) _editor.LoadFile(path, RichTextBoxStreamType.RichText);
        else _editor.LoadFile(path, RichTextBoxStreamType.UnicodePlainText);
    }

    public void SaveFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        _editor.SaveFile(path, string.Equals(Path.GetExtension(path), ".rtf", StringComparison.OrdinalIgnoreCase) ? RichTextBoxStreamType.RichText : RichTextBoxStreamType.UnicodePlainText);
    }

    // ---- commands ----

    public void Undo() => _editor.Undo();
    public void Redo() => _editor.Redo();

    /// <summary>Walks through the misspelled words; returns how many were changed.</summary>
    public int CheckSpelling() => EnterpriseSpellCheckDialog.Check(FindForm(), _editor, SpellChecker);

    /// <summary>Selects the next occurrence of <paramref name="text"/> after the caret; returns false when there is none (it wraps once).</summary>
    public bool FindNext(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        var start = Math.Min(_editor.TextLength, _editor.SelectionStart + _editor.SelectionLength);
        var index = _editor.Find(text, start, RichTextBoxFinds.None);
        if (index < 0 && start > 0) index = _editor.Find(text, 0, RichTextBoxFinds.None);
        if (index < 0) return false;
        _editor.ScrollToCaret();
        return true;
    }

    private void ApplyStyle(FontStyle style, bool on)
    {
        if (_syncing || _editor.ReadOnly) return;
        var font = _editor.SelectionFont ?? _editor.Font;
        var next = on ? font.Style | style : font.Style & ~style;
        if (next == font.Style) return;
        using var changed = new Font(font, next);
        _editor.SelectionFont = changed;
        _editor.Focus();
    }

    private ToolStripButton Toggle(string text, string tip, FontStyle style, FontStyle _)
    {
        var button = new ToolStripButton(text) { ToolTipText = tip, CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text, Font = new Font("Segoe UI", 10f, style) };
        button.Click += (_, _) => ApplyStyle(style, button.Checked);
        return button;
    }

    private ToolStripButton Align(string glyph, string tip, HorizontalAlignment alignment)
    {
        var button = new ToolStripButton(glyph) { ToolTipText = tip, DisplayStyle = ToolStripItemDisplayStyle.Text, Font = new Font("Segoe UI Symbol", 10f) };
        button.Click += (_, _) => { _editor.SelectionAlignment = alignment; SyncToolbar(); _editor.Focus(); };
        return button;
    }

    private void BuildToolbar()
    {
        using var installed = new InstalledFontCollection();
        _fonts.Items.AddRange(installed.Families.Select(f => (object)f.Name).ToArray());
        _sizes.Items.AddRange(new object[] { "8", "9", "10", "11", "12", "14", "16", "18", "20", "24", "28", "36", "48", "72" });
        _fonts.SelectedIndexChanged += (_, _) => ApplyFamily();
        _fonts.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { ApplyFamily(); e.Handled = e.SuppressKeyPress = true; } };
        _sizes.SelectedIndexChanged += (_, _) => ApplySize();
        _sizes.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { ApplySize(); e.Handled = e.SuppressKeyPress = true; } };

        var color = new ToolStripButton("A") { ToolTipText = "Text color", DisplayStyle = ToolStripItemDisplayStyle.Text, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
        color.Click += (_, _) =>
        {
            using var dialog = new EnterpriseColorDialog();
            dialog.SelectedColor = _editor.SelectionColor;
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) _editor.SelectionColor = dialog.SelectedColor;
            _editor.Focus();
        };
        var indent = new ToolStripButton("\u2192") { ToolTipText = "Increase indent", DisplayStyle = ToolStripItemDisplayStyle.Text };
        indent.Click += (_, _) => { _editor.SelectionIndent += 20; _editor.Focus(); };
        var outdent = new ToolStripButton("\u2190") { ToolTipText = "Decrease indent", DisplayStyle = ToolStripItemDisplayStyle.Text };
        outdent.Click += (_, _) => { _editor.SelectionIndent = Math.Max(0, _editor.SelectionIndent - 20); _editor.Focus(); };
        var undo = new ToolStripButton("\u21B6") { ToolTipText = "Undo (Ctrl+Z)", DisplayStyle = ToolStripItemDisplayStyle.Text };
        undo.Click += (_, _) => { _editor.Undo(); _editor.Focus(); };
        var redo = new ToolStripButton("\u21B7") { ToolTipText = "Redo (Ctrl+Y)", DisplayStyle = ToolStripItemDisplayStyle.Text };
        redo.Click += (_, _) => { _editor.Redo(); _editor.Focus(); };
        var spelling = new ToolStripButton("ABC\u2713") { ToolTipText = "Check spelling (F7)", DisplayStyle = ToolStripItemDisplayStyle.Text };
        spelling.Click += (_, _) => CheckSpelling();
        var findNext = new ToolStripButton("\u25BC") { ToolTipText = "Find next", DisplayStyle = ToolStripItemDisplayStyle.Text };
        findNext.Click += (_, _) => { if (!FindNext(_find.Text)) _count.Text = "Not found"; };
        _find.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            if (!FindNext(_find.Text)) _count.Text = "Not found";
            e.Handled = e.SuppressKeyPress = true;
        };

        foreach (ToolStripItem item in new ToolStripItem[]
        {
            undo, redo, new ToolStripSeparator(), _fonts, _sizes, new ToolStripSeparator(), _bold, _italic, _underline, _strike, color, new ToolStripSeparator(),
            _left, _center, _right, _bullets, outdent, indent, new ToolStripSeparator(), spelling, new ToolStripSeparator(), _find, findNext, _count
        }) _bar.Items.Add(item);
        _findPosition = 0;
    }

    private void ApplyFamily()
    {
        if (_syncing || string.IsNullOrWhiteSpace(_fonts.Text)) return;
        try
        {
            var font = _editor.SelectionFont ?? _editor.Font;
            using var changed = new Font(_fonts.Text.Trim(), font.SizeInPoints, font.Style);
            _editor.SelectionFont = changed;
        }
        catch (ArgumentException) { SyncToolbar(); }

        _editor.Focus();
    }

    private void ApplySize()
    {
        if (_syncing || !float.TryParse(_sizes.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var size) || size < 1 || size > 400) return;
        var font = _editor.SelectionFont ?? _editor.Font;
        using var changed = new Font(font.FontFamily, size, font.Style);
        _editor.SelectionFont = changed;
        _editor.Focus();
    }

    private void SyncToolbar()
    {
        _syncing = true;
        try
        {
            var font = _editor.SelectionFont;
            _bold.Checked = font?.Bold ?? false;
            _italic.Checked = font?.Italic ?? false;
            _underline.Checked = font?.Underline ?? false;
            _strike.Checked = font?.Strikeout ?? false;
            var alignment = _editor.SelectionAlignment;
            _left.Checked = alignment == HorizontalAlignment.Left;
            _center.Checked = alignment == HorizontalAlignment.Center;
            _right.Checked = alignment == HorizontalAlignment.Right;
            _bullets.Checked = _editor.SelectionBullet;
            if (font is not null)
            {
                _fonts.Text = font.Name;
                _sizes.Text = Math.Round(font.SizeInPoints).ToString("0", CultureInfo.CurrentCulture);
            }
        }
        finally { _syncing = false; }
    }

    private void UpdateCount()
    {
        var text = _editor.Text;
        var words = text.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
        _count.Text = $"{words.ToString(CultureInfo.CurrentCulture)} words, {text.Length.ToString(CultureInfo.CurrentCulture)} characters";
    }

    private void SetRedraw(bool on)
    {
        if (!_editor.IsHandleCreated) return;
        SendMessage(_editor.Handle, WmSetRedraw, on ? 1 : 0, 0);
        if (on) _editor.Invalidate();
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr handle, int message, int wParam, int lParam);

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        if (_editor is not null) ApplyTheme();
    }

    private void ApplyTheme()
    {
        var c = Colors;
        EnterpriseMenuRenderer.Apply(_bar);
        _editor.BackColor = _editor.ReadOnly ? Chrome.Blend(c.Surface, c.Header, 0.5) : c.Surface;
        _editor.ForeColor = c.Text;
        _frame.BackColor = c.Border;
        foreach (var box in new Control[] { _find.TextBox, _fonts.ComboBox, _sizes.ComboBox })
        {
            box.BackColor = c.Surface;
            box.ForeColor = c.Text;
        }

        _fonts.ComboBox.FlatStyle = FlatStyle.Flat;
        _sizes.ComboBox.FlatStyle = FlatStyle.Flat;
        _count.ForeColor = c.Muted;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _editor.Font.Dispose();
        base.Dispose(disposing);
    }
}
