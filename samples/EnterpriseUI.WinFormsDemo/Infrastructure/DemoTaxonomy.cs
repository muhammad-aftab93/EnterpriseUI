using System;
using System.Collections.Generic;
using System.Linq;
using EnterpriseUI.WinFormsDemo.Modules;

namespace EnterpriseUI.WinFormsDemo.Infrastructure;

/// <summary>Top-level sections of the Demo Center sidebar, in display order.</summary>
public enum DemoCategoryType
{
    StartHere,
    GridsAndData,
    EditorsAndInputs,
    NavigationAndLayout,
    ChartsAndReporting,
    Productivity,
    AIAndIntelligence,
    IndustrialAndGeospatial,
    ThemingAndQuality
}

public sealed record DemoPlacement(DemoCategoryType Section, string Group);

/// <summary>
/// The single source of truth for where every demo page lives in the sidebar: section, group and order.
/// A page that is not listed here (or listed twice) fails fast at startup, so the menu can neither lose nor duplicate a page.
/// </summary>
public static class DemoTaxonomy
{
    private sealed record Group(string Name, IReadOnlyList<string> Ids);

    private static readonly IReadOnlyList<(DemoCategoryType Section, string Title, Group[] Groups)> Layout = new (DemoCategoryType, string, Group[])[]
    {
        (DemoCategoryType.StartHere, "Start Here", new[]
        {
            new Group("Catalog & Reference", new[] { "component-catalog", "api-interactive-explorer" }),
            new Group("Learn & Explore", new[] { "learning-center-hub", "business-scenarios-suite" }),
        }),
        (DemoCategoryType.GridsAndData, "Grids & Data", new[]
        {
            new Group("DataGrid Workshop", new[] { "grid-virtualization-1m" }.Concat(GridScenarios.All.Select(scenario => scenario.Id)).ToArray()),
            new Group("Lists & Trees", new[] { "data-listcontrol", "data-checkedlistbox", "data-listview", "data-treeview", "grid-treelist-hierarchy" }),
            new Group("Forms & Filtering", new[] { "data-propertygrid", "data-dataentry", "data-datalayout", "data-cardview", "data-filterview", "data-datafilter" }),
            new Group("Analysis Views", new[] { "data-pivotgrid", "data-treemap", "data-heatmap", "data-virtualgrid" }),
        }),
        (DemoCategoryType.EditorsAndInputs, "Editors & Inputs", new[]
        {
            new Group("Editors & Validation", new[] { "editors-fluent-validation", "editors-parity-suite" }),
            new Group("Buttons", new[] { "interactive-buttons", "interactive-button-showcase" }),
            new Group("Basic Controls", new[] { "interactive-label", "interactive-rating", "interactive-trackbar", "interactive-progressbar", "interactive-waitingbar", "interactive-virtualkeyboard" }),
        }),
        (DemoCategoryType.NavigationAndLayout, "Navigation & Layout", new[]
        {
            new Group("Navigation & Containers", new[] { "navigation-containers-suite", "navigation-layout-alerts-suite" }),
            new Group("Carousels, Slides & Steps", new[] { "slide-rotator-pips-media-suite", "interactive-carousel", "interactive-rotator", "interactive-stepprogress" }),
            new Group("Dialogs, Overlays & Alerts", new[] { "navigation-forms-overlays-suite", "interactive-callout", "interactive-notifyicon" }),
        }),
        (DemoCategoryType.ChartsAndReporting, "Charts & Reporting", new[]
        {
            new Group("Charts & Gauges", new[] { "charts-financial-realtime", "gauges-radial-linear", "clock-callout-rangeselector-suite" }),
            new Group("Dashboards & Reports", new[] { "dashboard-executive-bi", "reporting-banded-invoices" }),
        }),
        (DemoCategoryType.Productivity, "Productivity & Documents", new[]
        {
            new Group("Scheduling, Boards & Diagrams", new[] { "scheduler-appointments", "specialized-gantt-barcode-kanban", "diagrams-node-link" }),
            new Group("Documents & Media", new[] { "documents-multiformat", "documents-parity-suite" }),
        }),
        (DemoCategoryType.AIAndIntelligence, "AI & Intelligence", new[]
        {
            new Group("AI Assistant & Controls", new[] { "ai-copilot-assistant", "interactive-aiprompt", "interactive-chat", "interactive-inlineai", "interactive-smartpaste", "interactive-speechtotext" }),
        }),
        (DemoCategoryType.IndustrialAndGeospatial, "Industrial & Geospatial", new[]
        {
            new Group("Operator Controls", IndustrialControlScenarios.All.Where(scenario => !scenario.Id.StartsWith("geo-", StringComparison.Ordinal)).Select(scenario => scenario.Id).ToArray()),
            new Group("Geospatial & Subsurface", new[] { "maps-gis-fleet" }.Concat(IndustrialControlScenarios.All.Where(scenario => scenario.Id.StartsWith("geo-", StringComparison.Ordinal)).Select(scenario => scenario.Id)).ToArray()),
        }),
        (DemoCategoryType.ThemingAndQuality, "Theming & Quality", new[]
        {
            new Group("Theming & Styling", new[] { "theming-design-tokens", "theming-style-gallery" }),
            new Group("Quality & Performance", new[] { "performance-laboratory", "accessibility-center", "qa-validation-suite" }),
        }),
    };

    private static readonly Dictionary<string, DemoPlacement> PlacementById = BuildPlacements();

    /// <summary>Display name of a section.</summary>
    public static string Title(this DemoCategoryType section) => Layout.First(entry => entry.Section == section).Title;

    /// <summary>Sections in display order, each with its groups and the demo ids of every group in display order.</summary>
    public static IEnumerable<(DemoCategoryType Section, string Title, IEnumerable<(string Group, IReadOnlyList<string> Ids)> Groups)> Sections =>
        Layout.Select(entry => (entry.Section, entry.Title, entry.Groups.Select(group => (group.Name, group.Ids))));

    public static DemoPlacement Locate(string id) =>
        PlacementById.TryGetValue(id, out var placement) ? placement : throw new InvalidOperationException($"Demo '{id}' is not placed in the Demo Center menu (see DemoTaxonomy).");

    /// <summary>Throws when a registered demo has no place in the menu, or the menu lists a demo that is not registered.</summary>
    public static void Validate(IEnumerable<string> registeredIds)
    {
        var registered = registeredIds.ToHashSet(StringComparer.Ordinal);
        var missing = registered.Where(id => !PlacementById.ContainsKey(id)).ToList();
        var unknown = PlacementById.Keys.Where(id => !registered.Contains(id)).ToList();
        if (missing.Count > 0 || unknown.Count > 0)
            throw new InvalidOperationException($"Demo menu mismatch. Not placed: [{string.Join(", ", missing)}]. Placed but not registered: [{string.Join(", ", unknown)}].");
    }

    private static Dictionary<string, DemoPlacement> BuildPlacements()
    {
        var result = new Dictionary<string, DemoPlacement>(StringComparer.Ordinal);
        foreach (var (section, _, groups) in Layout)
        {
            foreach (var group in groups)
            {
                foreach (var id in group.Ids)
                {
                    if (!result.TryAdd(id, new DemoPlacement(section, group.Name)))
                        throw new InvalidOperationException($"Demo '{id}' is placed in the menu more than once.");
                }
            }
        }

        return result;
    }
}
