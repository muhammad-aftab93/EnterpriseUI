# EnterpriseUI Theming System & Design Tokens Guide

Theming in EnterpriseUI is built around **Design Tokens**, token inheritance, and universal cross-platform translation. A single theme definition drives styling across Web (CSS Variables), Windows Forms (GDI+ brushes & pens), WPF (XAML SolidColorBrushes), and Mobile (MAUI colors).

---

## 1. Design Token Architecture

Design tokens represent the visual atoms of the design system. Tokens are defined in [`DesignTokens.cs`](file:///C:/Users/muhahame/Downloads/Hobbies/Projects/WinFormUiControls/src/EnterpriseUI.Theming/DesignTokens.cs):

```mermaid
flowchart TD
    subgraph DesignTokens["Design Tokens (EnterpriseUI.Theming.DesignTokens)"]
        Colors["Color Palette<br/>(primary, secondary, success, danger, surface, border)"]
        Typography["Typography<br/>(font-family, font-size-base, font-size-sm, text-color)"]
        LayoutMetrics["Layout Metrics<br/>(border-radius, control-height, control-padding-x)"]
        Elevations["Elevations<br/>(shadow-sm, shadow-md, shadow-lg)"]
        Motion["Motion<br/>(transition-duration, transition-timing)"]
    end

    subgraph Compilers["Universal Platform Compilers"]
        CssCompiler["theme.ToCssVariables('eui')<br/>(Blazor & ASP.NET Core)"]
        WinFormsCompiler["EnterpriseThemeEngine<br/>(Windows Forms GDI+)"]
        WpfCompiler["WpfThemeBridge<br/>(WPF XAML Brushes)"]
        MauiCompiler["MauiThemeAdapter<br/>(.NET MAUI)"]
    end

    DesignTokens --> Compilers
```

---

## 2. Complete Token Inventory

| Token Name | Constant | Description | Example (Fluent Light) |
|---|---|---|---|
| `primary` | `DesignTokens.Primary` | Primary brand accent color | `#0078d4` |
| `primary-hover` | `DesignTokens.PrimaryHover` | Hover state for primary actionables | `#106ebe` |
| `primary-active` | `DesignTokens.PrimaryActive` | Active / pressed state | `#005a9e` |
| `primary-text` | `DesignTokens.PrimaryText` | High-contrast text on primary background | `#ffffff` |
| `secondary` | `DesignTokens.Secondary` | Neutral action background | `#edebe9` |
| `surface` | `DesignTokens.Surface` | Card, dialog, and grid background | `#ffffff` |
| `surface-alt` | `DesignTokens.SurfaceAlt` | Alternate row and header background | `#faf9f8` |
| `background` | `DesignTokens.Background` | Application canvas background | `#f3f3f3` |
| `border-color` | `DesignTokens.BorderColor` | Standard control borders | `rgba(0, 0, 0, 0.08)` |
| `font-family` | `DesignTokens.FontFamily` | System font stack | `'Segoe UI Variable', sans-serif` |
| `font-size-base` | `DesignTokens.FontSizeBase` | Body text size | `14px` |
| `border-radius` | `DesignTokens.BorderRadius` | Control border curvature | `4px` |
| `control-height` | `DesignTokens.ControlHeight` | Standard input and button height | `32px` |
| `shadow-md` | `DesignTokens.ShadowMd` | Elevation dropdown and popup shadow | `0 4px 8px rgba(0,0,0,0.14)` |

---

## 3. Built-In Themes

EnterpriseUI ships with 6 theme families, each with Light and Dark modes, plus a High Contrast theme. See [ThemeFamilies.md](ThemeFamilies.md) for palettes, metrics and the mapping strategy.

1. **Fluent** (`BuiltInThemes.CreateFluent`): Windows 11 style, rounded, airy. This is also the default (`CreateDefault`).
2. **Material** (`BuiltInThemes.CreateMaterial`): indigo accent, elevation shadows, generous padding.
3. **Ribbon** (`BuiltInThemes.CreateRibbon`): desktop-productivity look, square corners, compact controls, deep-blue accent on a grey canvas.
4. **Horizon** (`BuiltInThemes.CreateHorizon`): flat, soft blue-grey, light borders, small corner radius.
5. **Glacier** (`BuiltInThemes.CreateGlacier`): light-blue, defined borders, slightly rounded, blue-tinted elevation.
6. **Slate** (`BuiltInThemes.CreateSlate`): neutral graphite, teal accent with a violet second accent, tinted header, 6 px corners.
7. **Aqua** (`CreateAqua`), **Crystal** (`CreateCrystal`), **Metro** (`CreateMetro`): pill/glossy, gradient and square-flat styles. See `docs/Themes/ThemeFamilies.md` for the shape, fill and line tokens (`button-shape`, `button-fill`, `grid-lines`, ...) that every family sets.
7. **HighContrast** (`BuiltInThemes.CreateHighContrast`): black and white variants with square corners and no shadows.

---

## 4. CSS Variable Compilation

On Web and Blazor platforms, calling `theme.ToCssVariables("eui")` compiles the dictionary into native CSS custom properties:

```css
:root[data-theme="fluent-light"] {
  --eui-primary: #0078d4;
  --eui-primary-hover: #106ebe;
  --eui-primary-active: #005a9e;
  --eui-primary-text: #ffffff;
  --eui-surface: #ffffff;
  --eui-surface-alt: #faf9f8;
  --eui-background: #f3f3f3;
  --eui-border-color: rgba(0, 0, 0, 0.08);
  --eui-font-family: 'Segoe UI Variable', 'Segoe UI', -apple-system, sans-serif;
  --eui-font-size-base: 14px;
  --eui-border-radius: 4px;
  --eui-control-height: 32px;
}
```

---

## 5. Runtime Theme Hot-Reloading

Themes can be hot-swapped dynamically without reloading the page or restarting the desktop application:

```csharp
using EnterpriseUI.Theming;
using EnterpriseUI.Theming.Themes;

// Switch to Dark mode
ThemeManager.Instance.ApplyTheme(BuiltInThemes.CreateFluent(ColorScheme.Dark));

// Or toggle scheme automatically
ThemeManager.Instance.SetColorScheme(ColorScheme.Dark);
```

All registered controls listen to `ThemeManager.Instance.ThemeChanged` and re-render automatically.

---

## 6. ThemeBuilder API

Create bespoke brand themes with full token inheritance:

```csharp
var customCorporateTheme = ThemeBuilder.Create("AcmeCorporate")
    .BasedOn(ThemeType.Horizon)
    .WithColorScheme(ColorScheme.Light)
    .WithPrimaryColor("#ff6600", hover: "#e65c00", active: "#cc5200")
    .WithFontFamily("'Inter', 'Segoe UI', sans-serif")
    .WithBorderRadius("8px")
    .WithToken("custom-badge-color", "#00b294")
    .Build();

// Register and apply
ThemeManager.Instance.RegisterTheme(customCorporateTheme);
ThemeManager.Instance.ApplyTheme(customCorporateTheme);
```

---

## 7. Accents, Density and Windows Sync

Accents and density apply on top of any theme without registering new themes. `ThemeManager.CurrentTheme` is the result; `ThemeManager.BaseTheme` is the theme as registered.

```csharp
var manager = ThemeManager.Instance;
manager.SetAccent("Teal");                 // swatch name from ThemeAccents.Swatches, or "#0f9d58"
manager.SetDensity(ThemeDensity.Compact);  // scales control-height, control-padding-x/y and font-size-base
manager.ApplyTheme("Ribbon-Dark");         // accent and density stay
manager.SetAccent(null);                   // back to the family's own colors
```

- An accent replaces `primary`, `primary-hover`, `primary-active` and `primary-text`. It is moved toward black (light) or white (dark) until it reaches 3.6:1 against the surface, so focus rings, sort glyphs and selection stay visible. High contrast themes ignore it.
- `ThemeBuilder.WithAccent`, `WithSecondaryAccent` and `WithDensity` build the same result into a custom theme; explicit `WithToken` calls win.
- Optional tokens `header-back`, `hover-back`, `selection-back`, `focus-ring` and `accent-secondary` override what controls otherwise derive from `primary` and `surface`. Slate sets `header-back` and `accent-secondary`.
- `Chrome.Radius` and `Chrome.RadiusLarge` (WinForms) read `border-radius` and `border-radius-lg`, so Ribbon and High Contrast paint square corners and Slate 6 px. Buttons and surface panels follow the theme until `CornerRadius` is set.
- Primary buttons paint hover and pressed from `primary-hover` and `primary-active`.
- `EnterpriseThemeEngine.GetColor` resolves `#rgb`, `#rrggbb`, `#rrggbbaa`, `rgb()` and `rgba()` (over the theme surface); `GetPixels` and `GetControlHeight` read length tokens.

```csharp
// Follow the Windows app light/dark mode (and optionally the accent color) from the UI thread at startup.
WindowsThemeSync.Enable(followDarkMode: true, followAccent: false);
```

---

## 8. Theme Designer Application

The `EnterpriseUI.ThemeDesigner` tooling package provides programmatic and UI capabilities to:
- Visually adjust token colors, typography, and metrics.
- Audit contrast ratios for WCAG compliance.
- Export theme definitions directly to CSS stylesheets, JSON tokens, or C# fluent builder code.
