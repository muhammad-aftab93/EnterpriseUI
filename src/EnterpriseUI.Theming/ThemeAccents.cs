using System.Globalization;
using EnterpriseUI.Abstractions.Theming;

namespace EnterpriseUI.Theming;

/// <summary>Control sizing preset; scales height, padding and base font of a family while keeping its character.</summary>
public enum ThemeDensity
{
    Compact,
    Comfortable,
    Spacious
}

/// <summary>A named accent with a variant tuned for light and one for dark surfaces.</summary>
public sealed record AccentSwatch(string Name, string Light, string Dark)
{
    public string For(ColorScheme scheme) => scheme == ColorScheme.Dark ? Dark : Light;
}

/// <summary>
/// Accent swatches and accent derivation. An accent replaces the primary color family (primary, hover, active, text)
/// of any theme and is adjusted until it reaches 3.6:1 against the surface, so every control stays visible.
/// </summary>
public static class ThemeAccents
{
    public static IReadOnlyList<AccentSwatch> Swatches { get; } = new[]
    {
        new AccentSwatch("Blue", "#0078d4", "#60cdff"),
        new AccentSwatch("Indigo", "#3f51b5", "#9fa8da"),
        new AccentSwatch("Violet", "#6d28d9", "#a78bfa"),
        new AccentSwatch("Pink", "#be185d", "#f472b6"),
        new AccentSwatch("Red", "#b91c1c", "#f87171"),
        new AccentSwatch("Orange", "#c2410c", "#fb923c"),
        new AccentSwatch("Amber", "#b45309", "#fbbf24"),
        new AccentSwatch("Green", "#107c10", "#6ccb5f"),
        new AccentSwatch("Teal", "#0f766e", "#2dd4bf"),
        new AccentSwatch("Graphite", "#475569", "#94a3b8")
    };

    public static AccentSwatch? Find(string name) =>
        Swatches.FirstOrDefault(swatch => string.Equals(swatch.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Resolves a swatch name or a #rgb / #rrggbb value to a color for <paramref name="scheme"/>.</summary>
    public static string Resolve(string swatchOrHex, ColorScheme scheme)
    {
        ArgumentNullException.ThrowIfNull(swatchOrHex);
        var swatch = Find(swatchOrHex.Trim());
        if (swatch != null) return swatch.For(scheme);
        if (TryParse(swatchOrHex, out var r, out var g, out var b)) return Format(r, g, b);
        throw new ArgumentException($"'{swatchOrHex}' is neither an accent swatch nor a #rrggbb color.", nameof(swatchOrHex));
    }

    /// <summary>Tokens (primary, primary-hover, primary-active, primary-text) for an accent on the given surface.</summary>
    public static IReadOnlyDictionary<string, string> Derive(string swatchOrHex, ColorScheme scheme, string surface)
    {
        var accent = Resolve(swatchOrHex, scheme);
        var dark = scheme == ColorScheme.Dark;
        var target = dark ? "#ffffff" : "#000000";

        // Keep the accent visible on the surface and on tinted headers (WCAG 1.4.11 asks for 3:1; the margin covers the header tint).
        for (var step = 0; step < 24 && Contrast(accent, surface) < 3.6; step++) accent = Blend(accent, target, 0.06);

        var hover = dark ? Blend(accent, "#ffffff", 0.16) : Blend(accent, "#000000", 0.14);
        var active = dark ? Blend(accent, "#000000", 0.12) : Blend(accent, "#000000", 0.28);
        return new Dictionary<string, string>
        {
            [DesignTokens.Primary] = accent,
            [DesignTokens.PrimaryHover] = hover,
            [DesignTokens.PrimaryActive] = active,
            [DesignTokens.PrimaryText] = Contrast("#000000", accent) >= Contrast("#ffffff", accent) ? "#000000" : "#ffffff"
        };
    }

    /// <summary>Returns <paramref name="theme"/> with the accent applied; high contrast themes keep their system-style colors.</summary>
    public static Theme Apply(ITheme theme, string swatchOrHex)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var tokens = theme.DesignTokens.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        if (theme.Type != ThemeType.HighContrast && theme.Scheme != ColorScheme.HighContrast)
        {
            var surface = TryParse(theme.GetToken(DesignTokens.Surface), out var r, out var g, out var b) ? Format(r, g, b) : theme.Scheme == ColorScheme.Dark ? "#202020" : "#ffffff";
            foreach (var pair in Derive(swatchOrHex, theme.Scheme, surface)) tokens[pair.Key] = pair.Value;
        }
        return new Theme(theme.Name, theme.Type, theme.Scheme, tokens);
    }

    /// <summary>Returns <paramref name="theme"/> with height, padding and base font scaled for the density.</summary>
    public static Theme Apply(ITheme theme, ThemeDensity density)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var tokens = theme.DesignTokens.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        if (density != ThemeDensity.Comfortable)
        {
            var compact = density == ThemeDensity.Compact;
            Scale(tokens, DesignTokens.ControlHeight, compact ? 0.85 : 1.2);
            Scale(tokens, DesignTokens.ControlPaddingX, compact ? 0.75 : 1.25);
            Scale(tokens, DesignTokens.ControlPaddingY, compact ? 0.67 : 1.33);
            if (theme.Scheme != ColorScheme.HighContrast) Scale(tokens, DesignTokens.FontSizeBase, compact ? 0.93 : 1.07);
        }
        tokens[DesignTokens.Density] = density.ToString().ToLowerInvariant();
        return new Theme(theme.Name, theme.Type, theme.Scheme, tokens);
    }

    internal static void Scale(IDictionary<string, string> tokens, string key, double factor)
    {
        if (!tokens.TryGetValue(key, out var value) || !value.EndsWith("px", StringComparison.OrdinalIgnoreCase)) return;
        if (!double.TryParse(value.Substring(0, value.Length - 2), NumberStyles.Float, CultureInfo.InvariantCulture, out var pixels)) return;
        tokens[key] = Math.Max(1, (int)Math.Round(pixels * factor)).ToString(CultureInfo.InvariantCulture) + "px";
    }

    internal static bool TryParse(string? value, out int r, out int g, out int b)
    {
        r = g = b = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var digits = value!.Trim();
        if (!digits.StartsWith("#", StringComparison.Ordinal)) return false;
        digits = digits.Substring(1);
        if (digits.Length == 3) digits = new string(new[] { digits[0], digits[0], digits[1], digits[1], digits[2], digits[2] });
        if (digits.Length != 6) return false;
        return int.TryParse(digits.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
            && int.TryParse(digits.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)
            && int.TryParse(digits.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
    }

    private static string Format(int r, int g, int b) => $"#{r:x2}{g:x2}{b:x2}";

    private static string Blend(string from, string to, double amount)
    {
        TryParse(from, out var r1, out var g1, out var b1);
        TryParse(to, out var r2, out var g2, out var b2);
        return Format((int)Math.Round(r1 + (r2 - r1) * amount), (int)Math.Round(g1 + (g2 - g1) * amount), (int)Math.Round(b1 + (b2 - b1) * amount));
    }

    private static double Luminance(string hex)
    {
        TryParse(hex, out var r, out var g, out var b);
        static double Channel(int value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(r) + 0.7152 * Channel(g) + 0.0722 * Channel(b);
    }

    private static double Contrast(string a, string b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
}
