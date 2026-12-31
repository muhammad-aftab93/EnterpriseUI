using System.Collections.Generic;
using System.Linq;

namespace EnterpriseUI.WinFormsDemo.Infrastructure;

/// <summary>Ribbon shortcuts of the Demo Center: one tab per menu section, each button opening a different demo page.</summary>
public static class DemoRibbonMap
{
    public sealed record Link(string Text, string DemoId);

    private static readonly IReadOnlyList<(DemoCategoryType Section, Link[] Links)> Map = new (DemoCategoryType, Link[])[]
    {
        (DemoCategoryType.StartHere, new[]
        {
            new Link("Component\nCatalog", "component-catalog"), new Link("Learning\nCenter", "learning-center-hub"),
            new Link("API\nExplorer", "api-interactive-explorer"), new Link("Business\nScenarios", "business-scenarios-suite"),
        }),
        (DemoCategoryType.GridsAndData, new[]
        {
            new Link("DataGrid\n1M Rows", "grid-virtualization-1m"), new Link("Hierarchical\nTreeList", "grid-treelist-hierarchy"),
            new Link("OLAP\nPivotGrid", "data-pivotgrid"), new Link("Grid\nExporting", "grid-exporting"),
        }),
        (DemoCategoryType.EditorsAndInputs, new[]
        {
            new Link("Editors &\nValidation", "editors-fluent-validation"), new Link("Masked, Color\n& Calendar", "editors-parity-suite"),
            new Link("Buttons", "interactive-buttons"), new Link("Touch\nKeyboard", "interactive-virtualkeyboard"),
        }),
        (DemoCategoryType.NavigationAndLayout, new[]
        {
            new Link("Navigation &\nContainers", "navigation-containers-suite"), new Link("Breadcrumb, Wizard\n& Panorama", "navigation-layout-alerts-suite"),
            new Link("3D\nCarousel", "interactive-carousel"), new Link("Dialogs &\nOverlays", "navigation-forms-overlays-suite"),
        }),
        (DemoCategoryType.ChartsAndReporting, new[]
        {
            new Link("Financial\nCharts", "charts-financial-realtime"), new Link("Radial & Linear\nGauges", "gauges-radial-linear"),
            new Link("Executive\nDashboard", "dashboard-executive-bi"), new Link("Banded\nReports", "reporting-banded-invoices"),
        }),
        (DemoCategoryType.Productivity, new[]
        {
            new Link("Scheduler", "scheduler-appointments"), new Link("Gantt, Barcode\n& Kanban", "specialized-gantt-barcode-kanban"),
            new Link("Interactive\nDiagrams", "diagrams-node-link"), new Link("PDF, Rich Text\n& Spreadsheet", "documents-multiformat"),
        }),
        (DemoCategoryType.AIAndIntelligence, new[]
        {
            new Link("AI Copilot\nChat", "ai-copilot-assistant"), new Link("AI Prompt &\nCommands", "interactive-aiprompt"),
            new Link("Chat UI", "interactive-chat"), new Link("Smart\nPaste", "interactive-smartpaste"),
        }),
        (DemoCategoryType.IndustrialAndGeospatial, new[]
        {
            new Link("Parameter\nEditor", "industrial-parameter-editor"), new Link("Loading\nTable", "industrial-loading-table"),
            new Link("Map\nWorkspace", "geo-workspace"), new Link("Well Log\nViewer", "geo-well-log"),
        }),
        (DemoCategoryType.ThemingAndQuality, new[]
        {
            new Link("Design Tokens\n& Themes", "theming-design-tokens"), new Link("Style\nGallery", "theming-style-gallery"),
            new Link("Performance\nLab", "performance-laboratory"), new Link("WCAG 2.2\nAudit", "accessibility-center"), new Link("Regression\nMatrix", "qa-validation-suite"),
        }),
    };

    public static IEnumerable<(string Tab, IReadOnlyList<Link> Links)> Tabs => Map.Select(entry => (entry.Section.Title(), (IReadOnlyList<Link>)entry.Links));

    /// <summary>The demo opened when a tab is selected: the first shortcut of the tab, or null for tabs that only hold commands.</summary>
    public static string? LandingDemo(string tab) => Tabs.Where(entry => entry.Tab == tab).Select(entry => entry.Links[0].DemoId).FirstOrDefault();
}
