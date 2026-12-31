using System;

namespace EnterpriseUI.WinFormsDemo.Infrastructure;

/// <summary>Lets a demo page ask the Demo Center to open another demo.</summary>
public sealed class DemoNavigationManager
{
    private static readonly Lazy<DemoNavigationManager> _instance = new(() => new DemoNavigationManager());
    public static DemoNavigationManager Instance => _instance.Value;

    public event Action<DemoItem>? DemoSelected;

    public void NavigateTo(DemoItem item) => DemoSelected?.Invoke(item);
}
