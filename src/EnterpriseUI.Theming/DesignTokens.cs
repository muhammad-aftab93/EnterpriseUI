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

    // Shape and rendering style (see ThemeStyle). All optional; a theme without them paints as before.
    /// <summary>rectangle | rounded | pill</summary>
    public const string ButtonShape = "button-shape";
    /// <summary>flat | gradient | glossy</summary>
    public const string ButtonFill = "button-fill";
    /// <summary>Border width of buttons in px.</summary>
    public const string ButtonBorderWidth = "button-border-width";
    /// <summary>none | raised</summary>
    public const string ButtonElevation = "button-elevation";
    /// <summary>normal | upper</summary>
    public const string ButtonTextCase = "button-text-case";
    /// <summary>box | underline | filled</summary>
    public const string InputStyle = "input-style";
    /// <summary>rectangle | rounded; shape of check boxes</summary>
    public const string CheckShape = "check-shape";
    /// <summary>flat | gradient | glossy; fill of grid, list and tab headers</summary>
    public const string HeaderFill = "header-fill";
    /// <summary>none | line; separators between header cells</summary>
    public const string HeaderSeparator = "header-separator";
    /// <summary>both | horizontal | vertical | none</summary>
    public const string GridLines = "grid-lines";
    /// <summary>rectangle | rounded | bar</summary>
    public const string SelectionShape = "selection-shape";
    /// <summary>rectangle | rounded | underline | pill</summary>
    public const string TabShape = "tab-shape";
    /// <summary>square | rounded | thin</summary>
    public const string ScrollbarShape = "scrollbar-shape";
    /// <summary>square | rounded | pill</summary>
    public const string ProgressShape = "progress-shape";
    /// <summary>0..1; how far a gradient or gloss moves away from the base color.</summary>
    public const string GradientStrength = "gradient-strength";
}

