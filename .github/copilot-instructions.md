# EnterpriseUI – Copilot instructions

EnterpriseUI is a layered UI component suite. The Windows Forms platform is the most complete; WPF, Blazor, ASP.NET Core and MAUI are thinner adapters over the shared libraries.

## Repository layout and layering

Dependencies point one way only: `src/*` (platform-neutral libraries, `net8.0;net48`) <- `platforms/*` <- `samples/*`. A `src` project must never reference a platform or sample project.

| Path | Purpose |
| --- | --- |
| `src/` | Platform-neutral libraries: abstractions, core/MVVM, theming, data, editors (models, registries, geo/industrial models), navigation, reporting, etc. |
| `platforms/EnterpriseUI.WinForms` | Windows Forms controls (`net8.0-windows;net48`). Largest project; folders: `Core`, `Theming`, `Grids`, `DataControls`, `Editors`, `Dialogs`, `Controls`, `Interactivity`, `Layout`, `Navigation`, `Shell`, `Industrial`, `Design`. Keep no source files in the project root. |
| `platforms/EnterpriseUI.{Wpf,Blazor,AspNetCore,Maui}` | Other platform adapters. |
| `samples/EnterpriseUI.WinFormsDemo` | Demo Center (`net8.0-windows`). |
| `samples/EnterpriseUI.SampleShowcase` | Cross-platform sample. |
| `tests/` | `UnitTests`, `AccessibilityTests`, `UIAutomationTests`, `IntegrationTests`, `PerformanceTests`, `Shared`. |
| `tooling/`, `benchmarks/`, `build/` | Tooling, benchmarks, packaging (`Pack-NuGet.ps1`) and `Net48Compat.cs` shims. |
| `docs/` | Documentation (see `docs/README.md` and `docs/ARCHITECTURE.md`). |

Put models, enums and logic that has no UI dependency in `src/*` so every platform can use it. Put drawing and input handling in the platform project.

## Build, test, verify

Run from the repository root. Always build the whole solution (it includes the `net48` targets):

```powershell
dotnet build EnterpriseUI.slnx -v q --nologo
dotnet test tests\EnterpriseUI.UnitTests --no-build -v q
dotnet test tests\EnterpriseUI.AccessibilityTests --no-build -v q
dotnet test tests\EnterpriseUI.UIAutomationTests --no-build -v q
samples\EnterpriseUI.WinFormsDemo\bin\Debug\net8.0-windows\EnterpriseUI.WinFormsDemo.exe --verify-demo $env:TEMP\demo-verify
```

`--verify-demo` renders every demo page, checks the menu taxonomy, ribbon shortcuts, search and sidebar, and must exit with code 0. A change is not done until the build has 0 errors, the three test projects pass and `--verify-demo` passes.

## WinForms control conventions

- Derive from `EnterpriseControlBase`; name the type `Enterprise<Name>Control` (or an established suffix such as `Panel`, `Button`). Controls need a public parameterless constructor (the Toolbox tests instantiate them). Helper types are `internal`.
- Theme through `ControlColors` / `Chrome`; never hard-code colors. Scale every pixel value with `S()` for DPI. Support `RightToLeft`.
- `TextRenderer` in this code base is an alias of `ClipSafeTextRenderer` (no `Point` overload). Draw text onto bitmaps only over an opaque back color.
- Accessibility: expose `AccessibleObject` implementations (`ValueAccessibleObject`, `InteractivePartsAccessibleObject`) and keyboard operation for every interactive part.
- Docking: add the `Fill` control first, then edge-docked controls.
- `net48` support: code must compile for both targets; put missing BCL APIs in `build/Net48Compat.cs` instead of adding `#if` blocks in controls.
- Do not use third-party vendor or product names anywhere (code, docs, samples); `NamingGuardTests` enforces this. Use generic names.
- Do not add markdown documents unless asked; extend an existing document in `docs/` instead.

## Demo Center (samples/EnterpriseUI.WinFormsDemo)

- `Infrastructure/DemoTaxonomy.cs` is the single source of truth for the sidebar: section -> group -> ordered demo ids. A registered demo that is missing from it, or listed twice, fails at startup and in `--verify-demo`. `DemoItem.Category`/`SubCategory` are derived from it; do not set them on a demo.
- `Infrastructure/DemoMetadataRegistry.cs` registers demos (`DemoItem`). Scenario-based pages come from `GridScenarios`, `DataControlScenarios`, `InteractiveControlScenarios`, `IndustrialControlScenarios` (which also holds the `geo-*` pages) under `Modules/`.
- `Infrastructure/DemoRibbonMap.cs` defines ribbon tabs (one per section) and shortcuts. Each shortcut opens a different, existing demo in the tab's own section; the first shortcut is the tab's landing page.
- Do not delete a demo id that the control catalog (`DemoSuiteId`) or `CanonicalOwners` in `DemoVerification.cs` refers to. Retired ids must be redirected in `DemoMetadataRegistry.ResolveDemoId`.

### Adding a control

1. Add the control in `platforms/EnterpriseUI.WinForms/...` (and models in `src/...` when platform-neutral).
2. Register it in the control catalog (`EnterpriseControlRegistry`) with a `DemoSuiteId` that points to a real demo page.
3. Add a demo page (new scenario in the matching `*Scenarios` file, or an entry in an existing suite) and place its id in `DemoTaxonomy`.
4. Add unit tests (rendering, accessibility, keyboard, RTL, theming) and update the relevant file in `docs/Controls/`.
5. Run the full build, tests and `--verify-demo`.

## Working rules

- Keep changes minimal and behavior-preserving unless a change is requested; do not refactor unrelated code.
- Verify claims by building and running tests; do not assume a green editor means a green build.
- Prefer editing existing files. Use ordinal string comparison and `static readonly` arrays in new code (analyzer warnings CA1309/CA1861 are tracked).
