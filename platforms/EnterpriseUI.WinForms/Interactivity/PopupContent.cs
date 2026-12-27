using System.Drawing.Drawing2D;
using EnterpriseUI.Editors.Interactivity;

namespace EnterpriseUI.WinForms;

internal enum PopupHitKind { None, Close, Action, Link, Body }

internal readonly record struct PopupHit(PopupHitKind Kind, int Index = -1, string? Href = null);

/// <summary>Icon, title, formatted message, action buttons and close button shared by callouts and toasts; painted on an opaque surface.</summary>
internal sealed class PopupContent : IDisposable
{
    private readonly Font _font;
    private readonly Font _bold;
    private readonly ControlColors _c;
    private readonly float _scale;
    private MarkupLayout? _message;
    private Rectangle _glyph, _title, _close;
    private Point _messageOrigin;
    private int _textWidth;
    private readonly List<Rectangle> _actions = new();

    public PopupContent(Font font, ControlColors colors, float scale)
    {
        _font = font;
        _bold = new Font(font, FontStyle.Bold);
        _c = colors;
        _scale = scale;
    }

    public string? Title { get; set; }
    public string Message { get; set; } = string.Empty;
    public LabelMarkupMode Mode { get; set; }
    public string? Glyph { get; set; }
    public Image? Icon { get; set; }
    public NotificationSeverity Severity { get; set; }
    public IReadOnlyList<NotificationAction> Actions { get; set; } = Array.Empty<NotificationAction>();
    public bool ShowClose { get; set; } = true;

    /// <summary>Mirrors the icon, text, actions and close button; takes effect on the next <see cref="Measure"/>.</summary>
    public bool RightToLeft { get; set; }
    public int MaxMessageLines { get; set; }
    public PopupHit Hover { get; set; }

    /// <summary>Color behind the text; empty uses the surface color.</summary>
    public Color Backdrop { get; set; }
    /// <summary>True when the message was cut by <see cref="MaxMessageLines"/> after <see cref="Measure"/>.</summary>
    public bool MessageTruncated => _message?.Truncated ?? false;
    /// <summary>Keyboard-focused element; none until keyboard navigation starts.</summary>
    public PopupHit Focus { get; set; }

    private int S(double v) => (int)Math.Round(v * _scale);

    public Color Accent => Severity switch
    {
        NotificationSeverity.Success => _c.Success,
        NotificationSeverity.Warning => _c.Warning,
        NotificationSeverity.Error => _c.Danger,
        _ => _c.Primary
    };

    private string GlyphText => Glyph ?? Severity switch { NotificationSeverity.Success => "✔", NotificationSeverity.Warning => "⚠", NotificationSeverity.Error => "✖", _ => "ℹ" };

    private bool HasLeading => Icon != null || GlyphText.Length > 0;
    private int Pad => S(14);
    private int LeadingColumn => HasLeading ? S(28) + S(10) : 0;
    private int CloseColumn => ShowClose ? S(22) + S(6) : 0;

    private IReadOnlyList<MarkupRun> Runs => LabelMarkup.Parse(Message, Mode);

    private int ActionsWidth => Actions.Count == 0 ? 0 : Actions.Sum(a => Chrome.MeasureText(a.Text, _bold) + S(26)) + S(8) * (Actions.Count - 1);

    /// <summary>Width that fits the text without wrapping, limited to the range.</summary>
    public int NaturalWidth(int min, int max)
    {
        using var layout = MarkupLayout.Create(Runs, _font, _c, 10000, false);
        var title = string.IsNullOrEmpty(Title) ? 0 : Chrome.MeasureText(Title, _bold) + CloseColumn;
        var body = Math.Max(Math.Max(layout.Size.Width, title), ActionsWidth);
        return Math.Clamp(body + LeadingColumn + Pad * 2, min, max);
    }

    public Size Measure(int width)
    {
        _message?.Dispose();
        var textLeft = Pad + LeadingColumn;
        var textWidth = Math.Max(S(60), width - textLeft - Pad);
        var y = Pad;
        _glyph = new Rectangle(Pad, y, S(28), S(28));
        var titleHeight = string.IsNullOrEmpty(Title) ? 0 : _bold.Height + S(2);
        _title = new Rectangle(textLeft, y + (HasLeading && titleHeight > 0 ? 0 : 0), Math.Max(10, textWidth - CloseColumn + Pad), titleHeight);
        _close = ShowClose ? new Rectangle(width - S(22) - S(8), S(8), S(22), S(22)) : Rectangle.Empty;
        y += titleHeight;
        _message = MarkupLayout.Create(Runs, _font, _c, textWidth, true, HorizontalAlignment.Left, MaxMessageLines);
        if (Message.Length > 0)
        {
            y += titleHeight > 0 ? S(4) : 0;
            _messageOrigin = new Point(textLeft, y);
            y += _message.Size.Height;
        }
        else _messageOrigin = new Point(textLeft, y);

        _actions.Clear();
        if (Actions.Count > 0)
        {
            y += S(12);
            var x = textLeft;
            var rowRight = width - Pad;
            foreach (var action in Actions)
            {
                var w = Chrome.MeasureText(action.Text, _bold) + S(26);
                if (x > textLeft && x + w > rowRight)
                {
                    x = textLeft;
                    y += S(28) + S(6);
                }

                _actions.Add(new Rectangle(x, y, w, S(28)));
                x += w + S(8);
            }

            y += S(28);
        }

        if (RightToLeft)
        {
            _glyph = Rtl.Mirror(_glyph, width);
            _title = Rtl.Mirror(_title, width);
            if (!_close.IsEmpty) _close = Rtl.Mirror(_close, width);
            _messageOrigin = new Point(width - textLeft - textWidth, _messageOrigin.Y);
            for (var i = 0; i < _actions.Count; i++) _actions[i] = Rtl.Mirror(_actions[i], width);
        }

        _textWidth = textWidth;
        var minimum = HasLeading ? Pad * 2 + S(28) : Pad * 2;
        return new Size(width, Math.Max(y + Pad, minimum));
    }

    public PopupHit HitTest(Point p)
    {
        if (!_close.IsEmpty && _close.Contains(p)) return new PopupHit(PopupHitKind.Close);
        for (var i = 0; i < _actions.Count; i++) if (_actions[i].Contains(p)) return new PopupHit(PopupHitKind.Action, i);
        if (_message?.LinkAt(p, _messageOrigin, RightToLeft) is { } href) return new PopupHit(PopupHitKind.Link, -1, href);
        return new PopupHit(PopupHitKind.Body);
    }

    /// <summary>Elements reachable with the keyboard, in visual order: actions, links, close.</summary>
    public IReadOnlyList<PopupHit> Focusable()
    {
        var list = new List<PopupHit>();
        for (var i = 0; i < _actions.Count; i++) list.Add(new PopupHit(PopupHitKind.Action, i));
        if (_message != null)
        {
            for (var i = 0; i < _message.Pieces.Count; i++)
                if (_message.Pieces[i].Href is { } href) list.Add(new PopupHit(PopupHitKind.Link, i, href));
        }

        if (!_close.IsEmpty) list.Add(new PopupHit(PopupHitKind.Close));
        return list;
    }

    /// <summary>Moves keyboard focus to the next (+1) or previous (-1) element; false when nothing is focusable.</summary>
    public bool MoveFocus(int step)
    {
        var items = Focusable();
        if (items.Count == 0) return false;
        var index = -1;
        for (var i = 0; i < items.Count; i++) if (items[i] == Focus) index = i;
        index = index < 0 ? (step > 0 ? 0 : items.Count - 1) : (index + step + items.Count) % items.Count;
        Focus = items[index];
        return true;
    }

    public void Paint(Graphics g, Size size)
    {
        var accent = Accent;
        var back = Backdrop.IsEmpty ? _c.Surface : Backdrop;
        if (HasLeading)
        {
            var circle = Chrome.Blend(_c.Surface, accent, 0.16);
            using (var brush = new SolidBrush(circle)) g.FillEllipse(brush, _glyph);
            if (Icon != null) g.DrawImage(Icon, Rectangle.Inflate(_glyph, -S(5), -S(5)));
            else TextRenderer.DrawText(g, GlyphText, GlyphFonts.Get(_font.SizeInPoints + 1.5f), _glyph, accent, circle, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        if (!string.IsNullOrEmpty(Title)) Chrome.DrawText(g, Title, _bold, _title, _c.Text, rightToLeft: RightToLeft ? System.Windows.Forms.RightToLeft.Yes : System.Windows.Forms.RightToLeft.No, back: back);
        _message?.Draw(g, _messageOrigin, null, RightToLeft, back);

        for (var i = 0; i < _actions.Count; i++)
        {
            var action = Actions[i];
            var r = _actions[i];
            var hot = Hover.Kind == PopupHitKind.Action && Hover.Index == i;
            if (action.IsPrimary)
            {
                var fill = Chrome.Blend(accent, Color.White, hot ? 0.15 : 0);
                Chrome.FillRounded(g, r, fill, 4);
                Chrome.DrawText(g, action.Text, _bold, r, ColorUtil.Readable(fill), ContentAlignment.MiddleCenter, back: fill);
            }
            else
            {
                var plate = hot ? Chrome.Blend(_c.Surface, accent, 0.14) : _c.Surface;
                Chrome.FillRounded(g, r, plate, 4);
                Chrome.DrawRoundedBorder(g, r, hot ? accent : _c.Border, 4);
                Chrome.DrawText(g, action.Text, _bold, r, _c.Text, ContentAlignment.MiddleCenter, back: plate);
            }

            if (Focus.Kind == PopupHitKind.Action && Focus.Index == i) Chrome.DrawFocusRing(g, r, _c, 4);
        }

        if (Focus.Kind == PopupHitKind.Link && Focus.Index >= 0 && _message != null && Focus.Index < _message.Pieces.Count)
        {
            var piece = _message.Pieces[Focus.Index];
            var box = new Rectangle(RightToLeft ? _messageOrigin.X + _textWidth - piece.Bounds.Right : _messageOrigin.X + piece.Bounds.X, _messageOrigin.Y + piece.Bounds.Y, piece.Bounds.Width, piece.Bounds.Height);
            Chrome.DrawFocusRing(g, Rectangle.Inflate(box, 2, 1), _c, 2);
        }

        if (_close.IsEmpty) return;
        if (Focus.Kind == PopupHitKind.Close) Chrome.DrawFocusRing(g, _close, _c, _close.Width / 2);
        var closeHot = Hover.Kind == PopupHitKind.Close;
        if (closeHot) Chrome.FillRounded(g, _close, Chrome.Blend(_c.Surface, _c.Muted, 0.25), _close.Width / 2);
        using var pen = new Pen(closeHot ? _c.Text : _c.Muted, Math.Max(1.5f, S(1.6))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        var m = S(7);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawLine(pen, _close.X + m, _close.Y + m, _close.Right - m, _close.Bottom - m);
        g.DrawLine(pen, _close.X + m, _close.Bottom - m, _close.Right - m, _close.Y + m);
    }

    public void Dispose()
    {
        _message?.Dispose();
        _bold.Dispose();
    }
}
