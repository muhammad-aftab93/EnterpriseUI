using System.Drawing;
using System.Security;
using Microsoft.Win32;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Theming;

namespace EnterpriseUI.WinForms;

/// <summary>
/// Follows the Windows app light/dark mode and accent color. Call <see cref="Enable"/> once at startup from the UI thread;
/// the theme manager then switches to the matching light or dark variant of the current family and applies the accent.
/// </summary>
public static class WindowsThemeSync
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string DwmKey = @"Software\Microsoft\Windows\DWM";

    private static SynchronizationContext? _context;
    private static bool _followMode;
    private static bool _followAccent;
    private static bool _enabled;

    public static bool IsEnabled => _enabled;

    /// <summary>True when Windows is set to dark mode for apps; false on light mode or when the setting is unavailable.</summary>
    public static bool IsAppsDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>The Windows accent color, or null when the system does not expose one.</summary>
    public static Color? GetAccentColor()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(DwmKey);
            if (key?.GetValue("AccentColor") is not int abgr) return null;
            return Color.FromArgb(abgr & 0xFF, (abgr >> 8) & 0xFF, (abgr >> 16) & 0xFF);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>Starts following the system; applies the current settings immediately. Windows high contrast is left to the controls, which read the system colors.</summary>
    public static void Enable(bool followDarkMode = true, bool followAccent = false)
    {
        _context = SynchronizationContext.Current;
        _followMode = followDarkMode;
        _followAccent = followAccent;
        if (!_enabled)
        {
            SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
            _enabled = true;
        }
        ApplyNow();
    }

    public static void Disable()
    {
        if (!_enabled) return;
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        _enabled = false;
    }

    /// <summary>Applies the current Windows mode and accent to <see cref="ThemeManager.Instance"/> without waiting for a change.</summary>
    public static void ApplyNow()
    {
        var manager = ThemeManager.Instance;
        if (_followMode && manager.BaseTheme.Type != ThemeType.HighContrast)
        {
            var wanted = IsAppsDarkMode() ? ColorScheme.Dark : ColorScheme.Light;
            if (manager.BaseTheme.Scheme != wanted) manager.SetColorScheme(wanted);
        }

        if (_followAccent && GetAccentColor() is { } accent) manager.SetAccent($"#{accent.R:x2}{accent.G:x2}{accent.B:x2}");
    }

    private static void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Color)) return;
        var context = _context;
        if (context != null) context.Post(_ => ApplyNow(), null);
        else ApplyNow();
    }
}
