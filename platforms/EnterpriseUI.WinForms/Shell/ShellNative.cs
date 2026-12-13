using System.Runtime.InteropServices;

namespace EnterpriseUI.WinForms;

internal static class ShellNative
{
    public const int WmNcCalcSize = 0x83, WmNcHitTest = 0x84, WmNcPaint = 0x85, WmNcActivate = 0x86, WmNcLButtonDown = 0xA1, WmSysCommand = 0x112;
    public const int HtClient = 1, HtCaption = 2, HtLeft = 10, HtRight = 11, HtTop = 12, HtTopLeft = 13, HtTopRight = 14, HtBottom = 15, HtBottomLeft = 16, HtBottomRight = 17, HtTransparent = -1;
    private const int SmCxSizeFrame = 32, SmCxPaddedBorder = 92;
    private const int DwmUseImmersiveDarkMode = 20, DwmWindowCornerPreference = 33;

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr GetWindowDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] private static extern IntPtr GetSystemMenu(IntPtr hwnd, bool revert);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr parameters);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr hwnd, int index);

    private const int GwlExStyle = -20, WsExLayoutRtl = 0x400000;

    /// <summary>True when the control must mirror its own painting: RightToLeft is Yes and the system is not already mirroring its window (WS_EX_LAYOUTRTL).</summary>
    public static bool IsRtl(Control control)
    {
        if (!Rtl.On(control)) return false;
        if (control.IsHandleCreated) return (GetWindowLong(control.Handle, GwlExStyle) & WsExLayoutRtl) == 0;
        return control is not Form { RightToLeftLayout: true };
    }

    public static RightToLeft Direction(Control control) => IsRtl(control) ? RightToLeft.Yes : RightToLeft.No;

    /// <summary>Thickness of the invisible sizing frame a maximized window extends beyond the screen.</summary>
    public static int MaximizedOverhang(uint dpi)
    {
        try
        {
            return GetSystemMetricsForDpi(SmCxSizeFrame, dpi) + GetSystemMetricsForDpi(SmCxPaddedBorder, dpi);
        }
        catch (EntryPointNotFoundException)
        {
            return GetSystemMetrics(SmCxSizeFrame) + GetSystemMetrics(SmCxPaddedBorder);
        }
    }

    /// <summary>The control that currently owns the keyboard focus, if it is one of this process's controls.</summary>
    public static Control? FocusedControl() => Control.FromHandle(GetFocus());

    public static Point PointFromLParam(IntPtr lParam)
    {
        var value = lParam.ToInt64();
        return new Point(unchecked((short)(value & 0xFFFF)), unchecked((short)((value >> 16) & 0xFFFF)));
    }

    public static Graphics? WindowGraphics(IntPtr hwnd, out IntPtr dc)
    {
        dc = GetWindowDC(hwnd);
        return dc == IntPtr.Zero ? null : Graphics.FromHdc(dc);
    }

    public static void ReleaseWindowGraphics(IntPtr hwnd, IntPtr dc) => _ = ReleaseDC(hwnd, dc);

    /// <summary>Dark title and rounded corners; best effort, silently ignored on systems without them.</summary>
    public static void ApplyWindowEffects(IntPtr hwnd, bool dark, bool rounded)
    {
        try
        {
            var darkValue = dark ? 1 : 0;
            _ = DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref darkValue, sizeof(int));
            var corner = rounded ? 2 : 1;
            _ = DwmSetWindowAttribute(hwnd, DwmWindowCornerPreference, ref corner, sizeof(int));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
        }
    }

    /// <summary>Starts the system move loop, as if the caption had been pressed.</summary>
    public static void BeginCaptionDrag(IntPtr hwnd)
    {
        ReleaseCapture();
        SendMessage(hwnd, WmNcLButtonDown, (IntPtr)HtCaption, IntPtr.Zero);
    }

    /// <summary>Opens the window's system menu at a screen point and runs the chosen command.</summary>
    public static void ShowSystemMenu(IntPtr hwnd, Point screen, bool rightAlign = false)
    {
        var menu = GetSystemMenu(hwnd, false);
        if (menu == IntPtr.Zero) return;
        const uint ReturnCommand = 0x100, RightAlign = 0x8;
        var command = TrackPopupMenuEx(menu, ReturnCommand | (rightAlign ? RightAlign : 0), screen.X, screen.Y, hwnd, IntPtr.Zero);
        if (command != 0) PostMessage(hwnd, WmSysCommand, (IntPtr)command, IntPtr.Zero);
    }
}

/// <summary>Accessible parent of painted shell elements; children are created on demand from the owner's current layout.</summary>
internal sealed class ShellContainerAccessibleObject : Control.ControlAccessibleObject
{
    private readonly AccessibleRole _role;
    private readonly Func<int> _count;
    private readonly Func<int, AccessibleObject?> _child;
    private readonly Func<int> _focused;

    public ShellContainerAccessibleObject(Control owner, AccessibleRole role, Func<int> count, Func<int, AccessibleObject?> child, Func<int> focused) : base(owner)
    {
        _role = role;
        _count = count;
        _child = child;
        _focused = focused;
    }

    public override AccessibleRole Role => _role;
    public override int GetChildCount() => _count();
    public override AccessibleObject? GetChild(int index) => index < 0 || index >= _count() ? null : _child(index);

    public override AccessibleObject? GetFocused()
    {
        var index = _focused();
        return Owner.Focused && index >= 0 ? GetChild(index) : null;
    }
}

/// <summary>Accessible object for one painted element such as a caption button, tab or status panel.</summary>
internal sealed class ShellItemAccessibleObject : AccessibleObject
{
    private readonly Control _owner;
    private readonly AccessibleObject _parent;
    private readonly AccessibleRole _role;
    private readonly Func<string?> _name;
    private readonly Func<Rectangle> _bounds;
    private readonly Func<AccessibleStates> _state;
    private readonly string? _action;
    private readonly Action? _invoke;
    private readonly Action? _select;
    private readonly Func<string?>? _value;

    public ShellItemAccessibleObject(Control owner, AccessibleObject parent, AccessibleRole role, Func<string?> name, Func<Rectangle> bounds, Func<AccessibleStates> state, string? action = null, Action? invoke = null, Action? select = null, Func<string?>? value = null)
    {
        _owner = owner;
        _parent = parent;
        _role = role;
        _name = name;
        _bounds = bounds;
        _state = state;
        _action = action;
        _invoke = invoke;
        _select = select;
        _value = value;
    }

    public override AccessibleObject? Parent => _parent;
    public override AccessibleRole Role => _role;
    public override string? Name { get => _name(); set { } }
    public override string? Value { get => _value != null ? _value() : _name(); set { } }
    public override string? DefaultAction => _action;

    public override Rectangle Bounds
    {
        get
        {
            var bounds = _bounds();
            return bounds.IsEmpty ? Rectangle.Empty : _owner.RectangleToScreen(bounds);
        }
    }

    public override AccessibleStates State
    {
        get
        {
            var state = _state();
            if (!_owner.Enabled) state |= AccessibleStates.Unavailable;
            if (!_owner.ClientRectangle.IntersectsWith(_bounds())) state |= AccessibleStates.Offscreen;
            return state;
        }
    }

    public override void DoDefaultAction()
    {
        if (_owner.Enabled) _invoke?.Invoke();
    }

    public override void Select(AccessibleSelection flags)
    {
        if (flags.HasFlag(AccessibleSelection.TakeFocus)) _owner.Focus();
        if (flags.HasFlag(AccessibleSelection.TakeFocus) || flags.HasFlag(AccessibleSelection.TakeSelection)) _select?.Invoke();
    }
}
