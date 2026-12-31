using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Grids;
using EnterpriseUI.Theming;

namespace EnterpriseUI.WinForms;

public enum ChevronDirection { Up, Down, Left, Right }

/// <summary>Colors every data control paints with, derived from the active theme (or the system colors in Windows high contrast).</summary>
public sealed class ControlColors
{
    public Color Surface, Alt, Header, Border, Text, Muted, Primary, PrimaryText, Danger, Success, Warning;
    public Color SelectionBack, SelectionText, HoverBack, FocusRing, HighlightBack, HighlightText, ErrorBack, Disabled;
    public Color PrimaryHover, PrimaryActive;
    public bool HighContrast;

    public static ControlColors FromTheme(ITheme theme)
    {
        if (SystemInformation.HighContrast)
        {
            return new ControlColors
            {
                Surface = SystemColors.Window, Alt = SystemColors.Window, Header = SystemColors.Control, Border = SystemColors.WindowText,
                Text = SystemColors.WindowText, Muted = SystemColors.GrayText, Primary = SystemColors.Highlight, PrimaryText = SystemColors.HighlightText,
                Danger = Color.Red, Success = SystemColors.WindowText, Warning = SystemColors.WindowText, SelectionBack = SystemColors.Highlight,
                SelectionText = SystemColors.HighlightText, HoverBack = SystemColors.Control, FocusRing = SystemColors.WindowText, HighlightBack = SystemColors.Highlight,
                HighlightText = SystemColors.HighlightText, ErrorBack = SystemColors.Window, Disabled = SystemColors.GrayText, HighContrast = true,
                PrimaryHover = SystemColors.Highlight, PrimaryActive = SystemColors.Highlight
            };
        }

        var p = GridPalette.FromTheme(theme);
        return new ControlColors
        {
            Surface = Hex(p.Surface), Alt = Hex(p.Alt), Header = Hex(p.Header), Border = Hex(p.Border), Text = Hex(p.Text), Muted = Hex(p.Muted),
            Primary = Hex(p.Primary), PrimaryText = Hex(p.PrimaryText), Danger = Hex(p.Danger), Success = Hex(p.Success), Warning = Hex(p.Warning),
            SelectionBack = Hex(p.SelectionBack), SelectionText = Hex(p.SelectionText), HoverBack = Hex(p.HoverBack), FocusRing = Hex(p.FocusRing),
            HighlightBack = Hex(p.HighlightBack), HighlightText = Hex(p.HighlightText), ErrorBack = Hex(p.ErrorBack), Disabled = Hex(p.Muted), HighContrast = p.HighContrast,
            PrimaryHover = Hex(GridPalette.Resolve(theme, DesignTokens.PrimaryHover, GridPalette.Blend(p.Primary, "#FFFFFF", 0.14), p.Surface)),
            PrimaryActive = Hex(GridPalette.Resolve(theme, DesignTokens.PrimaryActive, GridPalette.Blend(p.Primary, "#000000", 0.18), p.Surface))
        };
    }

    private static Color Hex(string value)
    {
        try { return ColorTranslator.FromHtml(value); }
        catch (Exception ex) when (ex is ArgumentException or FormatException) { return Color.Magenta; }
    }
}

/// <summary>Spacing scale in logical pixels; use these instead of ad-hoc values.</summary>
public static class Spacing
{
    public const int Xxs = 2, Xs = 4, Sm = 6, Md = 8, Lg = 12, Xl = 16, Xxl = 20, Huge = 24, Max = 32;
}

/// <summary>Corner radius per control family in logical pixels.</summary>
public static class Radii
{
    public const int CheckBox = 2, Button = 4, Input = 4, Toolbar = 4, Menu = 4, Panel = 6, Popup = 6, Card = 8, Dialog = 8;
}

/// <summary>The shared visual language: 1 px borders, theme-driven corners, a 2 px focus ring, tinted hover and selection with an accent bar.</summary>
public static class Chrome
{
    /// <summary>Corner radius used when no theme token is available; controls read <see cref="Radius"/> instead.</summary>
    public const int CornerRadius = 4;

    /// <summary>Pass as a radius to use the active theme's <c>border-radius</c>.</summary>
    public const int ThemeRadius = -1;

    public const float BorderWidth = 1f;
    public const float FocusWidth = 2f;

    private sealed class RadiusCache
    {
        public RadiusCache(ITheme theme, int radius, int large, ThemeStyle style) { Theme = theme; Radius = radius; Large = large; Style = style; }
        public ITheme Theme { get; }
        public int Radius { get; }
        public int Large { get; }
        public ThemeStyle Style { get; }
    }

    private static RadiusCache? _radiusCache;

    /// <summary>Corner radius of the active theme's <c>border-radius</c> token (0 for square families such as Ribbon and High Contrast), in logical pixels.</summary>
    public static int Radius => Current().Radius;

    /// <summary>Corner radius of the active theme's <c>border-radius-lg</c> token, for panels, cards and popups.</summary>
    public static int RadiusLarge => Current().Large;

    /// <summary>Corner radius a theme asks for, without reading the active theme.</summary>
    public static int RadiusFor(ITheme theme) => Measure(theme).Radius;

    /// <summary>Shape and surface style (button shape, gradients, input look, grid lines, selection mark) of the active theme.</summary>
    public static ThemeStyle Style => Current().Style;

    /// <summary>Style a theme asks for, without reading the active theme.</summary>
    public static ThemeStyle StyleFor(ITheme theme) => Measure(theme).Style;

    /// <summary>Corner radius of buttons in logical pixels: square, the theme radius, or as round as the button is high (clamped when drawn).</summary>
    public static int ButtonRadius => ButtonRadiusFor(Current());

    private static int ButtonRadiusFor(RadiusCache cache) => cache.Style.ButtonShape switch
    {
        ButtonShape.Rectangle => 0,
        ButtonShape.Pill => PillRadius,
        _ => cache.Radius
    };

    /// <summary>A radius that rounds a shape fully; <see cref="RoundedRect"/> clamps it to half of the shorter side.</summary>
    public const int PillRadius = 1000;

    private static RadiusCache Current()
    {
        var theme = EnterpriseUI.Theming.ThemeManager.Instance.CurrentTheme;
        var cache = _radiusCache;
        if (cache != null && ReferenceEquals(cache.Theme, theme)) return cache;
        return _radiusCache = Measure(theme);
    }

    private static RadiusCache Measure(ITheme theme)
    {
        var radius = Math.Clamp(EnterpriseThemeEngine.GetPixels(theme, DesignTokens.BorderRadius, CornerRadius), 0, 12);
        var large = Math.Clamp(EnterpriseThemeEngine.GetPixels(theme, DesignTokens.BorderRadiusLg, radius * 2), 0, 16);
        return new RadiusCache(theme, radius, large, ThemeStyle.FromTheme(theme));
    }

    private static int ResolveRadius(int radius) => radius < 0 ? Radius : radius;

    /// <summary>Focus ring width scaled to the DPI of the surface being painted.</summary>
    public static float FocusWidthFor(Graphics g) => FocusWidth * Math.Max(1f, g.DpiX / 96f);

    /// <summary>Anti-aliased shapes and grid-fitted ClearType text; call at the start of a paint.</summary>
    public static void Prepare(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
    }

    /// <summary>For Graphics created from a Bitmap: GDI text there renders smeared unless it is drawn with an opaque back color (see the <c>back</c> parameter of <see cref="DrawText"/>).</summary>
    internal static void PrepareOffscreen(Graphics g) => Prepare(g);

    public static Color Blend(Color start, Color end, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            (int)(start.A + (end.A - start.A) * amount), (int)(start.R + (end.R - start.R) * amount),
            (int)(start.G + (end.G - start.G) * amount), (int)(start.B + (end.B - start.B) * amount));
    }

    public static GraphicsPath RoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0 || rect.Width <= 0 || rect.Height <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }

        var d = Math.Max(1, Math.Min(radius * 2, Math.Min(rect.Width, rect.Height)));

        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Rectangle whose top corners are rounded and whose bottom corners are square, for tabs.</summary>
    public static GraphicsPath TopRoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        if (radius <= 0 || d < 2)
        {
            path.AddRectangle(rect);
            return path;
        }

        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddLine(rect.Right, rect.Bottom, rect.X, rect.Bottom);
        path.CloseFigure();
        return path;
    }

    public static void FillRounded(Graphics g, Rectangle rect, Color color, int radius)
    {
        using var path = RoundedRect(rect, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void DrawRoundedBorder(Graphics g, Rectangle rect, Color color, int radius, float width = BorderWidth)
    {
        using var path = RoundedRect(new Rectangle(rect.X, rect.Y, rect.Width - 1, rect.Height - 1), radius);
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
    }

    /// <summary>
    /// Fills a rounded shape with the theme's surface style: a flat color, a vertical gradient (lighter on top), or a glossy
    /// gel (a lighter upper half over a base that brightens toward the bottom). High contrast always paints flat.
    /// </summary>
    public static void FillSurface(Graphics g, Rectangle rect, Color color, int radius, SurfaceFill fill, ControlColors? colors = null)
    {
        if (fill == SurfaceFill.Flat || rect.Width < 2 || rect.Height < 3 || (colors?.HighContrast ?? SystemInformation.HighContrast))
        {
            FillRounded(g, rect, color, radius);
            return;
        }

        var strength = Style.GradientStrength;
        using var path = RoundedRect(rect, radius);
        if (fill == SurfaceFill.Gradient)
        {
            using var brush = new LinearGradientBrush(new Rectangle(rect.X, rect.Y - 1, rect.Width, rect.Height + 2), Blend(color, Color.White, strength), Blend(color, Color.Black, strength * 0.55), LinearGradientMode.Vertical);
            g.FillPath(brush, path);
            return;
        }

        var half = rect.Height / 2;
        var bounds = new Rectangle(rect.X, rect.Y - 1, rect.Width, rect.Height + 2);
        using (var body = new LinearGradientBrush(bounds, Blend(color, Color.Black, strength * 0.5), Blend(color, Color.White, strength * 0.6), LinearGradientMode.Vertical))
        {
            g.FillPath(body, path);
        }

        var upper = new Rectangle(rect.X, rect.Y - 1, rect.Width, half + 1);
        var state = g.Save();
        g.IntersectClip(upper);
        using (var gloss = new LinearGradientBrush(upper, Color.FromArgb((int)Math.Clamp(strength * 620, 0, 200), Color.White), Color.FromArgb((int)Math.Clamp(strength * 140, 0, 60), Color.White), LinearGradientMode.Vertical))
        {
            g.FillPath(gloss, path);
        }

        g.Restore(state);
    }

    /// <summary>A soft drop shadow under a raised shape (Material-style buttons); skipped in high contrast.</summary>
    public static void DrawElevation(Graphics g, Rectangle rect, int radius, int level = 1)
    {
        if (SystemInformation.HighContrast || rect.Width < 4 || rect.Height < 4) return;
        var scale = Math.Max(1f, g.DpiX / 96f);
        for (var i = level + 1; i >= 1; i--)
        {
            var spread = (int)Math.Round(i * scale);
            var shadow = Rectangle.Inflate(rect, spread - 1, spread - 1);
            shadow.Offset(0, (int)Math.Round(Math.Max(1, i - 1) * scale));
            using var path = RoundedRect(shadow, radius + spread);
            using var brush = new SolidBrush(Color.FromArgb(Math.Max(5, 26 - i * 6), 0, 0, 0));
            g.FillPath(brush, path);
        }
    }

    /// <summary>
    /// Surface with a border that turns into the accent when focused; the frame every input-like control starts with.
    /// An underline theme paints only a bottom line (thicker and in the accent when focused), a filled theme adds a tinted field above it.
    /// </summary>
    public static void DrawFrame(Graphics g, Rectangle rect, ControlColors c, bool focused, bool hovered, int radius = ThemeRadius, bool enabled = true) =>
        DrawInputSurface(g, rect, c, enabled ? c.Surface : Blend(c.Surface, c.Border, 0.12), focused, hovered, false, enabled, radius);

    /// <summary>Background of an editable field: the surface, tinted for filled-input themes.</summary>
    public static Color FieldBack(ControlColors c) => !c.HighContrast && Style.Input == InputStyle.Filled ? Blend(c.Surface, c.Alt, 0.8) : c.Surface;

    /// <summary>Input frame with an explicit field color and an error state (danger-colored, drawn at focus width); see <see cref="DrawFrame"/>.</summary>
    public static void DrawInputSurface(Graphics g, Rectangle rect, ControlColors c, Color back, bool focused, bool hovered, bool error, bool enabled = true, int radius = ThemeRadius)
    {
        radius = ResolveRadius(radius);
        var input = c.HighContrast ? InputStyle.Box : Style.Input;
        var line = error ? c.Danger : !enabled ? c.Border : focused ? c.FocusRing : hovered ? Blend(c.Border, c.Primary, 0.55) : c.Border;
        if (input == InputStyle.Box || rect.Height <= 8)
        {
            FillRounded(g, rect, back, radius);
            DrawRoundedBorder(g, rect, line, radius, focused || error ? FocusWidthFor(g) : BorderWidth);
            return;
        }

        if (input == InputStyle.Filled && enabled && back == c.Surface) back = FieldBack(c);
        var top = Math.Min(radius, rect.Height / 2);
        using (var path = new GraphicsPath())
        {
            var d = Math.Max(1, top * 2);
            if (top <= 0)
            {
                path.AddRectangle(rect);
            }
            else
            {
                path.AddArc(rect.X, rect.Y, d, d, 180, 90);
                path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
                path.AddLine(rect.Right, rect.Bottom, rect.X, rect.Bottom);
                path.CloseFigure();
            }

            using var brush = new SolidBrush(back);
            g.FillPath(brush, path);
        }

        var scale = Math.Max(1f, g.DpiX / 96f);
        var color = error || focused || !enabled ? line : hovered ? Blend(c.Border, c.Text, 0.5) : Blend(c.Border, c.Text, 0.25);
        var width = (focused || error ? 2f : 1f) * scale;
        using var pen = new Pen(color, width);
        var y = rect.Bottom - width / 2f;
        g.DrawLine(pen, rect.X, y, rect.Right, y);
    }
    /// <summary>Header band of a grid or list: flat, gradient or glossy according to the theme.</summary>
    public static void FillHeader(Graphics g, Rectangle rect, Color color, ControlColors c) =>
        FillSurface(g, rect, color, 0, c.HighContrast ? SurfaceFill.Flat : Style.HeaderFill, c);

    /// <summary>Row or item background in the selection shape of the theme: a square or rounded fill, with the accent bar added by <see cref="DrawSelectionBar"/> for bar themes.</summary>
    public static void FillItem(Graphics g, Rectangle row, Color color, ControlColors c) => FillItem(g, row, color, c.HighContrast);

    public static void FillItem(Graphics g, Rectangle row, Color color, bool highContrast)
    {
        var shape = highContrast ? SelectionShape.Rectangle : Style.Selection;
        if (shape == SelectionShape.Rounded && row.Width > 6 && row.Height > 6)
        {
            var inset = Rectangle.Inflate(row, -Math.Min(3, row.Width / 8), -1);
            FillRounded(g, inset, color, Math.Max(2, Math.Min(Radius, inset.Height / 2)));
            return;
        }

        using var brush = new SolidBrush(color);
        g.FillRectangle(brush, row);
    }

    public static void DrawFocusRing(Graphics g, Rectangle rect, ControlColors c, int radius = ThemeRadius)
    {
        using var path = RoundedRect(Rectangle.Inflate(rect, -1, -1), ResolveRadius(radius));
        using var pen = new Pen(c.FocusRing, FocusWidthFor(g));
        g.DrawPath(pen, path);
    }

    /// <summary>Background of a list-like row: selection tint, hover tint or the surface; the accent bar is drawn by <see cref="DrawSelectionBar"/>.</summary>
    public static Color ItemBack(ControlColors c, bool selected, bool hovered, bool alternate = false)
    {
        if (selected) return c.SelectionBack;
        if (hovered) return c.HighContrast ? c.Header : c.HoverBack;
        return alternate && !c.HighContrast ? Blend(c.Surface, c.Alt, 0.5) : c.Surface;
    }

    public static void DrawSelectionBar(Graphics g, Rectangle row, ControlColors c, int width)
    {
        if (c.HighContrast || Style.Selection != SelectionShape.Bar) return;
        using var brush = new SolidBrush(c.Primary);
        g.FillRectangle(brush, row.X, row.Y + 2, width, Math.Max(1, row.Height - 4));
    }

    /// <summary>Corner radius of selected and hovered list items in logical pixels: square for square selection, the theme radius for rounded selection, 3 for bar selection.</summary>
    public static int ItemRadius => Style.Selection switch
    {
        SelectionShape.Rectangle => 0,
        SelectionShape.Rounded => Math.Max(3, Radius),
        _ => 3
    };

    /// <summary>Corner radius of check boxes: square for square themes, otherwise <see cref="Radii.CheckBox"/>.</summary>
    public static int CheckRadius => Style.Check == CheckShape.Rectangle ? 0 : Radii.CheckBox;

    public static void DrawCheckBox(Graphics g, ControlColors c, Rectangle box, CheckState state, bool enabled = true, bool hovered = false)
    {
        var border = enabled ? (hovered ? c.Primary : c.Text) : c.Disabled;
        var radius = CheckRadius;
        if (state != CheckState.Unchecked) FillRounded(g, box, enabled ? c.Primary : c.Disabled, radius);
        DrawRoundedBorder(g, new Rectangle(box.X, box.Y, box.Width + 1, box.Height + 1), state != CheckState.Unchecked && enabled ? c.Primary : border, radius, 1.25f);
        if (state == CheckState.Unchecked) return;

        using var mark = new Pen(c.PrimaryText, Math.Max(1.75f, box.Width / 8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        if (state == CheckState.Checked)
        {
            g.DrawLines(mark, new[]
            {
                new PointF(box.X + box.Width * 0.22f, box.Y + box.Height * 0.52f),
                new PointF(box.X + box.Width * 0.42f, box.Y + box.Height * 0.72f),
                new PointF(box.X + box.Width * 0.78f, box.Y + box.Height * 0.28f)
            });
        }
        else
        {
            g.DrawLine(mark, box.X + box.Width * 0.25f, box.Y + box.Height / 2f, box.Right - box.Width * 0.25f, box.Y + box.Height / 2f);
        }
    }

    public static void DrawChevron(Graphics g, Rectangle area, ChevronDirection direction, Color color, float width = 1.6f)
    {
        var size = Math.Max(3, Math.Min(area.Width, area.Height) / 4);
        var cx = area.X + area.Width / 2f;
        var cy = area.Y + area.Height / 2f;
        using var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        var points = direction switch
        {
            ChevronDirection.Down => new[] { new PointF(cx - size, cy - size / 2f), new PointF(cx, cy + size / 2f), new PointF(cx + size, cy - size / 2f) },
            ChevronDirection.Up => new[] { new PointF(cx - size, cy + size / 2f), new PointF(cx, cy - size / 2f), new PointF(cx + size, cy + size / 2f) },
            ChevronDirection.Left => new[] { new PointF(cx + size / 2f, cy - size), new PointF(cx - size / 2f, cy), new PointF(cx + size / 2f, cy + size) },
            _ => new[] { new PointF(cx - size / 2f, cy - size), new PointF(cx + size / 2f, cy), new PointF(cx - size / 2f, cy + size) }
        };
        g.DrawLines(pen, points);
    }

    public static void DrawFilledChevron(Graphics g, Rectangle area, bool expanded, Color color)
    {
        var s = Math.Max(3, area.Width / 4);
        var cx = area.X + area.Width / 2f;
        var cy = area.Y + area.Height / 2f;
        using var brush = new SolidBrush(color);
        g.FillPolygon(brush, expanded
            ? new[] { new PointF(cx - s, cy - s / 2f), new PointF(cx + s, cy - s / 2f), new PointF(cx, cy + s) }
            : new[] { new PointF(cx - s / 2f, cy - s), new PointF(cx + s, cy), new PointF(cx - s / 2f, cy + s) });
    }

    /// <summary>Flags for painted text. Pass <paramref name="rightToLeft"/> to mirror the alignment and set the RTL reading order; pass <paramref name="mnemonic"/> to honor '&amp;' (default off, '&amp;' is literal).</summary>
    public static TextFormatFlags TextFlags(ContentAlignment alignment = ContentAlignment.MiddleLeft, bool wrap = false, RightToLeft rightToLeft = RightToLeft.No, bool mnemonic = false)
    {
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        if (!mnemonic) flags |= TextFormatFlags.NoPrefix;
        if (rightToLeft == RightToLeft.Yes)
        {
            flags |= TextFormatFlags.RightToLeft;
            alignment = alignment switch
            {
                ContentAlignment.TopLeft => ContentAlignment.TopRight,
                ContentAlignment.TopRight => ContentAlignment.TopLeft,
                ContentAlignment.MiddleLeft => ContentAlignment.MiddleRight,
                ContentAlignment.MiddleRight => ContentAlignment.MiddleLeft,
                ContentAlignment.BottomLeft => ContentAlignment.BottomRight,
                ContentAlignment.BottomRight => ContentAlignment.BottomLeft,
                _ => alignment
            };
        }

        flags |= alignment switch
        {
            ContentAlignment.TopLeft => TextFormatFlags.Top | TextFormatFlags.Left,
            ContentAlignment.TopCenter => TextFormatFlags.Top | TextFormatFlags.HorizontalCenter,
            ContentAlignment.TopRight => TextFormatFlags.Top | TextFormatFlags.Right,
            ContentAlignment.MiddleCenter => TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter,
            ContentAlignment.MiddleRight => TextFormatFlags.VerticalCenter | TextFormatFlags.Right,
            ContentAlignment.BottomLeft => TextFormatFlags.Bottom | TextFormatFlags.Left,
            ContentAlignment.BottomCenter => TextFormatFlags.Bottom | TextFormatFlags.HorizontalCenter,
            ContentAlignment.BottomRight => TextFormatFlags.Bottom | TextFormatFlags.Right,
            _ => TextFormatFlags.VerticalCenter | TextFormatFlags.Left
        };
        return wrap ? flags | TextFormatFlags.WordBreak : flags | TextFormatFlags.SingleLine;
    }

    /// <param name="back">Opaque color behind the text; required when drawing onto a Bitmap-backed Graphics.</param>
    public static void DrawText(Graphics g, string text, Font font, Rectangle bounds, Color color, ContentAlignment alignment = ContentAlignment.MiddleLeft, bool wrap = false, RightToLeft rightToLeft = RightToLeft.No, bool mnemonic = false, Color? back = null) =>
        TextRenderer.DrawText(g, text, font, bounds, color, back ?? Color.Empty, TextFlags(alignment, wrap, rightToLeft, mnemonic));

    public static int MeasureText(string text, Font font) =>
        TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
}

/// <summary>Accessible object for a custom control that has one default action, an optional value and extra states.</summary>
internal sealed class ActionAccessibleObject : Control.ControlAccessibleObject
{
    private readonly Action _invoke;
    private readonly Func<string?> _defaultAction;
    private readonly Func<string?>? _value;
    private readonly Func<AccessibleStates>? _states;

    public ActionAccessibleObject(Control owner, Action invoke, Func<string?> defaultAction, Func<string?>? value = null, Func<AccessibleStates>? states = null) : base(owner)
    {
        _invoke = invoke;
        _defaultAction = defaultAction;
        _value = value;
        _states = states;
    }

    public override string? DefaultAction => _defaultAction();

    public override string? Value
    {
        get => _value is null ? base.Value : _value();
        set { }
    }

    public override AccessibleStates State => base.State | (_states?.Invoke() ?? AccessibleStates.None);

    public override void DoDefaultAction()
    {
        if (!Owner.IsHandleCreated || !Owner.Enabled) return;
        if (Owner.InvokeRequired) Owner.BeginInvoke(_invoke);
        else _invoke();
    }
}

/// <summary>One painted sub-element (button, key, thumb, step) as accessibility sees it; <see cref="Bounds"/> are in the owner's client coordinates.</summary>
internal sealed class AccessiblePart
{
    public string Name = string.Empty;
    public Rectangle Bounds;
    public AccessibleRole Role = AccessibleRole.PushButton;
    public AccessibleStates State = AccessibleStates.Focusable;
    public string? Value;
    public string? DefaultAction = "Press";
    public Action? Invoke;
}

/// <summary>Accessible object whose children are the hosted inner controls (if any) followed by painted <see cref="AccessiblePart"/>s.</summary>
internal sealed class PartsAccessibleObject : Control.ControlAccessibleObject
{
    private readonly Func<IReadOnlyList<AccessiblePart>> _parts;
    private readonly Func<IReadOnlyList<Control>>? _inners;
    private readonly Func<string?>? _value;

    public PartsAccessibleObject(Control owner, Func<IReadOnlyList<AccessiblePart>> parts, Func<IReadOnlyList<Control>>? inners = null, Func<string?>? value = null) : base(owner)
    {
        _parts = parts;
        _inners = inners;
        _value = value;
    }

    private int InnerCount => _inners?.Invoke().Count ?? 0;

    public override string? Value
    {
        get => _value is null ? base.Value : _value();
        set => base.Value = value;
    }

    public override int GetChildCount() => InnerCount + _parts().Count;

    public override AccessibleObject? GetChild(int index)
    {
        var inners = _inners?.Invoke();
        var innerCount = inners?.Count ?? 0;
        if (index >= 0 && index < innerCount) return inners![index].AccessibilityObject;
        var part = index - innerCount;
        return part < 0 || part >= _parts().Count ? null : new PartObject(this, part);
    }

    public override AccessibleObject? HitTest(int x, int y)
    {
        var point = Owner.PointToClient(new Point(x, y));
        var parts = _parts();
        var offset = InnerCount;
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i].Bounds.Contains(point)) return GetChild(i + offset);
        }

        return base.HitTest(x, y);
    }

    private sealed class PartObject : AccessibleObject
    {
        private readonly PartsAccessibleObject _parent;
        private readonly int _index;

        public PartObject(PartsAccessibleObject parent, int index)
        {
            _parent = parent;
            _index = index;
        }

        private AccessiblePart? Part
        {
            get
            {
                var parts = _parent._parts();
                return _index < parts.Count ? parts[_index] : null;
            }
        }

        public override AccessibleObject? Parent => _parent;
        public override string? Name => Part?.Name;
        public override string? Value { get => Part?.Value; set { } }
        public override AccessibleRole Role => Part?.Role ?? AccessibleRole.None;
        public override string? DefaultAction => Part is { Invoke: not null } part ? part.DefaultAction : null;
        public override Rectangle Bounds => Part is { } part ? _parent.Owner.RectangleToScreen(part.Bounds) : Rectangle.Empty;

        public override AccessibleStates State
        {
            get
            {
                var state = Part?.State ?? AccessibleStates.Invisible;
                return _parent.Owner.Enabled ? state : state | AccessibleStates.Unavailable;
            }
        }

        public override void DoDefaultAction()
        {
            if (_parent.Owner.Enabled) Part?.Invoke?.Invoke();
        }
    }
}

/// <summary>Base of the data controls: theme-aware colors, DPI scaling, hover tracking, a shared frame and focus handling.</summary>
public abstract class EnterpriseControlBase : Control, IThemeableControl
{
    private readonly EventHandler<ITheme> _themeHandler;
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private ControlColors? _colors;
    private Font? _boldFont;
    private bool _hovered;
    private bool _fontInitialized;

    protected EnterpriseControlBase()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
        DoubleBuffered = true;
        TabStop = true;
        _themeHandler = (_, theme) =>
        {
            if (!IsDisposed) OnThemeChanged(theme);
        };
        ThemeManager.Instance.ThemeChanged += _themeHandler;
    }

    public string? ThemeOverride { get; set; }

    protected ControlColors Colors => _colors ??= ControlColors.FromTheme(_theme);
    protected float DpiScale => DeviceDpi / 96f;
    protected int S(double logical) => (int)Math.Round(logical * DpiScale);
    protected bool IsHovered => _hovered;
    protected Font BoldFont => _boldFont ??= new Font(Font, FontStyle.Bold);

    /// <summary>Bounds inside the 1 px frame; content is painted and hit-tested here.</summary>
    protected Rectangle InnerBounds => new(1, 1, Math.Max(0, Width - 2), Math.Max(0, Height - 2));

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        _colors = null;
        if (IsHandleCreated && InvokeRequired)
        {
            try { BeginInvoke(new Action(ApplyThemeChange)); } catch (InvalidOperationException) { }
            return;
        }
        ApplyThemeChange();
    }

    private void ApplyThemeChange()
    {
        BackColor = Colors.Surface;
        ForeColor = Colors.Text;
        OnThemeApplied();
        Invalidate();
    }

    /// <summary>Called after the palette changed, for controls that own child controls to recolor.</summary>
    protected virtual void OnThemeApplied()
    {
    }

    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        _colors = null;
        ApplyThemeChange();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        if (!_fontInitialized)
        {
            _fontInitialized = true;
            Font = new Font("Segoe UI", 10f);
        }
        base.OnHandleCreated(e);
        BackColor = Colors.Surface;
        ForeColor = Colors.Text;
    }

    protected override void OnFontChanged(EventArgs e)
    {
        _fontInitialized = true;
        base.OnFontChanged(e);
        _boldFont?.Dispose();
        _boldFont = null;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    /// <summary>Fills the control with the surface and draws the frame; call first in OnPaint.</summary>
    protected void PaintFrame(Graphics g, bool drawFocus = true, int radius = Chrome.ThemeRadius)
    {
        Chrome.Prepare(g);
        g.Clear(Parent?.BackColor ?? Colors.Surface);
        Chrome.DrawFrame(g, new Rectangle(0, 0, Width, Height), Colors, drawFocus && Focused, IsHovered, radius, Enabled);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ThemeManager.Instance.ThemeChanged -= _themeHandler;
            _boldFont?.Dispose();
        }
        base.Dispose(disposing);
    }
}
