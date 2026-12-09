using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Charts;
using EnterpriseUI.Editors;
using EnterpriseUI.Gauges;
using EnterpriseUI.Grids;
using EnterpriseUI.Navigation;
using EnterpriseUI.Notifications;
using EnterpriseUI.Theming;

namespace EnterpriseUI.WinForms;

/// <summary>
/// Clean-room GDI+ read-only code viewer (it does not edit text).
/// Renders a line-number gutter, foldable brace regions and colorized C# lexical tokens.
/// Gestures: mouse wheel or Up/Down/PageUp/PageDown/Home/End scroll and move the caret line;
/// click or drag (Shift+arrows) selects whole lines; Ctrl+A selects all and Ctrl+C copies the selected lines;
/// click the gutter box, Enter/Space toggles a fold, Left collapses and Right expands the caret line's region.
/// </summary>
public class EnterpriseSyntaxEditorControl : Control, IThemeableControl
{
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private readonly EventHandler<ITheme> _themeHandler;
    private readonly EnterpriseSyntaxEditor _syntaxEditor = new();
    private readonly HashSet<int> _collapsed = new();
    private readonly List<int> _visible = new();
    private Dictionary<int, int> _folds = new();
    private string[] _lines = Array.Empty<string>();
    private bool _layoutDirty = true;
    private int _firstVisible;
    private int _caretLine;
    private int _anchorLine;
    private float _wheelRemainder;
    private bool _dragging;
    public string? ThemeOverride { get; set; }

    public string Language { get => _syntaxEditor.Language; set { _syntaxEditor.Language = value; Invalidate(); } }
    public bool ShowLineNumbers { get => _syntaxEditor.ShowLineNumbers; set { _syntaxEditor.ShowLineNumbers = value; Invalidate(); } }
    public bool EnableCodeFolding { get => _syntaxEditor.EnableCodeFolding; set { _syntaxEditor.EnableCodeFolding = value; _layoutDirty = true; Invalidate(); } }
    public string DocumentText { get => _syntaxEditor.DocumentText; set { _syntaxEditor.DocumentText = value; ResetView(); Invalidate(); } }
    public IReadOnlyList<EnterpriseSyntaxEditor.SyntaxToken> Tokenize() => _syntaxEditor.Tokenize();

    public EnterpriseSyntaxEditorControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        DoubleBuffered = true;
        TabStop = true;
        AccessibleName = "Code viewer";
        Font = new Font("Consolas", 9.5f);
        Size = new Size(740, 260);
        _syntaxEditor.DocumentText =
@"// EnterpriseUI EnterpriseSyntaxEditor — Lexical Tokenizer & Folding Engine
using EnterpriseUI.Grids;
using EnterpriseUI.Theming;

namespace EnterpriseUI.Sample
{
    public sealed class HighThroughputController
    {
        public async Task InitializeGridAsync()
        {
            var grid = new EnterpriseVirtualGrid { RowCount = 1000000, ColumnCount = 24 };
            var theme = ThemeManager.Instance.CurrentTheme;
            // Zero-allocation viewport projection active
            await grid.InitializeAsync();
        }
    }
}";
        _themeHandler = (_, t) => MarshalTheme(t);
        ThemeManager.Instance.ThemeChanged += _themeHandler;
    }

    private void MarshalTheme(ITheme theme)
    {
        if (IsDisposed) return;
        if (IsHandleCreated && InvokeRequired)
        {
            try { BeginInvoke(new Action(() => OnThemeChanged(theme))); } catch (InvalidOperationException) { }
            return;
        }
        OnThemeChanged(theme);
    }

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeManager.Instance.ThemeChanged -= _themeHandler;
        base.Dispose(disposing);
    }

    private float Scale => DeviceDpi / 96f;
    private int S(int logical) => (int)Math.Round(logical * Scale);
    private int LineHeight => S(20);
    private int TopPadding => S(8);
    private int PageLines => Math.Max(1, (ClientSize.Height - TopPadding) / LineHeight);
    private int GutterWidth => S(30) + Math.Max(2, _lines.Length.ToString(System.Globalization.CultureInfo.InvariantCulture).Length) * S(9);

    private void ResetView()
    {
        _collapsed.Clear();
        _layoutDirty = true;
        _firstVisible = _caretLine = _anchorLine = 0;
    }

    // Rebuilds line split, fold regions and the list of lines not hidden by a collapsed fold.
    private void EnsureLayout()
    {
        if (!_layoutDirty) return;
        _layoutDirty = false;
        _lines = _syntaxEditor.DocumentText.Replace("\r\n", "\n").Split('\n');
        _folds = new Dictionary<int, int>();
        if (EnableCodeFolding)
        {
            var open = new Stack<int>();
            for (var i = 0; i < _lines.Length; i++)
            {
                foreach (var c in _lines[i])
                {
                    if (c == '{') open.Push(i);
                    else if (c == '}' && open.Count > 0)
                    {
                        var start = open.Pop();
                        if (i > start && !_folds.ContainsKey(start)) _folds[start] = i;
                    }
                }
            }
        }

        _visible.Clear();
        var hiddenUntil = -1;
        for (var i = 0; i < _lines.Length; i++)
        {
            if (i <= hiddenUntil) continue;
            _visible.Add(i);
            if (_collapsed.Contains(i) && _folds.TryGetValue(i, out var end)) hiddenUntil = end;
        }
        ClampScroll();
    }

    private void ClampScroll() => _firstVisible = Math.Clamp(_firstVisible, 0, Math.Max(0, _visible.Count - PageLines));

    private int VisiblePosition(int line)
    {
        var index = _visible.BinarySearch(line);
        return Math.Clamp(index >= 0 ? index : ~index - 1, 0, Math.Max(0, _visible.Count - 1));
    }

    private void SetFold(int line, bool collapse)
    {
        EnsureLayout();
        if (!_folds.TryGetValue(line, out var end) || _collapsed.Contains(line) == collapse) return;
        if (collapse)
        {
            _collapsed.Add(line);
            if (_caretLine > line && _caretLine <= end) _caretLine = line;
            if (_anchorLine > line && _anchorLine <= end) _anchorLine = line;
        }
        else _collapsed.Remove(line);
        _layoutDirty = true;
        EnsureLayout();
        Invalidate();
    }

    private void ToggleFold(int line) => SetFold(line, !_collapsed.Contains(line));

    private void MoveCaret(int position, bool extend)
    {
        if (_visible.Count == 0) return;
        _caretLine = _visible[Math.Clamp(position, 0, _visible.Count - 1)];
        if (!extend) _anchorLine = _caretLine;
        var index = VisiblePosition(_caretLine);
        if (index < _firstVisible) _firstVisible = index;
        else if (index >= _firstVisible + PageLines) _firstVisible = index - PageLines + 1;
        ClampScroll();
        Invalidate();
    }

    private int RowAt(int y) => y < TopPadding ? -1 : (y - TopPadding) / LineHeight;

    /// <summary>Copies the selected lines (the caret line when nothing is selected) to the clipboard.</summary>
    public void CopySelection()
    {
        EnsureLayout();
        if (_lines.Length == 0) return;
        var first = Math.Min(_caretLine, _anchorLine);
        var last = Math.Max(_caretLine, _anchorLine);
        try { Clipboard.SetText(string.Join(Environment.NewLine, _lines.Skip(first).Take(last - first + 1))); }
        catch (System.Runtime.InteropServices.ExternalException) { System.Media.SystemSounds.Beep.Play(); }
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) switch
    {
        Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End => true,
        _ => base.IsInputKey(keyData)
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        EnsureLayout();
        if (_visible.Count == 0) return;
        var position = VisiblePosition(_caretLine);
        switch (e.KeyCode)
        {
            case Keys.Up: MoveCaret(position - 1, e.Shift); break;
            case Keys.Down: MoveCaret(position + 1, e.Shift); break;
            case Keys.PageUp: MoveCaret(position - PageLines, e.Shift); break;
            case Keys.PageDown: MoveCaret(position + PageLines, e.Shift); break;
            case Keys.Home: MoveCaret(0, e.Shift); break;
            case Keys.End: MoveCaret(_visible.Count - 1, e.Shift); break;
            case Keys.Left: SetFold(_caretLine, true); break;
            case Keys.Right: SetFold(_caretLine, false); break;
            case Keys.Enter or Keys.Space: ToggleFold(_caretLine); break;
            case Keys.A when e.Control:
                _anchorLine = 0;
                _caretLine = _lines.Length - 1;
                Invalidate();
                break;
            case Keys.C when e.Control:
            case Keys.Insert when e.Control:
                CopySelection();
                break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        EnsureLayout();
        var perNotch = SystemInformation.MouseWheelScrollLines;
        if (perNotch <= 0) perNotch = PageLines;
        _wheelRemainder -= e.Delta / 120f * perNotch;
        var step = (int)_wheelRemainder;
        if (step == 0) return;
        _wheelRemainder -= step;
        var next = Math.Clamp(_firstVisible + step, 0, Math.Max(0, _visible.Count - PageLines));
        if (next == _firstVisible) return;
        _firstVisible = next;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        EnsureLayout();
        var row = RowAt(e.Y);
        var position = _firstVisible + row;
        if (row < 0 || position >= _visible.Count) return;
        var line = _visible[position];
        if (e.X < GutterWidth && e.X >= GutterWidth - S(18) && _folds.ContainsKey(line))
        {
            ToggleFold(line);
            return;
        }
        MoveCaret(position, ModifierKeys.HasFlag(Keys.Shift));
        _dragging = true;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) MoveCaret(_firstVisible + Math.Max(0, RowAt(e.Y)), true);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
        Capture = false;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); ClampScroll(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        EnsureLayout();
        var g = e.Graphics;
        var bg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Surface, Color.White);
        var gutterBg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.SurfaceAlt, Color.FromArgb(240, 242, 246));
        var fg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.TextColor, Color.Black);
        var border = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.BorderColor, Color.LightGray);
        var primary = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Primary, Color.FromArgb(0, 120, 212));

        g.Clear(bg);
        int gutterW = GutterWidth;
        using var gutterBrush = new SolidBrush(gutterBg);
        using var borderPen = new Pen(border);
        using var lineNumBrush = new SolidBrush(Color.FromArgb(130, fg));
        using var kwBrush = new SolidBrush(Color.FromArgb(0, 92, 197));
        using var commentBrush = new SolidBrush(Color.FromArgb(34, 134, 58));
        using var defaultBrush = new SolidBrush(fg);
        using var selectionBrush = new SolidBrush(Color.FromArgb(70, primary));
        using var caretPen = new Pen(primary);

        g.FillRectangle(gutterBrush, 0, 0, gutterW, Height);
        g.DrawLine(borderPen, gutterW, 0, gutterW, Height);

        var selectionFirst = Math.Min(_caretLine, _anchorLine);
        var selectionLast = Math.Max(_caretLine, _anchorLine);
        int lineH = LineHeight;
        for (int position = _firstVisible; position < _visible.Count; position++)
        {
            int y = TopPadding + (position - _firstVisible) * lineH;
            if (y > Height) break;
            int i = _visible[position];
            string line = _lines[i];
            if (i >= selectionFirst && i <= selectionLast && selectionFirst != selectionLast)
                g.FillRectangle(selectionBrush, gutterW + 1, y, Width - gutterW - 2, lineH);
            if (Focused && i == _caretLine)
                g.DrawRectangle(caretPen, gutterW + 1, y, Width - gutterW - 3, lineH - 1);

            g.DrawString($"{i + 1,2}", Font, lineNumBrush, S(6), y);
            if (_folds.ContainsKey(i))
            {
                int box = S(9);
                int bx = gutterW - S(14);
                int by = y + S(4);
                g.DrawRectangle(borderPen, bx, by, box, box);
                g.DrawLine(borderPen, bx + S(2), by + box / 2, bx + box - S(2), by + box / 2);
                if (_collapsed.Contains(i)) g.DrawLine(borderPen, bx + box / 2, by + S(2), bx + box / 2, by + box - S(2));
            }

            if (line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                g.DrawString(line, Font, commentBrush, gutterW + S(10), y);
            }
            else
            {
                var brush = line.Contains("using ") || line.Contains("namespace ") || line.Contains("public ") || line.Contains("var ") || line.Contains("await ")
                    ? kwBrush : defaultBrush;
                g.DrawString(_collapsed.Contains(i) ? line + " ..." : line, Font, brush, gutterW + S(10), y);
            }
        }
        g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
    }
}

/// <summary>
/// Clean-room GDI+ Stephen Few EnterpriseBulletGraph Control.
/// </summary>
public class EnterpriseBulletGraphControl : Control, IThemeableControl
{
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private readonly EnterpriseBulletGraph _bulletGraph = new();
    private readonly EventHandler<ITheme> _themeHandler;
    private string _title = "Q4 Enterprise ARR Target ($M)";
    public string Title
    {
        get => _title;
        set
        {
            if (AccessibleName == _title) AccessibleName = value;
            _title = value;
            Invalidate();
        }
    }
    public string? ThemeOverride { get; set; }

    public double Minimum { get => _bulletGraph.Minimum; set { _bulletGraph.Minimum = value; Changed(); } }
    public double Maximum { get => _bulletGraph.Maximum; set { _bulletGraph.Maximum = value; Changed(); } }
    public double FeaturedMeasure { get => _bulletGraph.FeaturedMeasure; set { _bulletGraph.FeaturedMeasure = value; Changed(); } }
    public double ComparativeMeasure { get => _bulletGraph.ComparativeMeasure; set { _bulletGraph.ComparativeMeasure = value; Changed(); } }
    public List<GaugeRange> QualitativeRanges => _bulletGraph.QualitativeRanges;
    public bool IsAchievingTarget => _bulletGraph.IsAchievingTarget;

    public EnterpriseBulletGraphControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
        AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = _title;
        Size = new Size(680, 74);
        _themeHandler = (_, t) =>
        {
            if (IsDisposed) return;
            if (IsHandleCreated && InvokeRequired)
            {
                try { BeginInvoke(new Action(() => OnThemeChanged(t))); } catch (InvalidOperationException) { }
                return;
            }
            OnThemeChanged(t);
        };
        ThemeManager.Instance.ThemeChanged += _themeHandler;
    }

    private void Changed()
    {
        Invalidate();
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        Invalidate();
    }

    // Position of a value within [Minimum, Maximum] as 0..1.
    private float Fraction(double value)
    {
        var span = _bulletGraph.Maximum - _bulletGraph.Minimum;
        return span <= 0 ? 0f : (float)Math.Clamp((value - _bulletGraph.Minimum) / span, 0, 1);
    }

    private string Summary => FormattableString.Invariant(
        $"Actual {_bulletGraph.FeaturedMeasure:F1}, target {_bulletGraph.ComparativeMeasure:F1}, range {_bulletGraph.Minimum:F1} to {_bulletGraph.Maximum:F1}, {(IsAchievingTarget ? "target met" : "below target")}");

    protected override AccessibleObject CreateAccessibilityInstance() => new PartsAccessibleObject(this, () => Array.Empty<AccessiblePart>(), null, () => Summary);

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeManager.Instance.ThemeChanged -= _themeHandler;
        base.Dispose(disposing);
    }

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Chrome.Prepare(g);
        var bg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Surface, Color.White);
        var fg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.TextColor, Color.Black);
        var primary = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Primary, Color.FromArgb(0, 120, 212));
        var border = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.BorderColor, Color.LightGray);

        g.Clear(bg);
        using var fgBrush = new SolidBrush(fg);
        using var boldFont = new Font(Font, FontStyle.Bold);
        using var borderPen = new Pen(border);

        int labelW = 210;
        var rtl = Rtl.On(this);
        var summary = $"Actual: {_bulletGraph.FeaturedMeasure:F1}% | Target: {_bulletGraph.ComparativeMeasure:F1}%";
        if (rtl)
        {
            Chrome.DrawText(g, Title, boldFont, new Rectangle(Width - labelW + 10, 14, labelW - 20, boldFont.Height + 4), fg, ContentAlignment.TopLeft, rightToLeft: RightToLeft);
            Chrome.DrawText(g, summary, Font, new Rectangle(Width - labelW + 10, 36, labelW - 20, Font.Height + 4), fg, ContentAlignment.TopLeft, rightToLeft: RightToLeft);
        }
        else
        {
            g.DrawString(Title, boldFont, fgBrush, 10, 14);
            g.DrawString(summary, Font, fgBrush, 10, 36);
        }

        int barW = Math.Max(100, Width - labelW - 24);
        int barX = rtl ? 24 : labelW;
        int barY = 16;
        int barH = 36;

        // Values grow from the leading edge: left to right normally, right to left when mirrored.
        float XAt(float fraction) => rtl ? barX + barW - fraction * barW : barX + fraction * barW;

        Color[] qualColors = { Color.FromArgb(220, 224, 230), Color.FromArgb(190, 198, 210), Color.FromArgb(160, 172, 188) };
        for (int i = 0; i < _bulletGraph.QualitativeRanges.Count; i++)
        {
            var r = _bulletGraph.QualitativeRanges[i];
            float from = Fraction(r.From);
            float to = Fraction(r.To);
            float rx = rtl ? XAt(to) : XAt(from);
            float rw = (to - from) * barW;
            using var qBrush = new SolidBrush(qualColors[i % qualColors.Length]);
            g.FillRectangle(qBrush, rx, barY, rw, barH);
        }

        float featW = Fraction(_bulletGraph.FeaturedMeasure) * barW;
        using var featBrush = new SolidBrush(primary);
        g.FillRectangle(featBrush, rtl ? barX + barW - featW : barX, barY + 10, featW, barH - 20);

        float targetX = XAt(Fraction(_bulletGraph.ComparativeMeasure));
        using var targetPen = new Pen(Color.FromArgb(200, 30, 30), 3f);
        g.DrawLine(targetPen, targetX, barY + 4, targetX, barY + barH - 4);
        g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
    }
}


