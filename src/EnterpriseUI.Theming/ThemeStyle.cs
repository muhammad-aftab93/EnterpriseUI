using System.Globalization;
using EnterpriseUI.Abstractions.Theming;

namespace EnterpriseUI.Theming;

/// <summary>Outline of buttons; a pill is as round as the button is high.</summary>
public enum ButtonShape { Rectangle, Rounded, Pill }

/// <summary>How a surface (button face, header) is filled; glossy adds a lighter upper half.</summary>
public enum SurfaceFill { Flat, Gradient, Glossy }

/// <summary>Look of text inputs: a full box, only a bottom line, or a tinted field with a bottom line.</summary>
public enum InputStyle { Box, Underline, Filled }

public enum CheckShape { Rectangle, Rounded }

public enum GridLineStyle { Both, Horizontal, Vertical, None }

/// <summary>How selected rows and items are marked: a square fill, a rounded fill, or a square fill with an accent bar.</summary>
public enum SelectionShape { Rectangle, Rounded, Bar }

public enum TabShape { Rectangle, Rounded, Underline, Pill }

public enum ScrollbarShape { Square, Rounded, Thin }

public enum ProgressShape { Square, Rounded, Pill }

public enum ButtonTextCase { Normal, Upper }

/// <summary>
/// The shape and surface style of a theme, read from its style tokens. Colors and radii come from the palette tokens;
/// this adds what a palette cannot say: round or square buttons, gradients, underlined inputs, grid lines and selection marks.
/// A theme without style tokens gets the defaults, which match how controls painted before style tokens existed.
/// </summary>
public sealed class ThemeStyle
{
    public static ThemeStyle Default { get; } = new();

    public ButtonShape ButtonShape { get; init; } = ButtonShape.Rounded;
    public SurfaceFill ButtonFill { get; init; } = SurfaceFill.Flat;
    public float ButtonBorderWidth { get; init; } = 1f;
    public bool ButtonElevation { get; init; }
    public ButtonTextCase ButtonTextCase { get; init; } = ButtonTextCase.Normal;
    public InputStyle Input { get; init; } = InputStyle.Box;
    public CheckShape Check { get; init; } = CheckShape.Rounded;
    public SurfaceFill HeaderFill { get; init; } = SurfaceFill.Flat;
    public bool HeaderSeparators { get; init; } = true;
    public GridLineStyle GridLines { get; init; } = GridLineStyle.Both;
    public SelectionShape Selection { get; init; } = SelectionShape.Bar;
    public TabShape Tabs { get; init; } = TabShape.Underline;
    public ScrollbarShape Scrollbar { get; init; } = ScrollbarShape.Rounded;
    public ProgressShape Progress { get; init; } = ProgressShape.Pill;

    /// <summary>0..1: how far a gradient or gloss moves away from the base color.</summary>
    public double GradientStrength { get; init; } = 0.14;

    public bool IsGradient(SurfaceFill fill) => fill != SurfaceFill.Flat;

    public static ThemeStyle FromTheme(ITheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var d = Default;
        return new ThemeStyle
        {
            ButtonShape = Read(theme, DesignTokens.ButtonShape, d.ButtonShape),
            ButtonFill = Read(theme, DesignTokens.ButtonFill, d.ButtonFill),
            ButtonBorderWidth = (float)Math.Clamp(Number(theme, DesignTokens.ButtonBorderWidth, d.ButtonBorderWidth), 0, 4),
            ButtonElevation = string.Equals(theme.GetToken(DesignTokens.ButtonElevation), "raised", StringComparison.OrdinalIgnoreCase),
            ButtonTextCase = Read(theme, DesignTokens.ButtonTextCase, d.ButtonTextCase),
            Input = Read(theme, DesignTokens.InputStyle, d.Input),
            Check = Read(theme, DesignTokens.CheckShape, d.Check),
            HeaderFill = Read(theme, DesignTokens.HeaderFill, d.HeaderFill),
            HeaderSeparators = !string.Equals(theme.GetToken(DesignTokens.HeaderSeparator), "none", StringComparison.OrdinalIgnoreCase),
            GridLines = Read(theme, DesignTokens.GridLines, d.GridLines),
            Selection = Read(theme, DesignTokens.SelectionShape, d.Selection),
            Tabs = Read(theme, DesignTokens.TabShape, d.Tabs),
            Scrollbar = Read(theme, DesignTokens.ScrollbarShape, d.Scrollbar),
            Progress = Read(theme, DesignTokens.ProgressShape, d.Progress),
            GradientStrength = Math.Clamp(Number(theme, DesignTokens.GradientStrength, d.GradientStrength), 0, 1)
        };
    }

    private static T Read<T>(ITheme theme, string token, T fallback) where T : struct, Enum
    {
        var value = theme.GetToken(token).Trim();
        return value.Length > 0 && Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(typeof(T), parsed) ? parsed : fallback;
    }

    private static double Number(ITheme theme, string token, double fallback)
    {
        var value = theme.GetToken(token).Trim();
        if (value.EndsWith("px", StringComparison.OrdinalIgnoreCase)) value = value.Substring(0, value.Length - 2);
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : fallback;
    }
}
