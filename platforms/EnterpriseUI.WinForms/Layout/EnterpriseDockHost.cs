using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Text.Json;
using EnterpriseUI.Layout;

namespace EnterpriseUI.WinForms;

public sealed class EnterpriseDockPanelEventArgs : CancelEventArgs
{
    public EnterpriseDockPanelEventArgs(EnterpriseDockPanelControl panel) => Panel = panel;

    public EnterpriseDockPanelControl Panel { get; }
}

/// <summary>A tool window or document of an <see cref="EnterpriseDockHost"/>; add the content controls to it like to any panel.</summary>
[DefaultProperty(nameof(Title))]
[Designer("System.Windows.Forms.Design.ParentControlDesigner, System.Design", typeof(System.ComponentModel.Design.IDesigner))]
[ToolboxItem(true)]
public class EnterpriseDockPanelControl : EnterpriseContainerBase
{
    private DockPosition _position = DockPosition.Left;

    public EnterpriseDockPanelControl() : this("Panel")
    {
    }

    public EnterpriseDockPanelControl(string title)
    {
        Model = new DockPanel { Title = title };
        base.Text = title;
        Size = new Size(240, 200);
        Padding = new Padding(4);
    }

    [Browsable(false)]
    public DockPanel Model { get; }

    [Browsable(false)]
    public EnterpriseDockHost? Host { get; internal set; }

    [Category("Docking")]
    [DefaultValue("Panel")]
    public string Title
    {
        get => Model.Title;
        set
        {
            Model.Title = value ?? string.Empty;
            base.Text = Model.Title;
            Host?.RefreshChrome();
        }
    }

    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    public override string Text { get => Title; set => Title = value; }

    [Category("Docking")]
    [DefaultValue(DockPosition.Left)]
    public DockPosition Position
    {
        get => _position;
        set
        {
            if (Host is not null) Host.DockTo(this, value);
            else _position = Model.Position = value;
        }
    }

    internal void SetPositionCore(DockPosition value)
    {
        _position = value;
        Model.Position = value;
    }

    /// <summary>Side an auto-hidden panel slides in from.</summary>
    [Category("Docking")]
    [DefaultValue(DockPosition.Left)]
    public DockPosition AutoHideSide { get; set; } = DockPosition.Left;

    [Category("Docking")]
    [DefaultValue(true)]
    public bool CanClose { get => Model.CanClose; set => Model.CanClose = value; }

    [Category("Docking")]
    [DefaultValue(true)]
    public bool CanFloat { get => Model.CanFloat; set => Model.CanFloat = value; }

    /// <summary>True while the panel is docked, auto-hidden or floating and not closed.</summary>
    [Browsable(false)]
    public bool IsOpen => Model.IsVisible;
}

internal sealed class EnterpriseFloatingDockWindow : Form
{
    public EnterpriseFloatingDockWindow(EnterpriseDockPanelControl panel, EnterpriseDockHost host)
    {
        Panel = panel;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Text = panel.Title;
        var scale = panel.DeviceDpi / 96f;
        ClientSize = new Size(Math.Max((int)(220 * scale), panel.Width), Math.Max((int)(160 * scale), panel.Height));
        KeyPreview = true;
        Host = host;
    }

    public EnterpriseDockPanelControl Panel { get; }
    public EnterpriseDockHost Host { get; }
    public bool Redocking { get; set; }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (Redocking || e.CloseReason == CloseReason.FormOwnerClosing || e.CloseReason == CloseReason.ApplicationExitCall) return;
        e.Cancel = !Host.ClosePanelFromFloat(Panel);
    }
}

/// <summary>Docking surface: tool windows on the four sides and a tabbed document area, with splitters, tab strips, auto-hide, floating windows, a panel menu and layout save and restore.</summary>
[DefaultEvent(nameof(LayoutChanged))]
[ToolboxItem(true)]
public class EnterpriseDockHost : EnterpriseContainerBase
{
    private sealed class Zone : EnterpriseControlBase
    {
        private readonly EnterpriseDockHost _host;
        private readonly List<(EnterpriseDockPanelControl Panel, Rectangle Bounds)> _tabs = new();
        private Rectangle _closeBtn, _pinBtn, _menuBtn;
        private int _hotTab = -1;
        private int _hotButton;

        public Zone(EnterpriseDockHost host, DockPosition position)
        {
            _host = host;
            Position = position;
        }

        public DockPosition Position { get; }
        public List<EnterpriseDockPanelControl> Panels { get; } = new();
        public EnterpriseDockPanelControl? Active { get; set; }
        public bool IsDocument => Position == DockPosition.Document;
        public bool IsOverlay { get; set; }

        private int CaptionHeight => IsDocument ? 0 : S(26);
        private int TabStripHeight => IsDocument ? S(30) : Panels.Count > 1 ? S(26) : 0;
        private bool TabsOnTop => IsDocument;
        private bool Rtl => RightToLeft == RightToLeft.Yes;

        private Rectangle Mirror(Rectangle r) => Rtl ? new Rectangle(Width - r.Right, r.Y, r.Width, r.Height) : r;

        private Rectangle TabCloseBounds(Rectangle tab) => Rtl ? new Rectangle(tab.X + S(2), tab.Y, S(22), tab.Height) : new Rectangle(tab.Right - S(24), tab.Y, S(22), tab.Height);

        protected override void OnRightToLeftChanged(EventArgs e)
        {
            base.OnRightToLeftChanged(e);
            LayoutChrome();
            Invalidate();
        }

        public Rectangle ContentBounds
        {
            get
            {
                var top = CaptionHeight + (TabsOnTop ? TabStripHeight : 0);
                var bottom = TabsOnTop ? 0 : TabStripHeight;
                return new Rectangle(1, top + 1, Math.Max(0, Width - 2), Math.Max(0, Height - top - bottom - 2));
            }
        }

        public void Sync()
        {
            if (Active is null || !Panels.Contains(Active)) Active = Panels.FirstOrDefault();
            foreach (var panel in Panels)
            {
                if (panel.Parent != this) panel.Parent = this;
                panel.Dock = DockStyle.None;
                panel.Visible = panel == Active;
            }

            if (Active is not null)
            {
                Active.Bounds = ContentBounds;
                Active.BringToFront();
            }

            LayoutChrome();
            Invalidate();
        }

        private void LayoutChrome()
        {
            _tabs.Clear();
            var x = S(2);
            var y = TabsOnTop ? CaptionHeight : Height - TabStripHeight;
            var chromeButtons = S(22);
            foreach (var panel in Panels)
            {
                if (TabStripHeight == 0) break;
                var width = Math.Min(Chrome.MeasureText(panel.Title, BoldFont) + S(IsDocument ? 44 : 28), Math.Max(S(60), (Width - S(8)) / Math.Max(1, Panels.Count)));
                _tabs.Add((panel, Mirror(new Rectangle(x, y, width, TabStripHeight))));
                x += width;
            }

            var right = Width - S(4);
            _closeBtn = _pinBtn = _menuBtn = Rectangle.Empty;
            if (CaptionHeight > 0)
            {
                if (Active?.CanClose == true) { right -= chromeButtons; _closeBtn = Mirror(new Rectangle(right, (CaptionHeight - chromeButtons) / 2 + 1, chromeButtons, chromeButtons)); }
                right -= chromeButtons;
                _pinBtn = Mirror(new Rectangle(right, (CaptionHeight - chromeButtons) / 2 + 1, chromeButtons, chromeButtons));
                right -= chromeButtons;
                _menuBtn = Mirror(new Rectangle(right, (CaptionHeight - chromeButtons) / 2 + 1, chromeButtons, chromeButtons));
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Active is not null) Active.Bounds = ContentBounds;
            LayoutChrome();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var tab = _tabs.FindIndex(t => t.Bounds.Contains(e.Location));
            var button = _closeBtn.Contains(e.Location) ? 1 : _pinBtn.Contains(e.Location) ? 2 : _menuBtn.Contains(e.Location) ? 3 : 0;
            if (tab == _hotTab && button == _hotButton) return;
            _hotTab = tab;
            _hotButton = button;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hotTab = -1;
            _hotButton = 0;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var tabIndex = _tabs.FindIndex(t => t.Bounds.Contains(e.Location));
            if (!ContainsFocus) Focus();
            if (tabIndex >= 0)
            {
                var (panel, bounds) = _tabs[tabIndex];
                if (e.Button == MouseButtons.Middle && panel.CanClose) { _host.ClosePanel(panel); return; }
                if (e.Button == MouseButtons.Right) { Active = panel; Sync(); _host.ShowPanelMenu(panel, this, e.Location); return; }
                if (IsDocument && panel.CanClose && TabCloseBounds(bounds).Contains(e.Location)) { _host.ClosePanel(panel); return; }
                SelectPanel(panel);
                return;
            }

            if (Active is null || e.Button != MouseButtons.Left && e.Button != MouseButtons.Right) return;
            if (_closeBtn.Contains(e.Location)) _host.ClosePanel(Active);
            else if (_pinBtn.Contains(e.Location)) _host.ToggleAutoHide(Active);
            else if (_menuBtn.Contains(e.Location) || e.Button == MouseButtons.Right && e.Y < CaptionHeight) _host.ShowPanelMenu(Active, this, e.Location);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (Active is not null && !IsDocument && e.Y < CaptionHeight && !_closeBtn.Contains(e.Location) && !_pinBtn.Contains(e.Location) && !_menuBtn.Contains(e.Location))
                _host.ToggleFloat(Active);
        }

        public void SelectPanel(EnterpriseDockPanelControl panel)
        {
            if (!Panels.Contains(panel)) return;
            Active = panel;
            Sync();
            _host.OnActivePanelChanged(panel);
            if (_tabs.Count > 0 && IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Selection, Panels.IndexOf(panel));
        }

        public void FocusContent()
        {
            if (Active is null || !Active.SelectNextControl(null, true, true, true, false)) Focus();
        }

        private void CycleTab(int step)
        {
            var index = Active is null ? 0 : Panels.IndexOf(Active);
            SelectPanel(Panels[(index + step + Panels.Count) % Panels.Count]);
        }

        private Point MenuLocation()
        {
            var tab = _tabs.FirstOrDefault(t => t.Panel == Active).Bounds;
            var anchor = tab != Rectangle.Empty ? tab : _menuBtn;
            return Rtl ? new Point(anchor.Right, anchor.Bottom) : new Point(anchor.X, anchor.Bottom);
        }

        private bool TryResize(Keys arrow)
        {
            if (IsDocument || IsOverlay) return false;
            // Logical Left/Right zones sit on the opposite physical edge under RTL, so the arrows swap.
            var growLeft = Rtl ? Keys.Left : Keys.Right;
            var growRight = Rtl ? Keys.Right : Keys.Left;
            var grow = Position switch { DockPosition.Left => growLeft, DockPosition.Right => growRight, DockPosition.Top => Keys.Down, _ => Keys.Up };
            var shrink = Position switch { DockPosition.Left => growRight, DockPosition.Right => growLeft, DockPosition.Top => Keys.Up, _ => Keys.Down };
            var step = arrow == grow ? 20 : arrow == shrink ? -20 : 0;
            if (step == 0) return false;
            _host.NudgeSize(Position, step);
            return true;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var active = Active;
            if (active is not null && ContainsFocus)
            {
                if ((keyData & (Keys.Alt | Keys.Shift | Keys.Control)) == (Keys.Alt | Keys.Shift) && ((keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down) && TryResize(keyData & Keys.KeyCode)) return true;
                switch (keyData)
                {
                    case Keys.Control | Keys.Tab when Panels.Count > 1: CycleTab(1); return true;
                    case Keys.Control | Keys.Shift | Keys.Tab when Panels.Count > 1: CycleTab(-1); return true;
                    case Keys.Control | Keys.F4 when active.CanClose: _host.ClosePanel(active); return true;
                    case Keys.Control | Keys.Shift | Keys.P when !IsDocument: _host.ToggleAutoHide(active); return true;
                    case Keys.Escape when IsOverlay: _host.BeginInvoke(new Action(_host.DismissOverlay)); return true;
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override bool IsInputKey(Keys keyData) =>
            (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.Enter or Keys.Space or Keys.Delete or Keys.Apps || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var active = Active;
            if (active is null || e.Alt || e.Control) return;
            var index = Math.Max(0, Panels.IndexOf(active));
            var key = Rtl ? e.KeyCode switch { Keys.Left => Keys.Right, Keys.Right => Keys.Left, _ => e.KeyCode } : e.KeyCode;
            switch (key)
            {
                case Keys.Left or Keys.Up: SelectPanel(Panels[Math.Max(0, index - 1)]); break;
                case Keys.Right or Keys.Down: SelectPanel(Panels[Math.Min(Panels.Count - 1, index + 1)]); break;
                case Keys.Home: SelectPanel(Panels[0]); break;
                case Keys.End: SelectPanel(Panels[Panels.Count - 1]); break;
                case Keys.Enter or Keys.Space: _host.OnActivePanelChanged(active); FocusContent(); break;
                case Keys.Delete when active.CanClose: _host.ClosePanel(active); break;
                case Keys.Apps: _host.ShowPanelMenu(active, this, MenuLocation()); break;
                case Keys.F10 when e.Shift: _host.ShowPanelMenu(active, this, MenuLocation()); break;
                default: return;
            }

            e.Handled = true;
        }

        protected override AccessibleObject CreateAccessibilityInstance() => new ZoneAccessible(this);

        private string ZoneName => IsDocument ? "Documents" : Panels.Count > 1 ? Position + " tool windows" : Active?.Title ?? Position.ToString();

        private List<AccessibleObject> BuildAccessibleChildren(AccessibleObject parent)
        {
            var list = new List<AccessibleObject>();
            foreach (var (panel, _) in _tabs) list.Add(new TabAccessible(this, panel, parent));
            if (_menuBtn != Rectangle.Empty) list.Add(new ButtonAccessible(this, 3, parent));
            if (_pinBtn != Rectangle.Empty) list.Add(new ButtonAccessible(this, 2, parent));
            if (_closeBtn != Rectangle.Empty) list.Add(new ButtonAccessible(this, 1, parent));
            if (Active is not null && Active.Visible) list.Add(Active.AccessibilityObject);
            return list;
        }

        private sealed class ZoneAccessible : ControlAccessibleObject
        {
            private readonly Zone _zone;

            public ZoneAccessible(Zone owner) : base(owner) => _zone = owner;

            public override string? Name { get => _zone.ZoneName; set { } }
            public override AccessibleRole Role => _zone.IsDocument || _zone.Panels.Count > 1 ? AccessibleRole.PageTabList : AccessibleRole.Pane;
            public override string? Description => _zone.IsDocument || _zone.IsOverlay ? null : "Press Alt+Shift+Arrow keys to resize this panel area.";
            public override int GetChildCount() => _zone.BuildAccessibleChildren(this).Count;

            public override AccessibleObject? GetChild(int index)
            {
                var children = _zone.BuildAccessibleChildren(this);
                return index >= 0 && index < children.Count ? children[index] : null;
            }
        }

        private sealed class TabAccessible : AccessibleObject
        {
            private readonly Zone _zone;
            private readonly EnterpriseDockPanelControl _panel;
            private readonly AccessibleObject _parent;

            public TabAccessible(Zone zone, EnterpriseDockPanelControl panel, AccessibleObject parent)
            {
                _zone = zone;
                _panel = panel;
                _parent = parent;
            }

            public override string? Name { get => _panel.Title; set { } }
            public override AccessibleRole Role => AccessibleRole.PageTab;
            public override AccessibleObject? Parent => _parent;
            public override string? DefaultAction => "Switch";
            public override Rectangle Bounds => _zone.RectangleToScreen(_zone._tabs.FirstOrDefault(t => t.Panel == _panel).Bounds);
            public override AccessibleStates State => AccessibleStates.Selectable | AccessibleStates.Focusable | (_zone.Active == _panel ? AccessibleStates.Selected : AccessibleStates.None);
            public override void DoDefaultAction() => _zone.SelectPanel(_panel);
        }

        private sealed class ButtonAccessible : AccessibleObject
        {
            private readonly Zone _zone;
            private readonly int _id;
            private readonly AccessibleObject _parent;

            public ButtonAccessible(Zone zone, int id, AccessibleObject parent)
            {
                _zone = zone;
                _id = id;
                _parent = parent;
            }

            private Rectangle Area => _id == 1 ? _zone._closeBtn : _id == 2 ? _zone._pinBtn : _zone._menuBtn;

            public override string? Name { get => _id == 1 ? "Close" : _id == 2 ? (_zone._host.IsAutoHidden(_zone.Active) ? "Dock" : "Auto hide") : "Panel menu"; set { } }
            public override AccessibleRole Role => AccessibleRole.PushButton;
            public override AccessibleObject? Parent => _parent;
            public override string? DefaultAction => "Press";
            public override Rectangle Bounds => _zone.RectangleToScreen(Area);

            public override void DoDefaultAction()
            {
                var active = _zone.Active;
                if (active is null) return;
                if (_id == 1) _zone._host.ClosePanel(active);
                else if (_id == 2) _zone._host.ToggleAutoHide(active);
                else _zone._host.ShowPanelMenu(active, _zone, _zone.MenuLocation());
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var c = Colors;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(c.Surface);
            using (var border = new Pen(c.Border)) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            if (CaptionHeight > 0)
            {
                var focused = ContainsFocus || _host.ActivePanel == Active;
                var captionRect = new Rectangle(1, 1, Width - 2, CaptionHeight);
                using (var brush = new SolidBrush(focused ? Chrome.Blend(c.Header, c.Primary, 0.18) : c.Header)) g.FillRectangle(brush, captionRect);
                var titleBounds = Rtl
                    ? new Rectangle(_menuBtn.Right + S(4), 1, Math.Max(0, Width - S(8) - _menuBtn.Right - S(4)), CaptionHeight)
                    : new Rectangle(S(8), 1, Math.Max(0, _menuBtn.X - S(12)), CaptionHeight);
                Chrome.DrawText(g, Active?.Title ?? string.Empty, BoldFont, titleBounds, c.Text, rightToLeft: RightToLeft);
                DrawButton(g, _menuBtn, 3, ChevronDirection.Down);
                DrawButton(g, _pinBtn, 2, null);
                DrawButton(g, _closeBtn, 1, null);
            }

            foreach (var (panel, bounds) in _tabs)
            {
                var selected = panel == Active;
                var hot = _tabs.IndexOf((panel, bounds)) == _hotTab;
                var rect = TabsOnTop ? new Rectangle(bounds.X, bounds.Y + S(3), bounds.Width, bounds.Height - S(3)) : new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height - S(3));
                if (selected)
                {
                    using var brush = new SolidBrush(c.Surface);
                    g.FillRectangle(brush, rect);
                    using var accent = new SolidBrush(c.Primary);
                    g.FillRectangle(accent, rect.X, TabsOnTop ? rect.Y : rect.Bottom - S(2), rect.Width, S(2));
                }
                else if (hot)
                {
                    Chrome.FillRounded(g, Rectangle.Inflate(rect, -S(2), -S(2)), c.HoverBack, Chrome.Radius);
                }

                var textWidth = IsDocument && panel.CanClose ? rect.Width - S(26) : rect.Width;
                var titleWidth = Math.Max(0, textWidth - S(10));
                var titleRect = new Rectangle(Rtl ? rect.Right - S(8) - titleWidth : rect.X + S(8), rect.Y, titleWidth, rect.Height);
                Chrome.DrawText(g, panel.Title, selected ? BoldFont : Font, titleRect, selected ? c.Text : c.Muted, rightToLeft: RightToLeft);
                if (IsDocument && panel.CanClose && (selected || hot))
                {
                    var x = new Rectangle(Rtl ? rect.X + S(6) : rect.Right - S(24), rect.Y + (rect.Height - S(18)) / 2, S(18), S(18));
                    DrawCross(g, x, c.Muted);
                }
            }

            if (TabStripHeight > 0)
            {
                using var pen = new Pen(c.Border);
                var line = TabsOnTop ? CaptionHeight + TabStripHeight - 1 : Height - TabStripHeight;
                g.DrawLine(pen, 1, line, Width - 2, line);
            }

            if (Focused && ShowFocusCues)
            {
                var ring = _tabs.Count > 0 && Active is not null ? _tabs.FirstOrDefault(t => t.Panel == Active).Bounds : new Rectangle(1, 1, Width - 2, CaptionHeight);
                if (ring.Width > 0 && ring.Height > 0) Chrome.DrawFocusRing(g, Rectangle.Inflate(ring, -S(1), -S(1)), c);
            }
        }

        private void DrawButton(Graphics g, Rectangle bounds, int id, ChevronDirection? chevron)
        {
            if (bounds == Rectangle.Empty) return;
            var c = Colors;
            if (_hotButton == id) Chrome.FillRounded(g, bounds, c.HoverBack, Chrome.Radius);
            if (chevron is { } direction) { Chrome.DrawChevron(g, bounds, direction, c.Muted); return; }
            if (id == 1) { DrawCross(g, bounds, c.Muted); return; }
            using var pen = new Pen(c.Muted, Math.Max(1.4f, S(1.4))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var cx = bounds.X + bounds.Width / 2f;
            var cy = bounds.Y + bounds.Height / 2f;
            var r = bounds.Width / 5f;
            if (_host.IsAutoHidden(Active)) { g.DrawLine(pen, cx - r, cy, cx + r, cy); g.DrawLine(pen, cx, cy - r, cx, cy + r); g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2); }
            else { g.DrawLine(pen, cx - r, cy - r, cx + r, cy - r); g.DrawLine(pen, cx, cy - r, cx, cy + r * 1.2f); g.DrawLine(pen, cx - r, cy + r * 0.4f, cx + r, cy + r * 0.4f); }
        }

        private void DrawCross(Graphics g, Rectangle bounds, Color color)
        {
            using var pen = new Pen(color, Math.Max(1.4f, S(1.4))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var cx = bounds.X + bounds.Width / 2f;
            var cy = bounds.Y + bounds.Height / 2f;
            var r = bounds.Width / 5f;
            g.DrawLine(pen, cx - r, cy - r, cx + r, cy + r);
            g.DrawLine(pen, cx - r, cy + r, cx + r, cy - r);
        }
    }

    private const int SplitterSize = 5;
    private readonly Dictionary<DockPosition, Zone> _zones = new();
    private readonly List<EnterpriseDockPanelControl> _panels = new();
    private readonly Dictionary<DockPosition, int> _sizes = new()
    {
        [DockPosition.Left] = 260, [DockPosition.Right] = 260, [DockPosition.Top] = 180, [DockPosition.Bottom] = 180
    };
    private readonly Dictionary<EnterpriseDockPanelControl, EnterpriseFloatingDockWindow> _floating = new();
    private readonly Dictionary<EnterpriseDockPanelControl, DockPosition> _lastDocked = new();
    private readonly List<(DockPosition Side, EnterpriseDockPanelControl Panel, Rectangle Bounds)> _stripTabs = new();
    private readonly List<(DockPosition Position, Rectangle Bounds)> _splitters = new();
    private Zone? _overlay;
    private IDisposable? _overlayFilter;
    private DockPosition? _dragging;
    private DockPosition? _hotSplitter;
    private EnterpriseDockPanelControl? _active;
    private bool _suspend;
    private int _stripFocus;

    public EnterpriseDockHost()
    {
        Model = new EnterpriseDockManager();
        foreach (var position in new[] { DockPosition.Left, DockPosition.Right, DockPosition.Top, DockPosition.Bottom, DockPosition.Document })
        {
            var zone = new Zone(this, position) { Visible = false };
            _zones[position] = zone;
            Controls.Add(zone);
        }

        Size = new Size(640, 420);
        SetStyle(ControlStyles.Selectable, true);
        TabStop = false;
        AccessibleRole = AccessibleRole.Pane;
        AccessibleName = "Dock host";
    }

    [Browsable(false)]
    public EnterpriseDockManager Model { get; }

    [Browsable(false)]
    public IReadOnlyList<EnterpriseDockPanelControl> Panels => _panels;

    [Browsable(false)]
    public EnterpriseDockPanelControl? ActivePanel => _active;

    public event EventHandler? LayoutChanged;
    public event EventHandler<EnterpriseDockPanelEventArgs>? PanelClosing;
    public event EventHandler<EnterpriseDockPanelEventArgs>? PanelClosed;
    public event EventHandler<EnterpriseDockPanelEventArgs>? ActivePanelChanged;

    // ---- panel management ----

    public EnterpriseDockPanelControl AddPanel(string title, DockPosition position, int size = 0)
    {
        var panel = new EnterpriseDockPanelControl(title);
        AddPanel(panel, position, size);
        return panel;
    }

    public void AddPanel(EnterpriseDockPanelControl panel, DockPosition position, int size = 0)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (!_panels.Contains(panel))
        {
            _panels.Add(panel);
            panel.Host = this;
            Model.Panels.Add(panel.Model);
        }

        if (size > 0 && _sizes.ContainsKey(position)) _sizes[position] = size;
        DockTo(panel, position);
    }

    /// <summary>Docks (or re-docks) a panel to a side, the document area, a floating window or the auto-hide strip.</summary>
    public void DockTo(EnterpriseDockPanelControl panel, DockPosition position)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (!_panels.Contains(panel)) { AddPanel(panel, position); return; }
        DetachFromZone(panel);
        CloseOverlay();
        if (_floating.TryGetValue(panel, out var window)) { window.Redocking = true; panel.Parent = null; window.Close(); window.Dispose(); _floating.Remove(panel); }

        panel.SetPositionCore(position);
        panel.Model.IsVisible = true;
        Model.Dock(panel.Model, position);
        switch (position)
        {
            case DockPosition.Floating:
                Float(panel);
                return;
            case DockPosition.AutoHide:
                if (panel.AutoHideSide is DockPosition.Document or DockPosition.Floating or DockPosition.AutoHide) panel.AutoHideSide = DockPosition.Left;
                break;
            default:
                _lastDocked[panel] = position;
                var zone = _zones[position];
                if (!zone.Panels.Contains(panel)) zone.Panels.Add(panel);
                zone.Active = panel;
                break;
        }

        _active = panel;
        Relayout();
        RaiseLayoutChanged();
    }

    public void ToggleAutoHide(EnterpriseDockPanelControl panel)
    {
        if (IsAutoHidden(panel)) DockTo(panel, _lastDocked.TryGetValue(panel, out var last) ? last : panel.AutoHideSide);
        else
        {
            if (_lastDocked.TryGetValue(panel, out var side) && side is DockPosition.Left or DockPosition.Right or DockPosition.Top or DockPosition.Bottom) panel.AutoHideSide = side;
            DockTo(panel, DockPosition.AutoHide);
        }
    }

    public bool IsAutoHidden(EnterpriseDockPanelControl? panel) => panel is not null && panel.Position == DockPosition.AutoHide && panel.Model.IsVisible;

    public void ToggleFloat(EnterpriseDockPanelControl panel)
    {
        if (_floating.ContainsKey(panel)) DockTo(panel, _lastDocked.TryGetValue(panel, out var last) ? last : DockPosition.Left);
        else if (panel.CanFloat) Float(panel);
    }

    public void Float(EnterpriseDockPanelControl panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (!panel.CanFloat || _floating.ContainsKey(panel)) return;
        DetachFromZone(panel);
        CloseOverlay();
        var bounds = panel.Visible ? panel.RectangleToScreen(panel.ClientRectangle) : RectangleToScreen(new Rectangle(40, 40, 260, 220));
        panel.SetPositionCore(DockPosition.Floating);
        panel.Model.IsVisible = true;
        var window = new EnterpriseFloatingDockWindow(panel, this) { Location = new Point(bounds.X + 24, bounds.Y + 24), RightToLeft = RightToLeft };
        panel.Dock = DockStyle.Fill;
        panel.Visible = true;
        window.Controls.Add(panel);
        _floating[panel] = window;
        var owner = FindForm();
        if (owner is not null) window.Show(owner);
        else window.Show();
        Relayout();
        RaiseLayoutChanged();
    }

    public bool ClosePanel(EnterpriseDockPanelControl panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (!panel.CanClose) return false;
        var args = new EnterpriseDockPanelEventArgs(panel);
        PanelClosing?.Invoke(this, args);
        if (args.Cancel) return false;
        HidePanel(panel);
        PanelClosed?.Invoke(this, new EnterpriseDockPanelEventArgs(panel));
        return true;
    }

    internal bool ClosePanelFromFloat(EnterpriseDockPanelControl panel)
    {
        if (!panel.CanClose) return false;
        var args = new EnterpriseDockPanelEventArgs(panel);
        PanelClosing?.Invoke(this, args);
        if (args.Cancel) return false;
        HidePanel(panel);
        PanelClosed?.Invoke(this, new EnterpriseDockPanelEventArgs(panel));
        return true;
    }

    private void HidePanel(EnterpriseDockPanelControl panel)
    {
        DetachFromZone(panel);
        CloseOverlay();
        if (_floating.TryGetValue(panel, out var window))
        {
            window.Redocking = true;
            panel.Parent = null;
            window.Close();
            window.Dispose();
            _floating.Remove(panel);
        }

        panel.Parent = null;
        panel.Visible = false;
        panel.Model.IsVisible = false;
        if (_active == panel) _active = null;
        Relayout();
        RaiseLayoutChanged();
    }

    /// <summary>Opens a closed panel again at its last docked position.</summary>
    public void ShowPanel(EnterpriseDockPanelControl panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (panel.Model.IsVisible) { Activate(panel); return; }
        DockTo(panel, _lastDocked.TryGetValue(panel, out var last) ? last : panel.Position == DockPosition.Floating || panel.Position == DockPosition.AutoHide ? DockPosition.Left : panel.Position);
    }

    public void Activate(EnterpriseDockPanelControl panel)
    {
        if (panel.Position == DockPosition.AutoHide) { ShowOverlay(panel); return; }
        if (_zones.TryGetValue(panel.Position, out var zone) && zone.Panels.Contains(panel))
        {
            zone.Active = panel;
            zone.Sync();
        }

        OnActivePanelChanged(panel);
    }

    internal void OnActivePanelChanged(EnterpriseDockPanelControl panel)
    {
        _active = panel;
        ActivePanelChanged?.Invoke(this, new EnterpriseDockPanelEventArgs(panel));
        foreach (var zone in _zones.Values) zone.Invalidate();
    }

    public EnterpriseDockPanelControl? FindPanel(string name) => _panels.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(p.Title, name, StringComparison.OrdinalIgnoreCase));

    private void DetachFromZone(EnterpriseDockPanelControl panel)
    {
        foreach (var zone in _zones.Values)
        {
            if (!zone.Panels.Remove(panel)) continue;
            if (zone.Active == panel) zone.Active = zone.Panels.LastOrDefault();
            zone.Sync();
        }
    }

    internal void RefreshChrome()
    {
        foreach (var zone in _zones.Values) zone.Sync();
        Invalidate();
    }

    private void RaiseLayoutChanged()
    {
        if (!_suspend) LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void NudgeSize(DockPosition position, int delta)
    {
        if (!_sizes.ContainsKey(position)) return;
        var before = ActualSize(position);
        _sizes[position] = Math.Max(60, before + delta);
        Relayout();
        if (ActualSize(position) == before) return;
        NotifySplitterChanged(position);
        RaiseLayoutChanged();
    }

    // Logical size the zone really has after clamping to the available space.
    private int ActualSize(DockPosition position)
    {
        var zone = _zones[position];
        var pixels = position is DockPosition.Left or DockPosition.Right ? zone.Width : zone.Height;
        return zone.Visible && pixels > 0 ? (int)Math.Round(pixels / DpiScale) : _sizes[position];
    }

    internal void SetZoneSize(DockPosition position, int size)
    {
        if (!_sizes.ContainsKey(position)) return;
        var before = ActualSize(position);
        _sizes[position] = Math.Max(60, size);
        Relayout();
        if (ActualSize(position) == before) return;
        NotifySplitterChanged(position);
        RaiseLayoutChanged();
    }

    private void NotifySplitterChanged(DockPosition position)
    {
        if (!IsHandleCreated || IsDisposed) return;
        var index = _splitters.FindIndex(s => s.Position == position);
        if (index < 0) return;
        var child = _stripTabs.Count + index;
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, child);
        AccessibilityNotifyClients(AccessibleEvents.LocationChange, child);
    }

    internal void DismissOverlay()
    {
        if (IsDisposed) return;
        CloseOverlay();
        if (CanFocus) Focus();
    }

    internal void ShowPanelMenu(EnterpriseDockPanelControl panel, Control anchor, Point location)
    {
        var menu = new ContextMenuStrip { RightToLeft = anchor.RightToLeft };
        EnterpriseMenuRenderer.Apply(menu);
        ToolStripMenuItem Item(string text, Action action, bool enabled = true, bool isChecked = false)
        {
            var item = new ToolStripMenuItem(text) { Enabled = enabled, Checked = isChecked };
            item.Click += (_, _) => action();
            return item;
        }

        var docked = panel.Position is DockPosition.Left or DockPosition.Right or DockPosition.Top or DockPosition.Bottom or DockPosition.Document;
        menu.Items.Add(Item("Float", () => ToggleFloat(panel), panel.CanFloat, panel.Position == DockPosition.Floating));
        menu.Items.Add(Item("Auto hide", () => ToggleAutoHide(panel), docked && panel.Position != DockPosition.Document || IsAutoHidden(panel), IsAutoHidden(panel)));
        menu.Items.Add(new ToolStripSeparator());
        foreach (var target in new[] { DockPosition.Left, DockPosition.Right, DockPosition.Top, DockPosition.Bottom, DockPosition.Document })
        {
            var position = target;
            menu.Items.Add(Item("Dock " + (target == DockPosition.Document ? "as document" : target.ToString().ToLowerInvariant()), () => DockTo(panel, position), true, panel.Position == target));
        }

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("Close", () => ClosePanel(panel), panel.CanClose));
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(anchor, location, anchor.RightToLeft == RightToLeft.Yes ? ToolStripDropDownDirection.BelowLeft : ToolStripDropDownDirection.BelowRight);
    }

    // ---- layout ----

    private int Size_(DockPosition position) => S(_sizes[position]);

    // Layout is computed in logical (left-to-right) coordinates and mirrored on assignment, so DockPosition.Left stays the logical start edge.
    private bool Rtl => RightToLeft == RightToLeft.Yes;

    private Rectangle Mirror(Rectangle r) => Rtl ? new Rectangle(Width - r.Right, r.Y, r.Width, r.Height) : r;

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        foreach (var window in _floating.Values) window.RightToLeft = RightToLeft;
        Relayout();
    }

    private Rectangle StripBounds(DockPosition side)
    {
        var strip = S(26);
        return side switch
        {
            DockPosition.Left => new Rectangle(0, 0, strip, Height),
            DockPosition.Right => new Rectangle(Width - strip, 0, strip, Height),
            DockPosition.Top => new Rectangle(0, 0, Width, strip),
            _ => new Rectangle(0, Height - strip, Width, strip)
        };
    }

    private bool HasAutoHide(DockPosition side) => _panels.Any(p => IsAutoHidden(p) && p.AutoHideSide == side);

    private void Relayout()
    {
        if (Width <= 0 || Height <= 0 || IsDisposed || _zones.Count == 0) return;
        _splitters.Clear();
        _stripTabs.Clear();
        var rect = new Rectangle(0, 0, Width, Height);
        var strip = S(26);
        var autoSides = new[] { DockPosition.Left, DockPosition.Right, DockPosition.Top, DockPosition.Bottom }.Where(HasAutoHide).ToList();
        foreach (var side in autoSides)
        {
            switch (side)
            {
                case DockPosition.Left: rect = new Rectangle(rect.X + strip, rect.Y, rect.Width - strip, rect.Height); break;
                case DockPosition.Right: rect = new Rectangle(rect.X, rect.Y, rect.Width - strip, rect.Height); break;
                case DockPosition.Top: rect = new Rectangle(rect.X, rect.Y + strip, rect.Width, rect.Height - strip); break;
                default: rect = new Rectangle(rect.X, rect.Y, rect.Width, rect.Height - strip); break;
            }
        }

        var gap = S(SplitterSize);
        var minCenter = S(120);
        foreach (var side in new[] { DockPosition.Left, DockPosition.Right })
        {
            var zone = _zones[side];
            zone.Visible = zone.Panels.Count > 0;
            if (!zone.Visible) continue;
            var size = Math.Clamp(Size_(side), S(80), Math.Max(S(80), rect.Width - minCenter));
            if (side == DockPosition.Left)
            {
                zone.Bounds = Mirror(new Rectangle(rect.X, rect.Y, size, rect.Height));
                _splitters.Add((side, Mirror(new Rectangle(rect.X + size, rect.Y, gap, rect.Height))));
                rect = new Rectangle(rect.X + size + gap, rect.Y, Math.Max(0, rect.Width - size - gap), rect.Height);
            }
            else
            {
                zone.Bounds = Mirror(new Rectangle(rect.Right - size, rect.Y, size, rect.Height));
                _splitters.Add((side, Mirror(new Rectangle(rect.Right - size - gap, rect.Y, gap, rect.Height))));
                rect = new Rectangle(rect.X, rect.Y, Math.Max(0, rect.Width - size - gap), rect.Height);
            }
        }

        foreach (var side in new[] { DockPosition.Top, DockPosition.Bottom })
        {
            var zone = _zones[side];
            zone.Visible = zone.Panels.Count > 0;
            if (!zone.Visible) continue;
            var size = Math.Clamp(Size_(side), S(60), Math.Max(S(60), rect.Height - S(80)));
            if (side == DockPosition.Top)
            {
                zone.Bounds = Mirror(new Rectangle(rect.X, rect.Y, rect.Width, size));
                _splitters.Add((side, Mirror(new Rectangle(rect.X, rect.Y + size, rect.Width, gap))));
                rect = new Rectangle(rect.X, rect.Y + size + gap, rect.Width, Math.Max(0, rect.Height - size - gap));
            }
            else
            {
                zone.Bounds = Mirror(new Rectangle(rect.X, rect.Bottom - size, rect.Width, size));
                _splitters.Add((side, Mirror(new Rectangle(rect.X, rect.Bottom - size - gap, rect.Width, gap))));
                rect = new Rectangle(rect.X, rect.Y, rect.Width, Math.Max(0, rect.Height - size - gap));
            }
        }

        var document = _zones[DockPosition.Document];
        document.Visible = document.Panels.Count > 0;
        if (document.Visible) document.Bounds = Mirror(rect);

        foreach (var side in autoSides)
        {
            var bounds = StripBounds(side);
            var vertical = side is DockPosition.Left or DockPosition.Right;
            var x = vertical ? bounds.X : bounds.X + S(4);
            var y = vertical ? bounds.Y + S(4) : bounds.Y;
            foreach (var panel in _panels.Where(p => IsAutoHidden(p) && p.AutoHideSide == side))
            {
                var length = Chrome.MeasureText(panel.Title, Font) + S(22);
                var tab = Mirror(vertical ? new Rectangle(bounds.X, y, bounds.Width, length) : new Rectangle(x, bounds.Y, length, bounds.Height));
                _stripTabs.Add((side, panel, tab));
                if (vertical) y += length + S(2);
                else x += length + S(2);
            }
        }

        foreach (var zone in _zones.Values)
        {
            if (zone.Visible) zone.Sync();
        }

        if (_overlay is not null) PositionOverlay();
        TabStop = _stripTabs.Count > 0;
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Relayout();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Relayout();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        Relayout();
    }

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        foreach (var zone in _zones.Values) zone.Invalidate();
        _overlay?.Invalidate();
    }

    // ---- auto-hide overlay ----

    private void ShowOverlay(EnterpriseDockPanelControl panel)
    {
        if (_overlay?.Active == panel) return;
        CloseOverlay();
        var side = panel.AutoHideSide;
        _overlay = new Zone(this, side) { IsOverlay = true };
        _overlay.Panels.Add(panel);
        _overlay.Active = panel;
        Controls.Add(_overlay);
        _overlay.BringToFront();
        PositionOverlay();
        _overlay.Sync();
        OnActivePanelChanged(panel);
        _overlayFilter = PopupDismissFilter.Attach(() => _overlay is null ? Rectangle.Empty : RectangleToScreen(_overlay.Bounds), CloseOverlay, OnOverlayOutsideClick);
    }

    private void OnOverlayOutsideClick()
    {
        // Clicks on the strip tabs are handled by the host itself; everything else dismisses the overlay.
        var point = PointToClient(MousePosition);
        if (_stripTabs.Any(t => t.Bounds.Contains(point))) return;
        CloseOverlay();
    }

    private void PositionOverlay()
    {
        if (_overlay?.Active is null) return;
        var side = _overlay.Active.AutoHideSide;
        var strip = S(26);
        var size = Size_(side is DockPosition.Left or DockPosition.Right ? side : side);
        var area = new Rectangle(HasAutoHide(DockPosition.Left) ? strip : 0, HasAutoHide(DockPosition.Top) ? strip : 0, 0, 0);
        area.Width = Width - area.X - (HasAutoHide(DockPosition.Right) ? strip : 0);
        area.Height = Height - area.Y - (HasAutoHide(DockPosition.Bottom) ? strip : 0);
        _overlay.Bounds = Mirror(side switch
        {
            DockPosition.Left => new Rectangle(area.X, area.Y, Math.Min(size, area.Width), area.Height),
            DockPosition.Right => new Rectangle(area.Right - Math.Min(size, area.Width), area.Y, Math.Min(size, area.Width), area.Height),
            DockPosition.Top => new Rectangle(area.X, area.Y, area.Width, Math.Min(size, area.Height)),
            _ => new Rectangle(area.X, area.Bottom - Math.Min(size, area.Height), area.Width, Math.Min(size, area.Height))
        });
    }

    private void CloseOverlay()
    {
        _overlayFilter?.Dispose();
        _overlayFilter = null;
        if (_overlay is null) return;
        var overlay = _overlay;
        _overlay = null;
        foreach (var panel in overlay.Panels.ToList())
        {
            overlay.Panels.Remove(panel);
            if (panel.Parent == overlay) panel.Parent = null;
            panel.Visible = false;
        }

        Controls.Remove(overlay);
        overlay.Dispose();
    }

    // ---- splitters and strips ----

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging is { } position)
        {
            var dragX = Rtl ? Width - e.X : e.X;
            var size = position switch
            {
                DockPosition.Left => dragX - (HasAutoHide(DockPosition.Left) ? S(26) : 0),
                DockPosition.Right => Width - dragX - (HasAutoHide(DockPosition.Right) ? S(26) : 0),
                DockPosition.Top => e.Y - (HasAutoHide(DockPosition.Top) ? S(26) : 0),
                _ => Height - e.Y - (HasAutoHide(DockPosition.Bottom) ? S(26) : 0)
            };
            _sizes[position] = (int)Math.Max(60, size / DpiScale);
            Relayout();
            return;
        }

        var hot = _splitters.Where(s => s.Bounds.Contains(e.Location)).Select(s => (DockPosition?)s.Position).FirstOrDefault();
        if (hot != _hotSplitter)
        {
            _hotSplitter = hot;
            Cursor = hot is DockPosition.Left or DockPosition.Right ? Cursors.VSplit : hot is not null ? Cursors.HSplit : Cursors.Default;
            Invalidate();
        }

        var tab = _stripTabs.FirstOrDefault(t => t.Bounds.Contains(e.Location));
        if (tab.Panel is not null && _overlay?.Active != tab.Panel) ShowOverlay(tab.Panel);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var splitter = _splitters.FirstOrDefault(s => s.Bounds.Contains(e.Location));
        if (splitter.Bounds != Rectangle.Empty)
        {
            _dragging = splitter.Position;
            Capture = true;
            return;
        }

        var tab = _stripTabs.FirstOrDefault(t => t.Bounds.Contains(e.Location));
        if (tab.Panel is not null)
        {
            _stripFocus = _stripTabs.IndexOf(tab);
            ToggleStripOverlay(tab.Panel);
        }
    }

    internal void ToggleStripOverlay(EnterpriseDockPanelControl panel)
    {
        if (_overlay?.Active == panel) CloseOverlay();
        else ShowOverlay(panel);
    }

    protected override bool IsInputKey(Keys keyData) =>
        (_stripTabs.Count > 0 && (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Space) || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_stripTabs.Count == 0 || e.Alt || e.Control) return;
        _stripFocus = Math.Clamp(_stripFocus, 0, _stripTabs.Count - 1);
        var key = Rtl ? e.KeyCode switch { Keys.Left => Keys.Right, Keys.Right => Keys.Left, _ => e.KeyCode } : e.KeyCode;
        switch (key)
        {
            case Keys.Left or Keys.Up: _stripFocus = Math.Max(0, _stripFocus - 1); break;
            case Keys.Right or Keys.Down: _stripFocus = Math.Min(_stripTabs.Count - 1, _stripFocus + 1); break;
            case Keys.Enter or Keys.Space:
                ToggleStripOverlay(_stripTabs[_stripFocus].Panel);
                _overlay?.FocusContent();
                break;
            default: return;
        }

        e.Handled = true;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new HostAccessible(this);

    private List<AccessibleObject> BuildAccessibleChildren(AccessibleObject parent)
    {
        var list = new List<AccessibleObject>();
        foreach (var (_, panel, _) in _stripTabs) list.Add(new StripTabAccessible(this, panel, parent));
        foreach (var (position, _) in _splitters) list.Add(new SplitterAccessible(this, position, parent));
        foreach (Control child in Controls)
        {
            if (child.Visible) list.Add(child.AccessibilityObject);
        }

        return list;
    }

    private sealed class HostAccessible : ControlAccessibleObject
    {
        private readonly EnterpriseDockHost _host;

        public HostAccessible(EnterpriseDockHost owner) : base(owner) => _host = owner;

        public override int GetChildCount() => _host.BuildAccessibleChildren(this).Count;

        public override AccessibleObject? GetChild(int index)
        {
            var children = _host.BuildAccessibleChildren(this);
            return index >= 0 && index < children.Count ? children[index] : null;
        }

        public override AccessibleObject? HitTest(int x, int y)
        {
            var point = _host.PointToClient(new Point(x, y));
            var tab = _host._stripTabs.FindIndex(t => t.Bounds.Contains(point));
            if (tab >= 0) return GetChild(tab);
            var splitter = _host._splitters.FindIndex(s => s.Bounds.Contains(point));
            return splitter >= 0 ? GetChild(_host._stripTabs.Count + splitter) : base.HitTest(x, y);
        }
    }

    private sealed class SplitterAccessible : AccessibleObject
    {
        private readonly EnterpriseDockHost _host;
        private readonly DockPosition _position;
        private readonly AccessibleObject _parent;

        public SplitterAccessible(EnterpriseDockHost host, DockPosition position, AccessibleObject parent)
        {
            _host = host;
            _position = position;
            _parent = parent;
        }

        public override string? Name { get => _position + " splitter"; set { } }
        public override string? Description => "Drag to resize, or press Alt+Shift+Arrow keys inside the panel area.";
        public override AccessibleRole Role => AccessibleRole.Separator;
        public override AccessibleObject? Parent => _parent;
        public override AccessibleStates State => _host._dragging == _position ? AccessibleStates.Pressed : AccessibleStates.None;
        public override Rectangle Bounds => _host.RectangleToScreen(_host._splitters.FirstOrDefault(s => s.Position == _position).Bounds);

        // Panel size in logical pixels.
        public override string? Value
        {
            get => _host.ActualSize(_position).ToString(System.Globalization.CultureInfo.InvariantCulture);
            set
            {
                if (int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var size)) _host.SetZoneSize(_position, size);
            }
        }
    }

    private sealed class StripTabAccessible : AccessibleObject
    {
        private readonly EnterpriseDockHost _host;
        private readonly EnterpriseDockPanelControl _panel;
        private readonly AccessibleObject _parent;

        public StripTabAccessible(EnterpriseDockHost host, EnterpriseDockPanelControl panel, AccessibleObject parent)
        {
            _host = host;
            _panel = panel;
            _parent = parent;
        }

        public override string? Name { get => _panel.Title; set { } }
        public override string? Description => "Auto hidden";
        public override AccessibleRole Role => AccessibleRole.PushButton;
        public override AccessibleObject? Parent => _parent;
        public override string? DefaultAction => _host._overlay?.Active == _panel ? "Hide" : "Show";
        public override Rectangle Bounds => _host.RectangleToScreen(_host._stripTabs.FirstOrDefault(t => t.Panel == _panel).Bounds);
        public override AccessibleStates State => AccessibleStates.Focusable | (_host._overlay?.Active == _panel ? AccessibleStates.Expanded : AccessibleStates.Collapsed);
        public override void DoDefaultAction() => _host.ToggleStripOverlay(_panel);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragging is not { } dragged) return;
        _dragging = null;
        Capture = false;
        NotifySplitterChanged(dragged);
        RaiseLayoutChanged();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hotSplitter is not null) { _hotSplitter = null; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var c = Colors;
        Chrome.Prepare(g);
        g.Clear(Chrome.Blend(c.Header, c.Border, 0.35));
        foreach (var (position, bounds) in _splitters)
        {
            if (_hotSplitter != position && _dragging != position) continue;
            using var brush = new SolidBrush(Color.FromArgb(150, c.Primary));
            g.FillRectangle(brush, bounds);
        }

        foreach (var side in new[] { DockPosition.Left, DockPosition.Right, DockPosition.Top, DockPosition.Bottom })
        {
            if (!HasAutoHide(side)) continue;
            using var brush = new SolidBrush(c.Header);
            g.FillRectangle(brush, Mirror(StripBounds(side)));
        }

        foreach (var (side, panel, bounds) in _stripTabs)
        {
            var active = _overlay?.Active == panel;
            Chrome.FillRounded(g, Rectangle.Inflate(bounds, -S(2), -S(2)), active ? c.SelectionBack : c.Surface, Chrome.Radius);
            if (Focused && ShowFocusCues && _stripTabs.FindIndex(t => t.Panel == panel) == _stripFocus) Chrome.DrawFocusRing(g, Rectangle.Inflate(bounds, -S(2), -S(2)), c);
            var vertical = side is DockPosition.Left or DockPosition.Right;
            if (!vertical)
            {
                Chrome.DrawText(g, panel.Title, Font, bounds, c.Text, ContentAlignment.MiddleCenter, rightToLeft: RightToLeft);
                continue;
            }

            var state = g.Save();
            g.TranslateTransform(bounds.X + bounds.Width / 2f, bounds.Y + bounds.Height / 2f);
            g.RotateTransform(90);
            Chrome.DrawText(g, panel.Title, Font, new Rectangle(-bounds.Height / 2, -bounds.Width / 2, bounds.Height, bounds.Width), c.Text, ContentAlignment.MiddleCenter, rightToLeft: RightToLeft);
            g.Restore(state);
        }
    }

    // ---- persistence ----

    private sealed class LayoutState
    {
        public Dictionary<string, int> Sizes { get; set; } = new();
        public List<PanelState> Panels { get; set; } = new();
        public string? Active { get; set; }
    }

    private sealed class PanelState
    {
        public string Name { get; set; } = string.Empty;
        public string Position { get; set; } = nameof(DockPosition.Left);
        public string AutoHideSide { get; set; } = nameof(DockPosition.Left);
        public bool Visible { get; set; } = true;
        public bool IsActiveInZone { get; set; }
        public string? LastDocked { get; set; }
        public int FloatX { get; set; }
        public int FloatY { get; set; }
        public int FloatWidth { get; set; }
        public int FloatHeight { get; set; }
    }

    private static string KeyOf(EnterpriseDockPanelControl panel) => string.IsNullOrEmpty(panel.Name) ? panel.Title : panel.Name;

    /// <summary>Serializes sizes, panel positions, visibility and the active panel of each zone to JSON.</summary>
    public string SaveLayout()
    {
        var state = new LayoutState { Active = _active is null ? null : KeyOf(_active) };
        foreach (var pair in _sizes) state.Sizes[pair.Key.ToString()] = pair.Value;
        foreach (var panel in _panels)
        {
            var zone = _zones.Values.FirstOrDefault(z => z.Panels.Contains(panel));
            var entry = new PanelState
            {
                Name = KeyOf(panel),
                Position = (panel.Model.IsVisible ? panel.Position : _lastDocked.TryGetValue(panel, out var last) ? last : panel.Position).ToString(),
                AutoHideSide = panel.AutoHideSide.ToString(),
                Visible = panel.Model.IsVisible,
                IsActiveInZone = zone?.Active == panel,
                LastDocked = _lastDocked.TryGetValue(panel, out var docked) ? docked.ToString() : null
            };
            if (_floating.TryGetValue(panel, out var window))
            {
                var bounds = window.WindowState == FormWindowState.Normal ? window.Bounds : window.RestoreBounds;
                entry.FloatX = bounds.X;
                entry.FloatY = bounds.Y;
                entry.FloatWidth = bounds.Width;
                entry.FloatHeight = bounds.Height;
            }

            state.Panels.Add(entry);
        }

        return JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>Restores a layout produced by <see cref="SaveLayout"/>; panels are matched by name or title and unknown entries are ignored.</summary>
    public void LoadLayout(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var state = JsonSerializer.Deserialize<LayoutState>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new LayoutState();
        _suspend = true;
        try
        {
            foreach (var pair in state.Sizes)
            {
                if (Enum.TryParse<DockPosition>(pair.Key, out var position) && _sizes.ContainsKey(position)) _sizes[position] = Math.Clamp(pair.Value, 40, 4000);
            }

            foreach (var entry in state.Panels)
            {
                var panel = FindPanel(entry.Name);
                if (panel is null) continue;
                if (Enum.TryParse<DockPosition>(entry.AutoHideSide, out var side)) panel.AutoHideSide = side;
                if (!Enum.TryParse<DockPosition>(entry.Position, out var position)) continue;
                if (Enum.TryParse<DockPosition>(entry.LastDocked, out var docked) && docked is DockPosition.Left or DockPosition.Right or DockPosition.Top or DockPosition.Bottom or DockPosition.Document) _lastDocked[panel] = docked;
                if (!entry.Visible)
                {
                    if (position is not (DockPosition.Floating or DockPosition.AutoHide)) _lastDocked[panel] = position;
                    if (panel.Model.IsVisible) HidePanel(panel);
                    continue;
                }

                if (position == DockPosition.Floating && !panel.CanFloat) position = _lastDocked.TryGetValue(panel, out var fallback) ? fallback : DockPosition.Left;
                DockTo(panel, position);
                if (position == DockPosition.Floating && entry.FloatWidth > 0 && _floating.TryGetValue(panel, out var window))
                {
                    var saved = new Rectangle(entry.FloatX, entry.FloatY, entry.FloatWidth, entry.FloatHeight);
                    if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(saved))) window.Bounds = saved;
                }
            }

            foreach (var entry in state.Panels.Where(p => p.IsActiveInZone && p.Visible))
            {
                var panel = FindPanel(entry.Name);
                if (panel is not null && panel.Position != DockPosition.AutoHide) Activate(panel);
            }
        }
        finally
        {
            _suspend = false;
        }

        Relayout();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseOverlay();
            foreach (var window in _floating.Values.ToList())
            {
                window.Redocking = true;
                window.Dispose();
            }

            _floating.Clear();
        }

        base.Dispose(disposing);
    }
}
