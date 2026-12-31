# Theme families

## Architecture

Themes are immutable token dictionaries (`Theme`, `DesignTokens`) produced by `BuiltInThemes` and registered in `ThemeManager`. Controls read tokens through `GridPalette` and `ControlColors`, so a theme change reaches every control through `ThemeManager.ThemeChanged`. `ThemeType` identifies the family; `ColorScheme` the variant.

## Families

| Family | `ThemeType` | Names | Character | Control height | Radius | Base font |
|---|---|---|---|---|---|---|
| Fluent (default) | `Fluent` | `Fluent-Light`, `Fluent-Dark` | Rounded, airy, blue accent `#0078d4` | 32 | 4 | 14 |
| Material | `Material` | `Material-Light`, `Material-Dark` | Indigo `#3f51b5`, elevation shadows, wide padding | 36 | 4 | 14 |
| Ribbon | `Ribbon` | `Ribbon-Light`, `Ribbon-Dark` | Square, compact, deep blue `#2b579a` on grey canvas | 24 | 0 | 12 |
| Horizon | `Horizon` | `Horizon-Light`, `Horizon-Dark` | Flat, soft blue-grey, blue `#1e88e5` | 28 | 3 | 12 |
| Glacier | `Glacier` | `Glacier-Light`, `Glacier-Dark` | Light blue, defined borders, blue-tinted shadows | 26 | 4 | 12 |
| Slate | `Slate` | `Slate-Light`, `Slate-Dark` | Neutral graphite, teal `#0f766e` with violet second accent, tinted header | 30 | 6 | 13 |
| Aqua | `Aqua` | `Aqua-Light`, `Aqua-Dark` | Pill-shaped glossy buttons, glossy headers, rounded selection | see tokens | | 12 |
| Crystal | `Crystal` | `Crystal-Light`, `Crystal-Dark` | Soft gradient surfaces, orange accent, rounded selection | see tokens | | 12 |
| Metro | `Metro` | `Metro-Light`, `Metro-Dark` | Square, flat, 2 px borders, no grid lines | see tokens | 0 | 12 |
| High contrast | `HighContrast` | `HighContrast-Black`, `HighContrast-White` | Square, no shadows, system-style contrast | 36 | 0 | 15 |

## Style tokens (shape, fill, lines)

Colors alone do not make a theme. `ThemeStyle.FromTheme(theme)` (EnterpriseUI.Theming) reads the structural tokens below and `Chrome.Style` (WinForms) applies them to every control, so a family can have round or pill buttons, glossy or gradient fills, underlined inputs and no grid lines.

| Token | Values | Affects |
|---|---|---|
| `button-shape` | `rectangle`, `rounded`, `pill` | Buttons, command buttons, chips, pager |
| `button-fill` | `flat`, `gradient`, `glossy` | Buttons, split buttons |
| `button-border-width`, `button-elevation`, `button-text-case` | number, bool, `normal`/`upper` | Buttons |
| `input-style` | `box`, `underline`, `filled` | Text, drop-down, spin, date and mask editors |
| `check-shape` | `rectangle`, `rounded` | Check boxes |
| `header-fill`, `header-separator` | fill, bool | Grid, list, tree, pivot and filter headers |
| `grid-lines` | `both`, `horizontal`, `vertical`, `none` | Data grid and virtual grid |
| `selection-shape` | `rectangle`, `rounded`, `bar` | Grid rows, lists, trees, menus |
| `tab-shape` | `rectangle`, `rounded`, `underline`, `pill` | Page view, tabbed form |
| `scrollbar-shape`, `progress-shape` | `square`/`rounded`/`thin`, `square`/`rounded`/`pill` | Scroll bars, progress and track bars |
| `gradient-strength` | 0 to 1 | Gradient and glossy fills |

Unknown values fall back to the defaults, which reproduce the previous look. Any custom theme can override these tokens through `ThemeBuilder.WithToken`.

## Mapping strategy

1. Each family fixes a palette (primary with hover and active, secondary, status colors, background, surface, alternate surface, borders, text, muted text).
2. Each family fixes metrics (control height, padding, three corner radii, three font sizes) and elevation and motion tokens.
3. Dark variants keep the family's metrics and shift the palette; the accent is lightened and its text color darkened to keep the contrast required by `GridPalette.EnsureContrast`.
4. Controls never read hex values directly; adding a family means adding one `Create<Family>` method, one `ThemeType` value and two registrations in `ThemeManager`.

## Naming conventions

- Family names are single neutral words: `Fluent`, `Material`, `Ribbon`, `Horizon`, `Glacier`, `Slate`.
- Theme names are `<Family>-Light` and `<Family>-Dark`; high contrast uses `-Black` and `-White`.
- CSS variable scope is the lowercase theme name (`:root[data-theme="ribbon-dark"]`).

## Accents, density and state tokens

The public documentation of commercial WinForms suites shows a common pattern: a small set of design families, each with swappable accent palettes, a compact mode, light/dark following Windows, and semantic state colors that are derived from the palette instead of authored per control. EnterpriseUI applies that pattern with its own palettes; no third-party assets or color values were copied.

| Capability | API | Notes |
|---|---|---|
| Accent swatches | `ThemeAccents.Swatches`, `ThemeManager.SetAccent`, `ThemeBuilder.WithAccent` | Swatch name or `#rrggbb`; replaces primary, hover, active and text; kept at 3.6:1 against the surface; ignored by high contrast |
| Density | `ThemeDensity`, `ThemeManager.SetDensity`, `ThemeBuilder.WithDensity` | Scales control height, padding and base font; family radius and colors stay |
| Second accent | `accent-secondary` token, `ThemeBuilder.WithSecondaryAccent` | Optional; Slate defines it |
| State overrides | `header-back`, `hover-back`, `selection-back`, `focus-ring` tokens | Optional; selection text and focus ring are still contrast-corrected |
| Windows light/dark and accent | `WindowsThemeSync.Enable` | Registry values `AppsUseLightTheme` and `AccentColor`; updates on `UserPreferenceChanged` |
| Theme-driven corners | `Chrome.Radius`, `Chrome.RadiusLarge` | Square families paint square controls |

`ThemeManager.CurrentTheme` is the base theme plus accent and density; `BaseTheme` is the registered theme. `SetColorScheme` and `ApplyTheme` keep the accent and density.

## Controls fixed in this pass

- Controls painted a fixed 4 px corner whatever the theme, so Ribbon and High Contrast were not square. All paint code now reads the theme radius.
- `EnterpriseThemeEngine.GetColor` returned the fallback for `rgba()` tokens (the Fluent borders) and read `#rrggbbaa` as `#aarrggbb`; charts, scheduler, gauges, map and other token readers now get the real border colors. `WinFormsColorHelper.ParseHexColor` had the same gap.
- Primary buttons derived hover and pressed by blending white or black and ignored `primary-hover` and `primary-active`.
- The theme playground previewed native controls that did not follow the theme; it now previews EnterpriseUI controls.

## Files modified

- Theme model: `src/EnterpriseUI.Abstractions/Theming/IThemeContracts.cs`, `src/EnterpriseUI.Theming/Themes/BuiltInThemes.cs`, `src/EnterpriseUI.Theming/ThemeManager.cs`, `src/EnterpriseUI.Theming/ThemeAccents.cs`, `src/EnterpriseUI.Theming/DesignTokens.cs`, `src/EnterpriseUI.Theming/Packaging/README.md`
- Grid text and palette: `src/EnterpriseUI.Grids/GridAccessibility.cs`, `src/EnterpriseUI.Grids/GridFeatureCatalog.cs`
- WinForms: `Core/Chrome.cs`, `Theming/EnterpriseThemeEngine.cs`, `Theming/WindowsThemeSync.cs`, `Controls/EnterpriseFormControls.cs`, `Interactivity/EnterpriseButtonBase.cs`, `Layout/EnterprisePanels.cs` and the controls that paint corners
- Demo: `samples/EnterpriseUI.WinFormsDemo/MainForm.cs`, `Infrastructure/DemoMetadataRegistry.cs`, `Infrastructure/ThemeVerification.cs`, `Modules/QaValidationDemoView.cs`, `Modules/ThemePlaygroundView.cs`
- Tests: `ThemingTests.cs`, `ThemeAccentAndDensityTests.cs`, `ThemeTokenBridgeTests.cs`, `DataGridAndThemesTests.cs`, `PrintingAndAccessibilityTests.cs`, `GridAccessibilityUiTests.cs`
- Docs: this file, `README.md`, `ARCHITECTURE.md`, and the theme lists in the Getting Started, Introduction, Grid, Designers, Samples and Themes guides
- TestDataGrid: `Form1.cs` (startup theme `Ribbon-Dark`), `MainForm.cs` (accent, density and Windows items in the theme menu), `Views/SchoolUi.cs`, `Views/SettingsView.cs`, `Models/SchoolData.cs` (saved accent, density and Windows tracking), `Verification/SchoolVerification.cs`
- Removed: the legacy families `Bootstrap`, `Office`, `Modern`, `Windows`, `Studio`, `ModernOffice`, `CompactBusiness`, and two button comparison documents.

## Controls affected

All controls take colors and corner radius from tokens, so every control in the WinForms platform changes with the theme: buttons, text boxes, combo boxes, lists, trees, tabs, menus, toolbars, data grid, group containers, panels, dialogs, status bars, progress indicators, navigation and custom controls. The WinForms demo and TestDataGrid list themes from `ThemeManager.AvailableThemes`, so they show the new set without further change. Saved settings that name a removed theme fall back to the default (`MainForm` checks the name before applying).

## Validation performed

- Solution build (`net10.0`, `net10.0-windows`, `net10.0`): 0 errors.
- Unit tests: 633 passed (includes `ThemeStyleTests`), including every swatch on every family and variant through `GridAccessibility.Audit`. Accessibility tests: 39 passed. Integration tests: 12 passed.
- UI automation tests: 213 passed.
- Demo `--verify-themes`: JSON and generated-C# round trip passed for all 14 themes; 14 themes x 10 swatches keep the WCAG contrast checks; playground screenshots (including Slate with a Pink accent and Compact density) saved to `artifacts/theme-verification`.
- TestDataGrid: `--verify-school` 136 checks (including accent, density persistence and the new theme families) and `--verify-grid` 49 checks passed.

## Known limitations

- Shape, fill, line and selection styles are tokens; glyph sets, per-state bevels and exact easing curves are not and are not reproduced.
- Third-party suites were used only as a reference for which style characteristics exist (shape, fill, lines). No third-party assets, colors or measurements were copied, so an identical appearance is not claimed or verified.
- Palettes and metrics are authored from each family's public design language; they were not measured against any third-party control suite, so pixel-level parity is not claimed or verified.
- DPI scaling (100% to 250%), Windows 10 versus 11 rendering and per-control state screenshots were not run in this pass and need a manual review on those configurations.
- `Glacier`, `Horizon` and `Slate` dark variants are derived, not based on an existing reference.(TestDataGrid scales every grid) 
- Controls still use fixed sizes for most inputs; `control-height` and density reach the data grid row height and the demo previews, not every control.
