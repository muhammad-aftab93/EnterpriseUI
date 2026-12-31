using EnterpriseUI.WinFormsDemo.Controls;
using EnterpriseUI.WinFormsDemo.Infrastructure;

namespace EnterpriseUI.WinFormsDemo;

public partial class MainForm
{
    private void RegisterRibbonActions()
    {
        foreach (var (tab, links) in DemoRibbonMap.Tabs)
        {
            foreach (var link in links)
            {
                var demoId = link.DemoId;
                _ribbon.RegisterAction(tab, link.Text, () => LoadDemo(DemoMetadataRegistry.GetById(demoId)));
            }
        }

        const string tools = EnterpriseRibbonControl.DeveloperToolsTab;
        _ribbon.RegisterAction(tools, "Control Spy", ShowControlSpy);
        _ribbon.RegisterAction(tools, "Element\nHierarchy", ShowElementHierarchyEditor);
        _ribbon.RegisterAction(tools, "Form\nConverter", ShowFormConverter);
        _ribbon.RegisterAction(tools, "Shape\nEditor", ShowShapeEditor);
        _ribbon.RegisterAction(tools, "Style\nBuilder", ShowVisualStyleBuilder);
        _ribbon.RegisterAction(tools, "Color\nPicker", ShowColorPicker);
        _ribbon.RegisterAction(tools, "Image\nViewer", ShowImageViewer);
        _ribbon.RegisterAction(tools, "Message &\nZIP Demo", ShowMessageAndZipDemo);
    }
}