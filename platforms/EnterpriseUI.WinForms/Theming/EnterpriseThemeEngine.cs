using System.Drawing;
using System.Globalization;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Grids;
using EnterpriseUI.Theming;

namespace EnterpriseUI.WinForms;

/// <summary>
/// Bridge that translates EnterpriseUI design tokens into WinForms Graphics, Fonts, and Colors.
/// </summary>
public static class EnterpriseThemeEngine
{
    /// <summary>Reads a color token: #rgb, #rrggbb, #rrggbbaa, rgb() and rgba(); translucent values are composited over the theme surface.</summary>
    public static Color GetColor(ITheme theme, string tokenName, Color fallback)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var value = theme.GetToken(tokenName);
        if (string.IsNullOrWhiteSpace(value)) return fallback;

        var surface = GridPalette.TryParse(theme.GetToken(DesignTokens.Surface), "#FFFFFF", out var surfaceHex) ? surfaceHex : "#FFFFFF";
        return GridPalette.TryParse(value, surface, out var hex) ? ColorTranslator.FromHtml(hex) : fallback;
    }

    /// <summary>Reads a length token such as <c>6px</c> as whole pixels.</summary>
    public static int GetPixels(ITheme theme, string tokenName, int fallback)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var value = theme.GetToken(tokenName).Trim();
        if (value.EndsWith("px", StringComparison.OrdinalIgnoreCase)) value = value.Substring(0, value.Length - 2);
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var pixels) ? (int)Math.Round(pixels) : fallback;
    }

    /// <summary>The theme's <c>control-height</c> in pixels, for sizing rows and inputs to the active density.</summary>
    public static int GetControlHeight(ITheme theme, int fallback = 32) => Math.Max(16, GetPixels(theme, DesignTokens.ControlHeight, fallback));

    public static void ApplyToControl(Control control, ITheme theme)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(theme);

        var bg = GetColor(theme, DesignTokens.Background, SystemColors.Control);
        var fg = GetColor(theme, DesignTokens.TextColor, SystemColors.ControlText);

        control.BackColor = bg;
        control.ForeColor = fg;

        foreach (Control child in control.Controls)
        {
            ApplyToControl(child, theme);
        }
    }
}

