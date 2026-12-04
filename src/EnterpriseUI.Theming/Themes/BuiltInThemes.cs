using EnterpriseUI.Abstractions.Theming;

namespace EnterpriseUI.Theming.Themes;

/// <summary>
/// Built-in theme families: Fluent, Material, Ribbon, Horizon, Glacier and Slate (each with light and dark variants) and HighContrast.
/// Palettes and metrics are defined as design tokens; see docs/Themes/ThemeFamilies.md for the mapping strategy and limits.
/// </summary>
public static class BuiltInThemes
{
    public static Theme CreateFluent(ColorScheme scheme = ColorScheme.Light)
    {
        var isDark = scheme == ColorScheme.Dark;
        var tokens = new Dictionary<string, string>
        {
            [DesignTokens.Primary] = isDark ? "#60cdff" : "#0078d4",
            [DesignTokens.PrimaryHover] = isDark ? "#78d4ff" : "#106ebe",
            [DesignTokens.PrimaryActive] = isDark ? "#4bbef7" : "#005a9e",
            [DesignTokens.PrimaryText] = isDark ? "#000000" : "#ffffff",

            [DesignTokens.Secondary] = isDark ? "#323232" : "#edebe9",
            [DesignTokens.SecondaryHover] = isDark ? "#3c3c3c" : "#e1dfdd",
            [DesignTokens.SecondaryText] = isDark ? "#ffffff" : "#201f1e",

            [DesignTokens.Success] = "#107c10",
            [DesignTokens.Warning] = "#ffb900",
            [DesignTokens.Danger] = "#d13438",
            [DesignTokens.Info] = "#0078d4",

            [DesignTokens.Background] = isDark ? "#202020" : "#f3f3f3",
            [DesignTokens.Surface] = isDark ? "#2c2c2c" : "#ffffff",
            [DesignTokens.SurfaceAlt] = isDark ? "#383838" : "#faf9f8",
            [DesignTokens.BorderColor] = isDark ? "rgba(255, 255, 255, 0.08)" : "rgba(0, 0, 0, 0.08)",
            [DesignTokens.BorderColorHover] = isDark ? "rgba(255, 255, 255, 0.18)" : "rgba(0, 0, 0, 0.18)",

            [DesignTokens.FontFamily] = "'Segoe UI Variable', 'Segoe UI', -apple-system, BlinkMacSystemFont, Roboto, sans-serif",
            [DesignTokens.FontSizeBase] = "14px",
            [DesignTokens.FontSizeSm] = "12px",
            [DesignTokens.FontSizeLg] = "16px",
            [DesignTokens.TextColor] = isDark ? "#ffffff" : "#242424",
            [DesignTokens.TextMuted] = isDark ? "#a19f9d" : "#605e5c",

            [DesignTokens.BorderRadius] = "4px",
            [DesignTokens.BorderRadiusSm] = "2px",
            [DesignTokens.BorderRadiusLg] = "8px",
            [DesignTokens.ControlHeight] = "32px",
            [DesignTokens.ControlPaddingX] = "12px",
            [DesignTokens.ControlPaddingY] = "6px",

            [DesignTokens.ShadowSm] = "0 1px 2px rgba(0,0,0,0.12)",
            [DesignTokens.ShadowMd] = "0 4px 8px rgba(0,0,0,0.14)",
            [DesignTokens.ShadowLg] = "0 8px 16px rgba(0,0,0,0.16)",
            [DesignTokens.TransitionDuration] = "150ms",
            [DesignTokens.TransitionTiming] = "cubic-bezier(0.1, 0.9, 0.2, 1.0)"
        };

        return new Theme(isDark ? "Fluent-Dark" : "Fluent-Light", ThemeType.Fluent, scheme, tokens);
    }

    /// <summary>Indigo, flat, elevation-based family with generous control padding.</summary>
    public static Theme CreateMaterial(ColorScheme scheme = ColorScheme.Light)
    {
        var isDark = scheme == ColorScheme.Dark;
        var tokens = new Dictionary<string, string>
        {
            [DesignTokens.Primary] = isDark ? "#9fa8da" : "#3f51b5",
            [DesignTokens.PrimaryHover] = isDark ? "#b3bbe3" : "#303f9f",
            [DesignTokens.PrimaryActive] = isDark ? "#8c97d2" : "#283593",
            [DesignTokens.PrimaryText] = isDark ? "#1a237e" : "#ffffff",

            [DesignTokens.Secondary] = isDark ? "#4a4a4a" : "#eeeeee",
            [DesignTokens.SecondaryHover] = isDark ? "#555555" : "#e0e0e0",
            [DesignTokens.SecondaryText] = isDark ? "#ffffff" : "#212121",

            [DesignTokens.Success] = "#4caf50",
            [DesignTokens.Warning] = "#ff9800",
            [DesignTokens.Danger] = "#f44336",
            [DesignTokens.Info] = "#2196f3",

            [DesignTokens.Background] = isDark ? "#303030" : "#fafafa",
            [DesignTokens.Surface] = isDark ? "#424242" : "#ffffff",
            [DesignTokens.SurfaceAlt] = isDark ? "#4a4a4a" : "#f5f5f5",
            [DesignTokens.BorderColor] = isDark ? "#616161" : "#e0e0e0",
            [DesignTokens.BorderColorHover] = isDark ? "#9e9e9e" : "#9e9e9e",

            [DesignTokens.FontFamily] = "'Roboto', 'Segoe UI', -apple-system, sans-serif",
            [DesignTokens.FontSizeBase] = "14px",
            [DesignTokens.FontSizeSm] = "12px",
            [DesignTokens.FontSizeLg] = "16px",
            [DesignTokens.TextColor] = isDark ? "#ffffff" : "#212121",
            [DesignTokens.TextMuted] = isDark ? "#bdbdbd" : "#757575",

            [DesignTokens.BorderRadius] = "4px",
            [DesignTokens.BorderRadiusSm] = "2px",
            [DesignTokens.BorderRadiusLg] = "8px",
            [DesignTokens.ControlHeight] = "36px",
            [DesignTokens.ControlPaddingX] = "16px",
            [DesignTokens.ControlPaddingY] = "8px",

            [DesignTokens.ShadowSm] = "0 1px 3px rgba(0,0,0,0.2), 0 1px 1px rgba(0,0,0,0.14)",
            [DesignTokens.ShadowMd] = "0 3px 5px -1px rgba(0,0,0,0.2), 0 6px 10px rgba(0,0,0,0.14)",
            [DesignTokens.ShadowLg] = "0 8px 10px -5px rgba(0,0,0,0.2), 0 16px 24px 2px rgba(0,0,0,0.14)",
            [DesignTokens.TransitionDuration] = "250ms",
            [DesignTokens.TransitionTiming] = "cubic-bezier(0.4, 0, 0.2, 1)"
        };

        return new Theme(isDark ? "Material-Dark" : "Material-Light", ThemeType.Material, scheme, tokens);
    }

    /// <summary>Desktop-productivity family: square corners, compact controls, deep-blue accent on a grey canvas.</summary>
    public static Theme CreateRibbon(ColorScheme scheme = ColorScheme.Light)
    {
        var isDark = scheme == ColorScheme.Dark;
        var tokens = new Dictionary<string, string>
        {
            [DesignTokens.Primary] = isDark ? "#5b9bd5" : "#2b579a",
            [DesignTokens.PrimaryHover] = isDark ? "#78aee0" : "#3e6db5",
            [DesignTokens.PrimaryActive] = isDark ? "#3f7fc0" : "#1e3e6f",
            [DesignTokens.PrimaryText] = isDark ? "#0b0b0b" : "#ffffff",

            [DesignTokens.Secondary] = isDark ? "#444444" : "#e6e6e6",
            [DesignTokens.SecondaryHover] = isDark ? "#505050" : "#d4d4d4",
            [DesignTokens.SecondaryText] = isDark ? "#f0f0f0" : "#444444",

            [DesignTokens.Success] = "#217346",
            [DesignTokens.Warning] = "#d83b01",
            [DesignTokens.Danger] = "#a4262c",
            [DesignTokens.Info] = "#2b579a",

            [DesignTokens.Background] = isDark ? "#2d2d2d" : "#e6e6e6",
            [DesignTokens.Surface] = isDark ? "#383838" : "#ffffff",
            [DesignTokens.SurfaceAlt] = isDark ? "#444444" : "#f3f3f3",
            [DesignTokens.BorderColor] = isDark ? "#5a5a5a" : "#c6c6c6",
            [DesignTokens.BorderColorHover] = isDark ? "#8a8a8a" : "#ababab",

            [DesignTokens.FontFamily] = "'Segoe UI', Tahoma, Geneva, Verdana, sans-serif",
            [DesignTokens.FontSizeBase] = "12px",
            [DesignTokens.FontSizeSm] = "11px",
            [DesignTokens.FontSizeLg] = "14px",
            [DesignTokens.TextColor] = isDark ? "#f0f0f0" : "#444444",
            [DesignTokens.TextMuted] = isDark ? "#b0b0b0" : "#666666",

            [DesignTokens.BorderRadius] = "0px",
            [DesignTokens.BorderRadiusSm] = "0px",
            [DesignTokens.BorderRadiusLg] = "2px",
            [DesignTokens.ControlHeight] = "24px",
            [DesignTokens.ControlPaddingX] = "8px",
            [DesignTokens.ControlPaddingY] = "3px",

            [DesignTokens.ShadowSm] = "0 1px 2px rgba(0,0,0,0.18)",
            [DesignTokens.ShadowMd] = "0 2px 6px rgba(0,0,0,0.22)",
            [DesignTokens.ShadowLg] = "0 4px 12px rgba(0,0,0,0.26)",
            [DesignTokens.TransitionDuration] = "100ms",
            [DesignTokens.TransitionTiming] = "ease"
        };

        return new Theme(isDark ? "Ribbon-Dark" : "Ribbon-Light", ThemeType.Ribbon, scheme, tokens);
    }

    /// <summary>Flat, soft blue-grey family with light borders and small corner radius.</summary>
    public static Theme CreateHorizon(ColorScheme scheme = ColorScheme.Light)
    {
        var isDark = scheme == ColorScheme.Dark;
        var tokens = new Dictionary<string, string>
        {
            [DesignTokens.Primary] = isDark ? "#4aa3f0" : "#1e88e5",
            [DesignTokens.PrimaryHover] = isDark ? "#6bb5f3" : "#1976d2",
            [DesignTokens.PrimaryActive] = isDark ? "#2f8fe0" : "#1565c0",
            [DesignTokens.PrimaryText] = isDark ? "#08141f" : "#ffffff",

            [DesignTokens.Secondary] = isDark ? "#2f3a46" : "#eef2f6",
            [DesignTokens.SecondaryHover] = isDark ? "#3a4755" : "#e1e8ef",
            [DesignTokens.SecondaryText] = isDark ? "#e6edf3" : "#2c3e50",

            [DesignTokens.Success] = "#2e9e5b",
            [DesignTokens.Warning] = "#f0a30a",
            [DesignTokens.Danger] = "#d9534f",
            [DesignTokens.Info] = "#2fa4e7",

            [DesignTokens.Background] = isDark ? "#1f262d" : "#f4f6f8",
            [DesignTokens.Surface] = isDark ? "#27303a" : "#ffffff",
            [DesignTokens.SurfaceAlt] = isDark ? "#2f3a46" : "#f7f9fb",
            [DesignTokens.BorderColor] = isDark ? "#3d4a58" : "#d5dde5",
            [DesignTokens.BorderColorHover] = isDark ? "#566679" : "#aab6c3",

            [DesignTokens.FontFamily] = "'Segoe UI', Tahoma, Geneva, Verdana, sans-serif",
            [DesignTokens.FontSizeBase] = "12px",
            [DesignTokens.FontSizeSm] = "11px",
            [DesignTokens.FontSizeLg] = "14px",
            [DesignTokens.TextColor] = isDark ? "#e6edf3" : "#2c3e50",
            [DesignTokens.TextMuted] = isDark ? "#9aa7b4" : "#5f6e7d",

            [DesignTokens.BorderRadius] = "3px",
            [DesignTokens.BorderRadiusSm] = "2px",
            [DesignTokens.BorderRadiusLg] = "6px",
            [DesignTokens.ControlHeight] = "28px",
            [DesignTokens.ControlPaddingX] = "10px",
            [DesignTokens.ControlPaddingY] = "4px",

            [DesignTokens.ShadowSm] = "0 1px 2px rgba(44,62,80,0.10)",
            [DesignTokens.ShadowMd] = "0 3px 8px rgba(44,62,80,0.14)",
            [DesignTokens.ShadowLg] = "0 8px 20px rgba(44,62,80,0.18)",
            [DesignTokens.TransitionDuration] = "120ms",
            [DesignTokens.TransitionTiming] = "ease-out"
        };

        return new Theme(isDark ? "Horizon-Dark" : "Horizon-Light", ThemeType.Horizon, scheme, tokens);
    }

    /// <summary>Light-blue family with defined borders, slightly rounded corners and blue-tinted elevation.</summary>
    public static Theme CreateGlacier(ColorScheme scheme = ColorScheme.Light)
    {
        var isDark = scheme == ColorScheme.Dark;
        var tokens = new Dictionary<string, string>
        {
            [DesignTokens.Primary] = isDark ? "#5fa0e6" : "#2f6db5",
            [DesignTokens.PrimaryHover] = isDark ? "#7db4ee" : "#3d7dc8",
            [DesignTokens.PrimaryActive] = isDark ? "#4a8ad0" : "#245a9a",
            [DesignTokens.PrimaryText] = isDark ? "#0a1726" : "#ffffff",

            [DesignTokens.Secondary] = isDark ? "#243447" : "#dfe9f5",
            [DesignTokens.SecondaryHover] = isDark ? "#2d4157" : "#cfdff0",
            [DesignTokens.SecondaryText] = isDark ? "#e3ecf7" : "#1d3557",

            [DesignTokens.Success] = "#2e8b57",
            [DesignTokens.Warning] = "#e09b00",
            [DesignTokens.Danger] = "#c9372c",
            [DesignTokens.Info] = "#2f6db5",

            [DesignTokens.Background] = isDark ? "#16202c" : "#e9f0f8",
            [DesignTokens.Surface] = isDark ? "#1d2a3a" : "#ffffff",
            [DesignTokens.SurfaceAlt] = isDark ? "#243447" : "#f2f7fc",
            [DesignTokens.BorderColor] = isDark ? "#3b5573" : "#9db7d5",
            [DesignTokens.BorderColorHover] = isDark ? "#5f82aa" : "#6f95c3",

            [DesignTokens.FontFamily] = "'Segoe UI', Tahoma, Geneva, Verdana, sans-serif",
            [DesignTokens.FontSizeBase] = "12px",
            [DesignTokens.FontSizeSm] = "11px",
            [DesignTokens.FontSizeLg] = "14px",
            [DesignTokens.TextColor] = isDark ? "#e3ecf7" : "#1f2d3d",
            [DesignTokens.TextMuted] = isDark ? "#98aac2" : "#53677f",

            [DesignTokens.BorderRadius] = "4px",
            [DesignTokens.BorderRadiusSm] = "2px",
            [DesignTokens.BorderRadiusLg] = "6px",
            [DesignTokens.ControlHeight] = "26px",
            [DesignTokens.ControlPaddingX] = "8px",
            [DesignTokens.ControlPaddingY] = "4px",

            [DesignTokens.ShadowSm] = "0 1px 2px rgba(31,69,120,0.18)",
            [DesignTokens.ShadowMd] = "0 3px 7px rgba(31,69,120,0.22)",
            [DesignTokens.ShadowLg] = "0 7px 16px rgba(31,69,120,0.26)",
            [DesignTokens.TransitionDuration] = "150ms",
            [DesignTokens.TransitionTiming] = "ease-in-out"
        };

        return new Theme(isDark ? "Glacier-Dark" : "Glacier-Light", ThemeType.Glacier, scheme, tokens);
    }

    /// <summary>Neutral graphite family with a teal accent and a violet second accent, tinted header and selection, medium radius.</summary>
    public static Theme CreateSlate(ColorScheme scheme = ColorScheme.Light)
    {
        var isDark = scheme == ColorScheme.Dark;
        var tokens = new Dictionary<string, string>
        {
            [DesignTokens.Primary] = isDark ? "#2dd4bf" : "#0f766e",
            [DesignTokens.PrimaryHover] = isDark ? "#5eead4" : "#115e59",
            [DesignTokens.PrimaryActive] = isDark ? "#14b8a6" : "#134e4a",
            [DesignTokens.PrimaryText] = isDark ? "#042f2e" : "#ffffff",
            [DesignTokens.AccentSecondary] = isDark ? "#a78bfa" : "#6d28d9",

            [DesignTokens.Secondary] = isDark ? "#334155" : "#e2e8f0",
            [DesignTokens.SecondaryHover] = isDark ? "#475569" : "#cbd5e1",
            [DesignTokens.SecondaryText] = isDark ? "#f1f5f9" : "#0f172a",

            [DesignTokens.Success] = isDark ? "#4ade80" : "#15803d",
            [DesignTokens.Warning] = isDark ? "#fbbf24" : "#d97706",
            [DesignTokens.Danger] = isDark ? "#f87171" : "#dc2626",
            [DesignTokens.Info] = isDark ? "#38bdf8" : "#0369a1",

            [DesignTokens.Background] = isDark ? "#0b1120" : "#f1f5f9",
            [DesignTokens.Surface] = isDark ? "#111827" : "#ffffff",
            [DesignTokens.SurfaceAlt] = isDark ? "#182234" : "#f8fafc",
            [DesignTokens.HeaderBack] = isDark ? "#1e293b" : "#eaf0f6",
            [DesignTokens.BorderColor] = isDark ? "#334155" : "#cbd5e1",
            [DesignTokens.BorderColorHover] = isDark ? "#64748b" : "#94a3b8",

            [DesignTokens.FontFamily] = "'Segoe UI Variable', 'Segoe UI', Inter, -apple-system, sans-serif",
            [DesignTokens.FontSizeBase] = "13px",
            [DesignTokens.FontSizeSm] = "12px",
            [DesignTokens.FontSizeLg] = "15px",
            [DesignTokens.TextColor] = isDark ? "#e2e8f0" : "#0f172a",
            [DesignTokens.TextMuted] = isDark ? "#94a3b8" : "#475569",

            [DesignTokens.BorderRadius] = "6px",
            [DesignTokens.BorderRadiusSm] = "4px",
            [DesignTokens.BorderRadiusLg] = "10px",
            [DesignTokens.ControlHeight] = "30px",
            [DesignTokens.ControlPaddingX] = "12px",
            [DesignTokens.ControlPaddingY] = "5px",

            [DesignTokens.ShadowSm] = isDark ? "0 1px 2px rgba(0,0,0,0.40)" : "0 1px 2px rgba(15,23,42,0.08)",
            [DesignTokens.ShadowMd] = isDark ? "0 4px 10px rgba(0,0,0,0.45)" : "0 4px 10px rgba(15,23,42,0.10)",
            [DesignTokens.ShadowLg] = isDark ? "0 10px 24px rgba(0,0,0,0.50)" : "0 10px 24px rgba(15,23,42,0.14)",
            [DesignTokens.TransitionDuration] = "140ms",
            [DesignTokens.TransitionTiming] = "cubic-bezier(0.2, 0, 0, 1)"
        };

        return new Theme(isDark ? "Slate-Dark" : "Slate-Light", ThemeType.Slate, scheme, tokens);
    }

    public static Theme CreateHighContrast(bool isDark = true)
    {
        var scheme = ColorScheme.HighContrast;
        var tokens = new Dictionary<string, string>
        {
            [DesignTokens.Primary] = isDark ? "#ffff00" : "#0000ff", // Yellow on Black or Blue on White
            [DesignTokens.PrimaryHover] = isDark ? "#00ffff" : "#000080",
            [DesignTokens.PrimaryActive] = isDark ? "#00ff00" : "#0000aa",
            [DesignTokens.PrimaryText] = isDark ? "#000000" : "#ffffff",

            [DesignTokens.Secondary] = isDark ? "#000000" : "#ffffff",
            [DesignTokens.SecondaryHover] = isDark ? "#1a1a1a" : "#f0f0f0",
            [DesignTokens.SecondaryText] = isDark ? "#ffffff" : "#000000",

            [DesignTokens.Success] = "#00ff00",
            [DesignTokens.Warning] = "#ffff00",
            [DesignTokens.Danger] = "#ff0000",
            [DesignTokens.Info] = "#00ffff",

            [DesignTokens.Background] = isDark ? "#000000" : "#ffffff",
            [DesignTokens.Surface] = isDark ? "#000000" : "#ffffff",
            [DesignTokens.SurfaceAlt] = isDark ? "#121212" : "#f5f5f5",
            [DesignTokens.BorderColor] = isDark ? "#ffffff" : "#000000",
            [DesignTokens.BorderColorHover] = isDark ? "#ffff00" : "#0000ff",

            [DesignTokens.FontFamily] = "'Segoe UI', Consolas, sans-serif",
            [DesignTokens.FontSizeBase] = "15px",
            [DesignTokens.FontSizeSm] = "13px",
            [DesignTokens.FontSizeLg] = "18px",
            [DesignTokens.TextColor] = isDark ? "#ffffff" : "#000000",
            [DesignTokens.TextMuted] = isDark ? "#00ffff" : "#0000aa",

            [DesignTokens.BorderRadius] = "0px",
            [DesignTokens.BorderRadiusSm] = "0px",
            [DesignTokens.BorderRadiusLg] = "0px",
            [DesignTokens.ControlHeight] = "36px",
            [DesignTokens.ControlPaddingX] = "12px",
            [DesignTokens.ControlPaddingY] = "6px",

            [DesignTokens.ShadowSm] = "none",
            [DesignTokens.ShadowMd] = "none",
            [DesignTokens.ShadowLg] = "none",
            [DesignTokens.TransitionDuration] = "0ms",
            [DesignTokens.TransitionTiming] = "step-start"
        };

        return new Theme(isDark ? "HighContrast-Black" : "HighContrast-White", ThemeType.HighContrast, scheme, tokens);
    }

    public static Theme CreateDefault(ColorScheme scheme = ColorScheme.Light)
    {
        return CreateFluent(scheme);
    }
}
