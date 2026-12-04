namespace EnterpriseUI.Theming;

/// <summary>
/// Universal standard design token keys used across the EnterpriseUI component ecosystem.
/// </summary>
public static class DesignTokens
{
    // Color Palette
    public const string Primary = "primary";
    public const string PrimaryHover = "primary-hover";
    public const string PrimaryActive = "primary-active";
    public const string PrimaryText = "primary-text";

    public const string Secondary = "secondary";
    public const string SecondaryHover = "secondary-hover";
    public const string SecondaryText = "secondary-text";

    public const string Success = "success";
    public const string Warning = "warning";
    public const string Danger = "danger";
    public const string Info = "info";

    /// <summary>Second brand color for charts, badges and highlights; optional.</summary>
    public const string AccentSecondary = "accent-secondary";

    // Surface & Background
    public const string Background = "background";
    public const string Surface = "surface";
    public const string SurfaceAlt = "surface-alt";
    public const string BorderColor = "border-color";
    public const string BorderColorHover = "border-color-hover";

    // Optional state colors; when absent, controls derive them from primary and surface.
    public const string HeaderBack = "header-back";
    public const string HoverBack = "hover-back";
    public const string SelectionBack = "selection-back";
    public const string FocusRing = "focus-ring";

    // Typography
    public const string FontFamily = "font-family";
    public const string FontSizeBase = "font-size-base";
    public const string FontSizeSm = "font-size-sm";
    public const string FontSizeLg = "font-size-lg";
    public const string TextColor = "text-color";
    public const string TextMuted = "text-muted";

    // Layout & Metrics
    public const string BorderRadius = "border-radius";
    public const string BorderRadiusSm = "border-radius-sm";
    public const string BorderRadiusLg = "border-radius-lg";
    public const string ControlHeight = "control-height";
    public const string ControlPaddingX = "control-padding-x";
    public const string ControlPaddingY = "control-padding-y";
    public const string Density = "density";

    // Elevation & Shadows
    public const string ShadowSm = "shadow-sm";
    public const string ShadowMd = "shadow-md";
    public const string ShadowLg = "shadow-lg";

    // Animation
    public const string TransitionDuration = "transition-duration";
    public const string TransitionTiming = "transition-timing";
}

