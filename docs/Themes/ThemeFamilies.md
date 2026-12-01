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
| High contrast | `HighContrast` | `HighContrast-Black`, `HighContrast-White` | Square, no shadows, system-style contrast | 36 | 0 | 15 |

## Mapping strategy

1. Each family fixes a palette (primary with hover and active, secondary, status colors, background, surface, alternate surface, borders, text, muted text).
2. Each family fixes metrics (control height, padding, three corner radii, three font sizes) and elevation and motion tokens.
3. Dark variants keep the family's metrics and shift the palette; the accent is lightened and its text color darkened to keep the contrast required by `GridPalette.EnsureContrast`.
4. Controls never read hex values directly; adding a family means adding one `Create<Family>` method, one `ThemeType` value and two registrations in `ThemeManager`.

## Naming conventions

- Family names are single neutral words: `Fluent`, `Material`, `Ribbon`, `Horizon`, `Glacier`.
- Theme names are `<Family>-Light` and `<Family>-Dark`; high contrast uses `-Black` and `-White`.
- CSS variable scope is the lowercase theme name (`:root[data-theme="ribbon-dark"]`).

## Files modified

- Theme model: `src/EnterpriseUI.Abstractions/Theming/IThemeContracts.cs`, `src/EnterpriseUI.Theming/Themes/BuiltInThemes.cs`, `src/EnterpriseUI.Theming/ThemeManager.cs`, `src/EnterpriseUI.Theming/Packaging/README.md`
- Grid text: `src/EnterpriseUI.Grids/GridAccessibility.cs`, `src/EnterpriseUI.Grids/GridFeatureCatalog.cs`
- Demo: `samples/EnterpriseUI.WinFormsDemo/Infrastructure/DemoMetadataRegistry.cs`, `Modules/QaValidationDemoView.cs`, `Modules/ThemePlaygroundView.cs`
- Tests: `ThemingTests.cs`, `DataGridAndThemesTests.cs`, `PrintingAndAccessibilityTests.cs`, `GridAccessibilityUiTests.cs`
- Docs: this file, `README.md`, `ARCHITECTURE.md`, and the theme lists in the Getting Started, Introduction, Grid, Designers, Samples and Themes guides
- TestDataGrid: `TestDataGrid/Form1.cs` (startup theme `Ribbon-Dark`)
- Removed: the legacy families `Bootstrap`, `Office`, `Modern`, `Windows`, `Studio`, `ModernOffice`, `CompactBusiness`, and two button comparison documents.

## Controls affected

All controls take colors, fonts, radius and density from tokens, so every control in the WinForms platform changes with the theme: buttons, text boxes, combo boxes, lists, trees, tabs, menus, toolbars, data grid, group containers, panels, dialogs, status bars, progress indicators, navigation and custom controls. The WinForms demo and TestDataGrid list themes from `ThemeManager.AvailableThemes`, so they show the new set without further change. Saved settings that name a removed theme fall back to the default (`MainForm` checks the name before applying).

## Validation performed

- Solution build: 0 errors.
- Unit tests: 384 passed. Accessibility theme tests: 9 passed (contrast checks for every family and variant through `GridAccessibility`).
- Demo `--verify-themes`: JSON and generated-C# round trip passed for all 12 themes; playground screenshots saved to `artifacts/theme-verification`.
- TestDataGrid builds against the new themes.

## Known limitations

- Themes are token sets. Gradient fills, glyph sets, per-state bevels and exact easing curves are not tokens and are not reproduced.
- Palettes and metrics are authored from each family's public design language; they were not measured against any third-party control suite, so pixel-level parity is not claimed or verified.
- DPI scaling (100% to 250%), Windows 10 versus 11 rendering and per-control state screenshots were not run in this pass and need a manual review on those configurations.
- `Glacier` and `Horizon` dark variants are derived, not based on an existing reference.
