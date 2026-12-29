using System;
using System.Collections.Generic;
using System.Linq;
using EnterpriseUI.Core.Mvvm;
using EnterpriseUI.Navigation;
using EnterpriseUI.WinForms;
using EnterpriseUI.WinFormsDemo.Infrastructure;

namespace EnterpriseUI.WinFormsDemo.Controls;

/// <summary>The Demo Center ribbon: one tab per menu section with shortcuts to its demos, a Developer Tools tab, and a File button for the system backstage; built on the library ribbon.</summary>
public class EnterpriseRibbonControl : EnterpriseRibbonBarControl
{
    private static readonly Dictionary<DemoCategoryType, string> SectionGlyphs = new()
    {
        [DemoCategoryType.StartHere] = "\u2302", [DemoCategoryType.GridsAndData] = "\u25A6", [DemoCategoryType.EditorsAndInputs] = "\u270E",
        [DemoCategoryType.NavigationAndLayout] = "\u2630", [DemoCategoryType.ChartsAndReporting] = "\u25D4", [DemoCategoryType.Productivity] = "\u25A4",
        [DemoCategoryType.AIAndIntelligence] = "\u2726", [DemoCategoryType.IndustrialAndGeospatial] = "\u2316", [DemoCategoryType.ThemingAndQuality] = "\u25D0"
    };

    private readonly Dictionary<string, string> _tabGlyphs = new() { [DeveloperToolsTab] = "\u2699" };

    public const string DeveloperToolsTab = "Developer Tools";

    public event Action? BackstageClicked;
    public event Action<string>? TabChanged;

    public EnterpriseRibbonControl()
    {
        foreach (var section in DemoTaxonomy.Sections)
        {
            _tabGlyphs[section.Title] = SectionGlyphs.GetValueOrDefault(section.Section, "\u25B8");
            AddTab(section.Title);
        }
        QuickAccessItems.Add(new RibbonItem { Text = "File", Icon = "\u2630", ToolTip = "System backstage and diagnostics", Command = new RelayCommand(() => BackstageClicked?.Invoke()) });
        TabSelected += (_, e) => TabChanged?.Invoke(e.Tab.Title);
        RefreshRibbon();
    }

    private RibbonTab AddTab(string title)
    {
        var tab = new RibbonTab { Title = title };
        tab.Groups.Add(new RibbonGroup { Title = title });
        Tabs.Add(tab);
        return tab;
    }

    /// <summary>Adds (or rebinds) a ribbon button on a tab; unknown tabs are created.</summary>
    public void RegisterAction(string tab, string text, Action onClick)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tab);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentNullException.ThrowIfNull(onClick);
        var target = Tabs.FirstOrDefault(candidate => candidate.Title == tab) ?? AddTab(tab);
        var group = target.Groups[0];
        var command = new RelayCommand(onClick);
        var existing = group.Items.FirstOrDefault(item => item.Text == text);
        if (existing != null) existing.Command = command;
        else group.Items.Add(new RibbonItem { Text = text, Icon = _tabGlyphs.GetValueOrDefault(tab, "\u25B8"), Command = command, ToolTip = text.Replace('\n', ' ') });
        RefreshRibbon();
    }
}
