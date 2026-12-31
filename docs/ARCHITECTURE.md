# EnterpriseUI Component Ecosystem: Architecture & Design Guide

## Executive Summary

**EnterpriseUI** is a modular component platform for **.NET 8+**. Shared models and services own domain behavior; platform adapters own rendering, input, and native integration.

---

## 1. Solution Architecture

The solution structure follows Clean Architecture, domain segregation, and modern SDK-style specifications:

```
EnterpriseUI.slnx
│
├── src/
│   ├── EnterpriseUI.Core            # Foundational primitives, MVVM, events, licensing, telemetry
│   ├── EnterpriseUI.Abstractions    # Core component contracts, lifecycle, theming, a11y interfaces
│   ├── EnterpriseUI.Theming         # Tokens, Fluent, Material, Ribbon, Horizon, Glacier, Slate themes
│   ├── EnterpriseUI.Icons           # SVG & Font icon systems, Fluent & Material icon catalogs
│   ├── EnterpriseUI.Data            # Expression tree query engine, remote data, virtualization
│   ├── EnterpriseUI.Validation      # Async fluent validators, rules engine, data annotations
│   ├── EnterpriseUI.Localization    # Culture switcher, localizer, RTL (Right-to-Left) engine
│   ├── EnterpriseUI.Accessibility   # WCAG 2.2 AA & Section 508, ARIA provider, focus loops
│   ├── EnterpriseUI.Rendering       # Abstract render tree, virtual canvas, batch rendering
│   ├── EnterpriseUI.Exporting       # Multi-format streaming export (Excel, CSV, HTML, JSON)
│   ├── EnterpriseUI.Printing        # Print document pipeline, print preview, pagination
│   ├── EnterpriseUI.Charts          # Cartesian, Polar, Financial, Treemap, Sankey charts
│   ├── EnterpriseUI.Gauges          # Radial, Linear, Digital, Bullet, Speedometer gauges
│   ├── EnterpriseUI.Diagrams        # Node-link diagrams, routing, automatic tree/layered layout
│   ├── EnterpriseUI.Documents       # Universal document processing & viewing models
│   ├── EnterpriseUI.Grids           # Unified DataGrid, EnterpriseTreeList, and EnterprisePivotGrid models
│   ├── EnterpriseUI.Navigation      # EnterpriseTreeView, EnterpriseRibbonBar, Menu, EnterpriseBreadcrumb, TabControl, Drawer
│   ├── EnterpriseUI.Editors         # Text, Numeric, Date, ComboBox, Color, Rating, Slider, Switch
│   ├── EnterpriseUI.Layout          # EnterpriseDockManager, SplitContainer, Window, Card, TileLayout
│   ├── EnterpriseUI.Scheduling      # EnterpriseScheduler, RFC 5545 recurrence engine, resource views
│   ├── EnterpriseUI.Reporting       # Report definition bands, parameters, expressions, viewer
│   ├── EnterpriseUI.Dashboard       # Interactive BI dashboard, KPI cards, drill-down engine
│   ├── EnterpriseUI.AI              # AI Assistant copilot, natural language data query translator
│   ├── EnterpriseUI.RichText        # WYSIWYG rich text document model and formatting
│   ├── EnterpriseUI.Pdf             # PDF viewer, document generator, form filler
│   ├── EnterpriseUI.Office          # Spreadsheet workbook/worksheet/cell and Word document models
│   ├── EnterpriseUI.Media           # Image editor (crop, rotate, zoom), audio/video models
│   ├── EnterpriseUI.Map             # GIS map, markers, coordinate projections
│   ├── EnterpriseUI.Workflow        # Process flow, state machine, task execution engine
│   ├── EnterpriseUI.Notifications   # ToastService, notification center, alert banners, badges
│   ├── EnterpriseUI.Security        # Role/permission-gated controls, field-level security
│   └── EnterpriseUI.Framework       # Element tree and style engine, NuGet packaging metadata
│
├── platforms/
│   ├── EnterpriseUI.Blazor          # Blazor WebAssembly / Server component implementations
│   ├── EnterpriseUI.AspNetCore      # ASP.NET Core TagHelpers and Razor helpers
│   ├── EnterpriseUI.Maui            # .NET MAUI multi-platform UI adapters
│   ├── EnterpriseUI.Wpf             # WPF custom controls, styles, and token bridges
│   └── EnterpriseUI.WinForms        # WinForms double-buffered, themed, DPI-aware controls
│
├── tooling/
│   ├── EnterpriseUI.ThemeDesigner   # Theme token builder, previewer, and code exporter
│   ├── EnterpriseUI.VisualDesigner  # Design-time toolbox registration and property reflection
│   ├── EnterpriseUI.TemplateStudio  # Application scaffolding engine (CRUD, Dashboard)
│   └── EnterpriseUI.CodeGenerators  # Roslyn source emission for DI and metadata
│
├── tests/
│   ├── EnterpriseUI.UnitTests           # xUnit unit tests for data, theming, virtualization, icons
│   ├── EnterpriseUI.IntegrationTests    # End-to-end component lifecycle integration tests
│   ├── EnterpriseUI.UIAutomationTests   # Automated UI driver test suite
│   ├── EnterpriseUI.PerformanceTests    # Throughput and memory consumption tests
│   └── EnterpriseUI.AccessibilityTests  # WCAG 2.2 AA and ARIA compliance tests
│
├── docs/                            # Architectural documentation, API guides, token reference
├── samples/                         # Enterprise sample showcase
└── benchmarks/                      # High-throughput benchmarks with BenchmarkDotNet / Stopwatch
```

### Dependency rules

- Dependencies point one way: `src/*` (platform-neutral, `net8.0;net48`) <- `platforms/*` <- `samples/*`. A `src` project never references a platform or sample project.
- Models, enums and logic without UI dependency live in `src/*`; drawing and input handling live in the platform project.
- `platforms/EnterpriseUI.WinForms` targets `net8.0-windows;net48`; missing BCL APIs for `net48` are shimmed in `build/Net48Compat.cs`.
- WinForms folders by responsibility (namespaces stay `EnterpriseUI.WinForms*`): `Core` (chrome, text rendering, scrolling), `Theming`, `Grids`, `DataControls`, `Editors`, `Dialogs`, `Controls` (charts, gauges, maps, viewers, suites), `Interactivity`, `Layout`, `Navigation`, `Shell`, `Industrial`, `Design`.
- Contributor and AI-assistant guidance is in `.github/copilot-instructions.md`.

---

## 2. Theming Engine & Design Tokens

The theming engine supports 6 built-in design families with Light and Dark color schemes, plus High Contrast:
1. **Fluent (Default)**: Windows 11 aesthetics.
2. **Material**: indigo accent, elevation and token structure.
3. **Ribbon**: compact desktop-productivity look.
4. **Horizon**: flat, soft blue-grey.
5. **Glacier**: light-blue with defined borders.
6. **Slate**: neutral graphite with a teal accent, a second accent and a tinted header.
7. **HighContrast**: black and white accessibility themes.

Any family takes an accent swatch (`ThemeManager.SetAccent`) and a density preset (`ThemeManager.SetDensity`); `WindowsThemeSync` follows the Windows light/dark mode and accent.

### Token Architecture
- Defined in `EnterpriseUI.Theming.DesignTokens` (colors, surface, typography, layout metrics, elevations).
- Compiled into native CSS variables via `theme.ToCssVariables("eui")` for Web and Blazor.
- Dynamically mapped to GDI+ and WPF Brushes via `EnterpriseThemeEngine` and `WpfThemeBridge`.
- Hot-swappable at runtime with subscriber event broadcasting via `ThemeManager.Instance.ApplyTheme(...)`.

---

## 3. High-Throughput Data Engine & 2D Virtualization

### Dynamic Query Expression Trees
The `EnterpriseUI.Data.QueryEngine` dynamically translates `DataSourceRequest` into compiled System.Linq.Expressions:
- Supports composite nested filters (`AndAlso`, `OrElse`) across 14 operators (`Contains`, `StartsWith`, `GreaterThan`, etc.).
- Multi-column ordering (`OrderBy`, `ThenBy`, `ThenByDescending`).
- Fast windowing (`Skip`, `Take`) and aggregate calculations (`Count`, `Sum`, `Average`).
- **Benchmark Performance**: **3.54 ms** over 100,000 in-memory records.

### 2D Viewport Virtualization
`VirtualizationManager` calculates precise start/end row and column index ranges:
- Constant memory footprint regardless of dataset size (100 rows or 10,000,000 rows).
- **Benchmark Performance**: **1,000,000 viewport range updates in 10 ms** (0.01 microseconds per calculation).

---

## 4. Accessibility & Compliance

- Built around **WCAG 2.2 AA** and **Section 508** accessibility standards.
- Explicit ARIA roles (`role="grid"`, `role="tree"`, `role="toolbar"`, `role="dialog"`).
- Dynamic screen reader announcements through `AccessibilityManager.Instance.Announce(...)`.
- Full keyboard navigation (roving tabindex, arrow navigation, escape dismissals).
- Automated high-contrast mode detection and custom color overrides.

