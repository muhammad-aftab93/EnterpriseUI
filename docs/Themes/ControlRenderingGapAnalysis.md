# Control rendering gap analysis

Scope: shared rendering of the WinForms platform (`Chrome`, `EnterpriseControlBase`, button base, data grid paint). Reference for expected behaviour: the public documentation of a commercial button (themable, mouse/Enter/Space activation, tooltips, design-time support) and common desktop UI practice. No third-party assets were used.

## Audit result

58 files override `OnPaint`. Most derive from `EnterpriseControlBase`, which already sets `AllPaintingInWmPaint`, `OptimizedDoubleBuffer`, `UserPaint` and `ResizeRedraw`. The button family already provides variants, states, tooltips, commands, access keys, animated hover and press, and a design-time designer.

## Gaps

| # | Severity | Gap | Status |
|---|---|---|---|
| 1 | High | Focus ring width was a fixed 2 px, thin at 150% to 250% scaling | Fixed: `Chrome.FocusWidthFor(g)` scales with DPI; used by frames, focus ring, inputs, drop-downs, card view |
| 2 | High | Text hint was left at default for most controls | Fixed for the shared frame, button base and data grid through `Chrome.Prepare(g)` (anti-aliasing plus `ClearTypeGridFit`) |
| 3 | Medium | No shared spacing scale; padding values are scattered literals | Scale added (`Spacing`: 2, 4, 6, 8, 12, 16, 20, 24, 32); controls not yet migrated |
| 4 | Medium | One corner radius (4) for every control family | Table added (`Radii`); controls not yet migrated |
| 5 | Medium | About 40 other painting files set smoothing themselves and did not use `Chrome.Prepare` | Fixed: 41 files now call `Chrome.Prepare(g)` at the start of their method-level paint (nested and bitmap-backed contexts were left alone) |
| 6 | Medium | State matrix (hover, pressed, focused, selected, disabled, read-only, validation error) not exercised per control and theme | Open; needs a screenshot test pass |
| 7 | Low | Gradients and shadows are not theme tokens | Open |
| 8 | Medium | Data grid has no pinned (frozen) rows, merged cells, or grid-level localization and right-to-left layout | Open; every other item in a public grid feature list (paging, sorting, filtering, grouping, hierarchy, self-reference, summaries, pinned columns, row reordering, editing with validation, selection, export, printing, search) already exists in `GridFeatureCatalog` |

No Critical gap was found in the audited areas. Popups, menus, grouping and filtering UI, tab orientations and dialogs were not reviewed in this pass.

## Verification

- Build: 0 errors; unit tests 384 passed; accessibility tests 38 passed, including new tests for the spacing scale, DPI focus width (100%, 150%, 200%, 250%) and graphics preparation.
- Not verified: Windows 10 versus 11 rendering, visual comparison against any third-party control, and per-state screenshots.
