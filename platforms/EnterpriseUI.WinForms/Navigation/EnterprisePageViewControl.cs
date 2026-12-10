using System.ComponentModel;
using System.Drawing.Drawing2D;
using EnterpriseUI.Navigation;

namespace EnterpriseUI.WinForms;

/// <summary>One page of an <see cref="EnterprisePageViewControl"/>; put the page content in it.</summary>
[DefaultProperty(nameof(Title))]
[Designer("System.Windows.Forms.Design.ScrollableControlDesigner, System.Design", typeof(System.ComponentModel.Design.IDesigner))]
[ToolboxItem(false)]
public class EnterprisePageViewPage : EnterpriseContainerBase
{
    private string _title = string.Empty;
    private string? _glyph;
    private string? _description;

    public EnterprisePageViewPage()
    {
        Padding = new Padding(10);
    }

    internal EnterprisePageViewControl? Owner { get; set; }

    [DefaultValue("")]
    public string Title
    {
        get => _title;
        set { _title = value ?? string.Empty; Owner?.RefreshHeaders(); }
    }

    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    public override string Text { get => _title; set => Title = value; }

    [DefaultValue(null)]
    public string? Glyph { get => _glyph; set { _glyph = value; Owner?.RefreshHeaders(); } }

    [DefaultValue(null)]
    public string? Description { get => _description; set { _description = value; Owner?.RefreshHeaders(); } }
}

/// <summary>Multi-view page container: tab strip, vertical stack, Outlook bar, accordion, backstage list or navigation pane, all showing the same pages.</summary>
[DefaultEvent(nameof(SelectedPageChanged))]
[Designer(typeof(EnterpriseUI.WinForms.Design.EnterpriseControlDesigner<EnterpriseUI.WinForms.Design.PageViewActions>))]
[ToolboxItem(true)]
public class EnterprisePageViewControl : EnterpriseContainerBase
{
    private readonly List<EnterprisePageViewPage> _pages = new();
    private readonly List<(EnterprisePageViewPage Page, Rectangle Bounds)> _headers = new();
    private PageViewMode _mode = PageViewMode.Strip;
    private EnterprisePageViewPage? _selected;
    private EnterprisePageViewPage? _hot;
    private EnterpriseNavigationPane? _nav;
    private bool _syncingNav;
    private Rectangle _overflowBounds;
    private bool _hotOverflow;
    private int _stripFirst;

    public EnterprisePageViewControl() : this(new EnterprisePageView())
    {
    }

    public EnterprisePageViewControl(EnterprisePageView model)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        Size = new Size(480, 320);
        TabStop = true;
        SetStyle(ControlStyles.Selectable, true);
        AccessibleRole = AccessibleRole.PageTabList;
        AccessibleName = "Page view";
    }

    [Browsable(false)]
    public EnterprisePageView Model { get; }

    [DefaultValue(PageViewMode.Strip)]
    public PageViewMode ViewMode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            Model.ViewMode = value;
            EnsureNavigation();
            Relayout();
            ViewModeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [Browsable(false)]
    public IReadOnlyList<EnterprisePageViewPage> Pages => _pages;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public EnterprisePageViewPage? SelectedPage
    {
        get => _selected ?? _pages.FirstOrDefault();
        set
        {
            if (value is null || !_pages.Contains(value) || value == _selected) return;
            _selected = value;
            Model.SelectedPage = Model.Pages.FirstOrDefault(p => p.Content == value);
            SyncNavigation();
            Relayout();
            if (IsHandleCreated && _mode != PageViewMode.NavigationView)
            {
                AccessibilityNotifyClients(AccessibleEvents.Selection, SelectedIndex + 1);
                AccessibilityNotifyClients(AccessibleEvents.Focus, SelectedIndex + 1);
            }

            SelectedPageChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [Browsable(false)]
    public int SelectedIndex
    {
        get => SelectedPage is null ? -1 : _pages.IndexOf(SelectedPage);
        set { if (value >= 0 && value < _pages.Count) SelectedPage = _pages[value]; }
    }

    public event EventHandler? SelectedPageChanged;
    public event EventHandler? ViewModeChanged;

    public EnterprisePageViewPage AddPage(string title, string? glyph = null, string? description = null)
    {
        var page = new EnterprisePageViewPage { Title = title, Glyph = glyph, Description = description };
        AddPage(page);
        return page;
    }

    public void AddPage(EnterprisePageViewPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_pages.Contains(page)) return;
        page.Owner = this;
        page.Dock = DockStyle.None;
        _pages.Add(page);
        Model.Pages.Add(new PageViewItem { Title = page.Title, Description = page.Description, Icon = page.Glyph, Content = page });
        Controls.Add(page);
        RebuildNavigation();
        if (_selected is null) _selected = page;
        Relayout();
    }

    public void RemovePage(EnterprisePageViewPage page)
    {
        if (!_pages.Remove(page)) return;
        Model.Pages.RemoveAll(p => p.Content == page);
        Controls.Remove(page);
        page.Owner = null;
        if (_selected == page) _selected = _pages.FirstOrDefault();
        RebuildNavigation();
        Relayout();
        SelectedPageChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void RefreshHeaders()
    {
        for (var i = 0; i < _pages.Count && i < Model.Pages.Count; i++)
        {
            Model.Pages[i].Title = _pages[i].Title;
            Model.Pages[i].Icon = _pages[i].Glyph;
            Model.Pages[i].Description = _pages[i].Description;
        }

        RebuildNavigation();
        Relayout();
    }

    // ---- navigation pane mode ----

    private void EnsureNavigation()
    {
        if (_mode == PageViewMode.NavigationView)
        {
            if (_nav is null)
            {
                _nav = new EnterpriseNavigationPane { Dock = Rtl ? DockStyle.Right : DockStyle.Left, DisplayMode = EnterpriseNavigationDisplayMode.Auto, AutoCompactBreakpoint = 520, Title = "Menu" };
                _nav.SelectedItemChanged += (_, _) =>
                {
                    if (_syncingNav) return;
                    if (_nav.SelectedItem?.Tag is EnterprisePageViewPage page) SelectedPage = page;
                };
                _nav.SizeChanged += (_, _) => Relayout();
                Controls.Add(_nav);
            }

            RebuildNavigation();
        }
        else if (_nav is not null)
        {
            Controls.Remove(_nav);
            _nav.Dispose();
            _nav = null;
        }
    }

    private void RebuildNavigation()
    {
        if (_nav is null) return;
        _nav.Items.Clear();
        foreach (var page in _pages) _nav.Items.Add(new EnterpriseNavigationItem(page.Title, page.Glyph, page));
        SyncNavigation();
    }

    private void SyncNavigation()
    {
        if (_nav is null) return;
        _syncingNav = true;
        try { _nav.SelectedItem = _nav.Items.FirstOrDefault(i => i.Tag == SelectedPage); }
        finally { _syncingNav = false; }
    }

    // ---- layout ----

    // Headers, bands and content are laid out left-to-right and mirrored on assignment under RTL.
    private bool Rtl => RightToLeft == RightToLeft.Yes;

    private Rectangle Mirror(Rectangle r) => Rtl ? new Rectangle(Width - r.Right, r.Y, r.Width, r.Height) : r;

    // Mirrors a part inside its header: glyph, text and chevrons swap sides under RTL.
    private Rectangle Within(Rectangle r, Rectangle outer) => Rtl ? new Rectangle(outer.Left + outer.Right - r.Right, r.Y, r.Width, r.Height) : r;

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        if (_nav is not null) _nav.Dock = Rtl ? DockStyle.Right : DockStyle.Left;
        Relayout();
    }

    private int HeaderThickness => _mode switch
    {
        PageViewMode.Strip => S(38),
        PageViewMode.Stack => S(176),
        PageViewMode.Backstage => S(210),
        PageViewMode.Outlook => S(38),
        _ => S(34)
    };

    private void Relayout()
    {
        if (Width <= 0 || Height <= 0 || IsDisposed) return;
        _headers.Clear();
        _overflowBounds = Rectangle.Empty;
        var selected = SelectedPage;
        var content = new Rectangle(0, 0, Width, Height);
        switch (_mode)
        {
            case PageViewMode.Strip:
            {
                var widths = _pages.Select(p => Chrome.MeasureText(p.Title, Font) + S(32) + (string.IsNullOrEmpty(p.Glyph) ? 0 : S(22))).ToList();
                var chevron = S(28);
                var overflow = S(6) + widths.Sum(w => w + S(2)) > Width;
                var limit = overflow ? Width - chevron : Width;
                var selectedIndex = Math.Max(0, selected is null ? 0 : _pages.IndexOf(selected));
                _stripFirst = overflow ? Math.Clamp(_stripFirst, 0, Math.Max(0, _pages.Count - 1)) : 0;
                if (selectedIndex < _stripFirst) _stripFirst = selectedIndex;
                int SelectedEnd(int first)
                {
                    var end = S(6);
                    for (var i = first; i <= selectedIndex && i < widths.Count; i++) end += widths[i] + S(2);
                    return end - S(2);
                }

                while (overflow && _stripFirst < selectedIndex && SelectedEnd(_stripFirst) > limit) _stripFirst++;
                var x = S(6);
                for (var i = _stripFirst; i < _pages.Count; i++)
                {
                    if (overflow && x + widths[i] > limit) break;
                    _headers.Add((_pages[i], Mirror(new Rectangle(x, S(4), widths[i], HeaderThickness - S(4)))));
                    x += widths[i] + S(2);
                }

                if (overflow) _overflowBounds = Mirror(new Rectangle(Width - chevron, S(4), chevron - S(4), HeaderThickness - S(4)));
                content = new Rectangle(0, HeaderThickness, Width, Math.Max(0, Height - HeaderThickness));
                break;
            }
            case PageViewMode.Stack:
            case PageViewMode.Backstage:
            {
                var y = S(8);
                var row = S(_mode == PageViewMode.Backstage ? 44 : 40);
                foreach (var page in _pages)
                {
                    _headers.Add((page, Mirror(new Rectangle(S(4), y, HeaderThickness - S(8), row))));
                    y += row + S(2);
                }

                content = Mirror(new Rectangle(HeaderThickness, 0, Math.Max(0, Width - HeaderThickness), Height));
                break;
            }
            case PageViewMode.Outlook:
            {
                var total = _pages.Count * HeaderThickness;
                var y = Height - total;
                foreach (var page in _pages)
                {
                    _headers.Add((page, new Rectangle(0, y, Width, HeaderThickness)));
                    y += HeaderThickness;
                }

                content = new Rectangle(0, 0, Width, Math.Max(0, Height - total));
                break;
            }
            case PageViewMode.ExplorerBar:
            {
                var headers = _pages.Count * HeaderThickness;
                var body = Math.Max(0, Height - headers);
                var y = 0;
                foreach (var page in _pages)
                {
                    _headers.Add((page, new Rectangle(0, y, Width, HeaderThickness)));
                    y += HeaderThickness;
                    var open = page == selected;
                    page.Visible = open;
                    if (!open) continue;
                    page.Bounds = new Rectangle(0, y, Width, body);
                    page.BringToFront();
                    y += body;
                }

                Invalidate();
                return;
            }
            default:
            {
                if (_nav is not null) content = Mirror(new Rectangle(_nav.Width, 0, Math.Max(0, Width - _nav.Width), Height));
                break;
            }
        }

        foreach (var page in _pages)
        {
            page.Visible = page == selected;
            if (page == selected) page.Bounds = content;
        }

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
        foreach (var page in _pages) page.Invalidate();
    }

    // ---- input ----

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hot = _headers.Where(h => h.Bounds.Contains(e.Location)).Select(h => h.Page).FirstOrDefault();
        var overflow = _overflowBounds.Contains(e.Location);
        if (hot == _hot && overflow == _hotOverflow) return;
        _hot = hot;
        _hotOverflow = overflow;
        Cursor = hot is null && !overflow ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = null;
        _hotOverflow = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        if (_overflowBounds.Contains(e.Location))
        {
            ShowOverflow();
            return;
        }

        var hit = _headers.Where(h => h.Bounds.Contains(e.Location)).Select(h => h.Page).FirstOrDefault();
        if (hit is not null && hit.Enabled) SelectedPage = hit;
    }

    private void ShowOverflow()
    {
        var menu = new ContextMenuStrip { RightToLeft = RightToLeft };
        EnterpriseMenuRenderer.Apply(menu);
        foreach (var page in _pages)
        {
            var target = page;
            menu.Items.Add(new ToolStripMenuItem(page.Title, null, (_, _) => SelectedPage = target) { Enabled = page.Enabled, Checked = page == SelectedPage });
        }

        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        if (Rtl) menu.Show(this, new Point(_overflowBounds.Right, _overflowBounds.Bottom), ToolStripDropDownDirection.BelowLeft);
        else menu.Show(this, new Point(_overflowBounds.X, _overflowBounds.Bottom), ToolStripDropDownDirection.BelowRight);
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_pages.Count == 0) return;
        var horizontal = _mode == PageViewMode.Strip;
        var index = SelectedIndex;
        var step = e.KeyCode switch
        {
            Keys.Left when horizontal => Rtl ? 1 : -1,
            Keys.Right when horizontal => Rtl ? -1 : 1,
            Keys.Up when !horizontal => -1,
            Keys.Down when !horizontal => 1,
            _ => 0
        };
        if (e.KeyCode == Keys.Home) index = 0;
        else if (e.KeyCode == Keys.End) index = _pages.Count - 1;
        else if (step != 0) index = Math.Clamp(index + step, 0, _pages.Count - 1);
        else return;
        SelectedIndex = index;
        e.Handled = true;
    }

    // ---- painting ----

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var c = Colors;
        Chrome.Prepare(g);
        g.Clear(c.Surface);
        var selected = SelectedPage;
        switch (_mode)
        {
            case PageViewMode.Strip:
            {
                using var back = new SolidBrush(c.Header);
                g.FillRectangle(back, 0, 0, Width, HeaderThickness);
                using var line = new Pen(c.Border);
                g.DrawLine(line, 0, HeaderThickness - 1, Width, HeaderThickness - 1);
                break;
            }
            case PageViewMode.Stack:
            {
                using var back = new SolidBrush(c.Header);
                var band = Mirror(new Rectangle(0, 0, HeaderThickness, Height));
                g.FillRectangle(back, band);
                using var line = new Pen(c.Border);
                var lineX = Rtl ? band.X : HeaderThickness - 1;
                g.DrawLine(line, lineX, 0, lineX, Height);
                break;
            }
            case PageViewMode.Backstage:
            {
                using var back = new SolidBrush(Chrome.Blend(c.Primary, Color.Black, 0.25));
                g.FillRectangle(back, Mirror(new Rectangle(0, 0, HeaderThickness, Height)));
                break;
            }
        }

        foreach (var (page, bounds) in _headers)
        {
            var isSelected = page == selected;
            var hot = page == _hot && page.Enabled;
            var textColor = !page.Enabled ? c.Disabled : c.Text;
            switch (_mode)
            {
                case PageViewMode.Strip:
                    PaintStripTab(g, c, bounds, isSelected, hot, ref textColor);
                    break;
                case PageViewMode.Backstage:
                    if (isSelected) { using var brush = new SolidBrush(Color.FromArgb(70, Color.White)); g.FillRectangle(brush, bounds); }
                    else if (hot) { using var brush = new SolidBrush(Color.FromArgb(36, Color.White)); g.FillRectangle(brush, bounds); }
                    textColor = !page.Enabled ? Color.FromArgb(150, Color.White) : Color.White;
                    break;
                case PageViewMode.Outlook:
                case PageViewMode.ExplorerBar:
                    using (var brush = new SolidBrush(isSelected ? c.SelectionBack : hot ? c.HoverBack : c.Header)) g.FillRectangle(brush, bounds);
                    using (var line = new Pen(c.Border)) g.DrawLine(line, bounds.X, bounds.Y, bounds.Right, bounds.Y);
                    break;
                default:
                    if (isSelected) Chrome.FillRounded(g, bounds, c.SelectionBack, Chrome.Radius);
                    else if (hot) Chrome.FillRounded(g, bounds, c.HoverBack, Chrome.Radius);
                    if (isSelected) Chrome.DrawSelectionBar(g, new Rectangle(Rtl ? bounds.Right - S(3) : bounds.X, bounds.Y, S(3), bounds.Height), c, S(3));
                    break;
            }

            var x = bounds.X + S(_mode is PageViewMode.Strip ? 12 : 12);
            if (!string.IsNullOrEmpty(page.Glyph))
            {
                TextRenderer.DrawText(g, page.Glyph, GlyphFonts.Get(Font.SizeInPoints * 1.15f), Within(new Rectangle(x - S(2), bounds.Y, S(24), bounds.Height), bounds),
                    _mode == PageViewMode.Backstage ? textColor : isSelected ? c.Primary : c.Muted, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x += S(26);
            }

            var right = bounds.Right - S(8);
            if (_mode == PageViewMode.ExplorerBar)
            {
                Chrome.DrawChevron(g, Within(new Rectangle(right - S(20), bounds.Y, S(20), bounds.Height), bounds), isSelected ? ChevronDirection.Up : ChevronDirection.Down, c.Muted);
                right -= S(24);
            }

            Chrome.DrawText(g, page.Title, isSelected ? EmphasisFont : Font, Within(new Rectangle(x, bounds.Y, Math.Max(0, right - x), bounds.Height), bounds), textColor, rightToLeft: RightToLeft);
            if (Focused && isSelected) Chrome.DrawFocusRing(g, Rectangle.Inflate(bounds, -S(1), -S(1)), c);
        }

        if (_mode == PageViewMode.Strip && _overflowBounds != Rectangle.Empty)
        {
            if (_hotOverflow) Chrome.FillRounded(g, Rectangle.Inflate(_overflowBounds, -S(1), -S(2)), c.HoverBack, Chrome.Radius);
            Chrome.DrawChevron(g, _overflowBounds, ChevronDirection.Down, c.Muted);
        }
    }

    private void PaintStripTab(Graphics g, ControlColors c, Rectangle bounds, bool isSelected, bool hot, ref Color textColor)
    {
        var shape = c.HighContrast ? EnterpriseUI.Theming.TabShape.Rectangle : Chrome.Style.Tabs;
        switch (shape)
        {
            case EnterpriseUI.Theming.TabShape.Pill:
            {
                var pill = Rectangle.Inflate(bounds, -S(2), -S(5));
                if (isSelected)
                {
                    Chrome.FillRounded(g, pill, c.Primary, Chrome.PillRadius);
                    if (textColor != c.Disabled) textColor = c.PrimaryText;
                }
                else if (hot) Chrome.FillRounded(g, pill, c.HoverBack, Chrome.PillRadius);
                break;
            }
            case EnterpriseUI.Theming.TabShape.Rounded:
            case EnterpriseUI.Theming.TabShape.Rectangle:
            {
                var radius = shape == EnterpriseUI.Theming.TabShape.Rounded ? S(Math.Max(3, Chrome.Radius)) : 0;
                if (isSelected)
                {
                    var tab = new Rectangle(bounds.X, bounds.Y + S(2), bounds.Width, bounds.Height - S(2) + 1);
                    using var path = Chrome.TopRoundedRect(tab, radius);
                    using var fill = new SolidBrush(c.Surface);
                    using var border = new Pen(c.Border);
                    g.FillPath(fill, path);
                    g.DrawPath(border, path);
                    using var seam = new Pen(c.Surface);
                    g.DrawLine(seam, tab.X + 1, tab.Bottom - 1, tab.Right - 2, tab.Bottom - 1);
                    using var accent = new Pen(c.Primary, Math.Max(2f, S(2)));
                    if (shape == EnterpriseUI.Theming.TabShape.Rectangle) g.DrawLine(accent, tab.X + 1, tab.Y + 1, tab.Right - 2, tab.Y + 1);
                }
                else if (hot)
                {
                    var tab = new Rectangle(bounds.X + S(1), bounds.Y + S(4), bounds.Width - S(2), bounds.Height - S(5));
                    using var path = Chrome.TopRoundedRect(tab, radius);
                    using var fill = new SolidBrush(c.HoverBack);
                    g.FillPath(fill, path);
                }

                break;
            }
            default:
                if (isSelected)
                {
                    using var surface = new SolidBrush(c.Surface);
                    g.FillRectangle(surface, bounds.X, bounds.Y, bounds.Width, bounds.Height + 1);
                    using var accent = new SolidBrush(c.Primary);
                    g.FillRectangle(accent, bounds.X, bounds.Y, bounds.Width, S(3));
                }
                else if (hot) Chrome.FillRounded(g, Rectangle.Inflate(bounds, -S(1), -S(2)), c.HoverBack, Chrome.Radius);
                break;
        }
    }

    // ---- accessibility ----

    protected override AccessibleObject CreateAccessibilityInstance() => new PageViewAccessible(this);

    private List<AccessibleObject> BuildAccessibleChildren(AccessibleObject parent)
    {
        var list = new List<AccessibleObject>();
        if (_mode != PageViewMode.NavigationView)
        {
            foreach (var page in _pages) list.Add(new HeaderAccessible(this, page, parent));
            if (_overflowBounds != Rectangle.Empty) list.Add(new OverflowAccessible(this, parent));
        }

        foreach (Control child in Controls)
        {
            if (child.Visible) list.Add(child.AccessibilityObject);
        }

        return list;
    }

    private sealed class PageViewAccessible : ControlAccessibleObject
    {
        private readonly EnterprisePageViewControl _view;

        public PageViewAccessible(EnterprisePageViewControl owner) : base(owner) => _view = owner;

        public override int GetChildCount() => _view.BuildAccessibleChildren(this).Count;

        public override AccessibleObject? GetChild(int index)
        {
            var children = _view.BuildAccessibleChildren(this);
            return index >= 0 && index < children.Count ? children[index] : null;
        }
    }

    private sealed class HeaderAccessible : AccessibleObject
    {
        private readonly EnterprisePageViewControl _view;
        private readonly EnterprisePageViewPage _page;
        private readonly AccessibleObject _parent;

        public HeaderAccessible(EnterprisePageViewControl view, EnterprisePageViewPage page, AccessibleObject parent)
        {
            _view = view;
            _page = page;
            _parent = parent;
        }

        public override string? Name { get => _page.Title; set { } }
        public override string? Description => _page.Description;
        public override AccessibleRole Role => AccessibleRole.PageTab;
        public override AccessibleObject? Parent => _parent;
        public override string? DefaultAction => _view._mode == PageViewMode.ExplorerBar ? (_view.SelectedPage == _page ? "Collapse" : "Expand") : "Switch";
        public override Rectangle Bounds => _view.RectangleToScreen(_view._headers.FirstOrDefault(h => h.Page == _page).Bounds);

        public override AccessibleStates State
        {
            get
            {
                var state = AccessibleStates.Selectable | AccessibleStates.Focusable;
                if (!_view._headers.Any(h => h.Page == _page)) state |= AccessibleStates.Offscreen;
                if (_view.SelectedPage == _page) state |= AccessibleStates.Selected;
                if (!_page.Enabled) state |= AccessibleStates.Unavailable;
                if (_view._mode == PageViewMode.ExplorerBar) state |= _view.SelectedPage == _page ? AccessibleStates.Expanded : AccessibleStates.Collapsed;
                return state;
            }
        }

        public override void DoDefaultAction()
        {
            if (_page.Enabled) _view.SelectedPage = _page;
        }
    }

    private sealed class OverflowAccessible : AccessibleObject
    {
        private readonly EnterprisePageViewControl _view;
        private readonly AccessibleObject _parent;

        public OverflowAccessible(EnterprisePageViewControl view, AccessibleObject parent)
        {
            _view = view;
            _parent = parent;
        }

        public override string? Name { get => "More pages"; set { } }
        public override AccessibleRole Role => AccessibleRole.PushButton;
        public override AccessibleObject? Parent => _parent;
        public override string? DefaultAction => "Open";
        public override Rectangle Bounds => _view.RectangleToScreen(_view._overflowBounds);
        public override void DoDefaultAction() => _view.ShowOverflow();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _nav?.Dispose();
        base.Dispose(disposing);
    }
}

public sealed class EnterprisePanoramaTileEventArgs : EventArgs
{
    public EnterprisePanoramaTileEventArgs(EnterprisePanorama.LiveTileItem tile) => Tile = tile;

    public EnterprisePanorama.LiveTileItem Tile { get; }
}

/// <summary>Horizontally scrolling hub of live tiles organized in named groups; tiles with several frames cycle through them.</summary>
[DefaultEvent(nameof(TileClicked))]
[ToolboxItem(true)]
public class EnterprisePanoramaControl : EnterpriseControlBase
{
    private readonly List<(EnterprisePanorama.LiveTileItem Tile, Rectangle Bounds, int GroupIndex)> _layout = new();
    private readonly List<(string Group, Rectangle Bounds)> _groupTitles = new();
    private readonly Dictionary<string, string> _previousFrames = new();
    private readonly EnterpriseScrollBar _scroll = new(Orientation.Horizontal) { Visible = false, TabStop = false };
    private readonly System.Windows.Forms.Timer _cycle = new() { Interval = 4000 };
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 25 };
    private EnterprisePanorama.LiveTileItem? _hot;
    private int _focusIndex;
    private int _contentWidth;
    private double _animProgress = 1;
    private int _tileSize = 112;

    public EnterprisePanoramaControl() : this(new EnterprisePanorama())
    {
    }

    public EnterprisePanoramaControl(EnterprisePanorama model)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        Size = new Size(640, 400);
        AccessibleRole = AccessibleRole.List;
        AccessibleName = "Live tiles";
        _scroll.ValueChanged += (_, _) => Invalidate();
        Controls.Add(_scroll);
        _cycle.Tick += (_, _) => CycleFrames();
        _anim.Tick += (_, _) =>
        {
            _animProgress = Math.Min(1, _animProgress + 0.1);
            if (_animProgress >= 1) _anim.Stop();
            Invalidate();
        };
    }

    [Browsable(false)]
    public EnterprisePanorama Model { get; }

    [DefaultValue("Enterprise Operations Hub")]
    public string HeaderTitle { get => Model.HeaderTitle; set { Model.HeaderTitle = value; Relayout(); } }

    [DefaultValue(112)]
    public int TileSize { get => _tileSize; set { _tileSize = Math.Clamp(value, 64, 320); Relayout(); } }

    /// <summary>Cycles the frames of multi-frame tiles automatically.</summary>
    [DefaultValue(false)]
    public bool AutoCycle
    {
        get => _cycle.Enabled;
        set { if (!DesignMode) _cycle.Enabled = value; }
    }

    [DefaultValue(4000)]
    public int FrameInterval { get => _cycle.Interval; set => _cycle.Interval = Math.Clamp(value, 500, 600000); }

    public event EventHandler<EnterprisePanoramaTileEventArgs>? TileClicked;

    public EnterprisePanorama.LiveTileItem AddTile(string group, string title, int columnSpan = 1, string? badge = null, params string[] frames)
    {
        var tile = new EnterprisePanorama.LiveTileItem { Group = group, Title = title, ColumnSpan = Math.Clamp(columnSpan, 1, 4), BadgeText = badge ?? string.Empty };
        tile.Frames.AddRange(frames);
        Model.Tiles.Add(tile);
        Relayout();
        return tile;
    }

    public void CycleFrames()
    {
        foreach (var tile in Model.Tiles) _previousFrames[tile.Id] = tile.CurrentFrameText;
        Model.CycleAllTileFrames();
        _animProgress = 0;
        if (IsHandleCreated && !DesignMode) _anim.Start();
        else _animProgress = 1;
        Invalidate();
    }

    public void Refresh(string tileId, string frameText)
    {
        var tile = Model.Tiles.FirstOrDefault(t => t.Id == tileId);
        if (tile is null) return;
        _previousFrames[tile.Id] = tile.CurrentFrameText;
        tile.Frames.Add(frameText);
        tile.ActiveFrameIndex = tile.Frames.Count - 1;
        _animProgress = 0;
        if (IsHandleCreated && !DesignMode) _anim.Start();
        Invalidate();
    }

    private int HeaderHeight => string.IsNullOrEmpty(Model.HeaderTitle) ? S(12) : S(64);
    private int GroupTitleHeight => S(30);

    private void Relayout()
    {
        _layout.Clear();
        _groupTitles.Clear();
        if (Width <= 0 || Height <= 0 || IsDisposed) return;
        var unit = S(_tileSize);
        var gap = S(8);
        var barHeight = S(10);
        var available = Height - HeaderHeight - GroupTitleHeight - barHeight - S(16);
        var rows = Math.Max(1, (available + gap) / (unit + gap));
        var x = S(24);
        var groupIndex = 0;
        foreach (var group in Model.Tiles.GroupBy(t => t.Group))
        {
            var occupied = new List<bool[]>();
            var maxCol = 0;
            var startX = x;
            foreach (var tile in group)
            {
                var span = Math.Min(tile.ColumnSpan, 4);
                var placed = false;
                for (var col = 0; !placed; col++)
                {
                    while (occupied.Count < col + span) occupied.Add(new bool[rows]);
                    for (var row = 0; row < rows && !placed; row++)
                    {
                        var free = true;
                        for (var k = 0; k < span; k++) if (occupied[col + k][row]) { free = false; break; }
                        if (!free) continue;
                        for (var k = 0; k < span; k++) occupied[col + k][row] = true;
                        var bounds = new Rectangle(startX + col * (unit + gap), HeaderHeight + GroupTitleHeight + row * (unit + gap), span * unit + (span - 1) * gap, unit);
                        _layout.Add((tile, bounds, groupIndex));
                        maxCol = Math.Max(maxCol, col + span);
                        placed = true;
                    }
                }
            }

            var width = Math.Max(1, maxCol) * (unit + gap) - gap;
            _groupTitles.Add((group.Key, new Rectangle(startX, HeaderHeight, width, GroupTitleHeight)));
            x = startX + width + S(40);
            groupIndex++;
        }

        _contentWidth = x;
        var needScroll = _contentWidth > Width;
        _scroll.Visible = needScroll;
        if (needScroll)
        {
            _scroll.SetBounds(0, Height - barHeight - S(2), Width, barHeight + S(2));
            _scroll.Minimum = 0;
            _scroll.Maximum = _contentWidth - 1;
            _scroll.LargeChange = Width;
            _scroll.SmallChange = unit;
        }
        else
        {
            _scroll.Value = 0;
        }

        Invalidate();
    }

    private int OffsetX => _scroll.Visible ? _scroll.Value : 0;

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Relayout();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _scroll.ApplyColors(Colors);
        Relayout();
    }

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        _scroll.ApplyColors(Colors);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_scroll.Visible) _scroll.Value -= e.Delta / 120 * S(_tileSize);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hot = _layout.Where(t => Shifted(t.Bounds).Contains(e.Location)).Select(t => t.Tile).FirstOrDefault();
        if (hot == _hot) return;
        _hot = hot;
        Cursor = hot is null ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = null;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        var index = _layout.FindIndex(t => Shifted(t.Bounds).Contains(e.Location));
        if (index < 0) return;
        ClickTile(index);
    }

    private void ClickTile(int index)
    {
        _focusIndex = index;
        TileClicked?.Invoke(this, new EnterprisePanoramaTileEventArgs(_layout[index].Tile));
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_layout.Count == 0) return;
        var key = Rtl ? e.KeyCode switch { Keys.Left => Keys.Right, Keys.Right => Keys.Left, _ => e.KeyCode } : e.KeyCode;
        switch (key)
        {
            case Keys.Right or Keys.Down: _focusIndex = Math.Min(_layout.Count - 1, _focusIndex + 1); break;
            case Keys.Left or Keys.Up: _focusIndex = Math.Max(0, _focusIndex - 1); break;
            case Keys.Home: _focusIndex = 0; break;
            case Keys.End: _focusIndex = _layout.Count - 1; break;
            case Keys.Enter: TileClicked?.Invoke(this, new EnterprisePanoramaTileEventArgs(_layout[_focusIndex].Tile)); e.Handled = true; return;
            default: return;
        }

        var bounds = _layout[_focusIndex].Bounds;
        if (_scroll.Visible)
        {
            if (bounds.X < _scroll.Value + S(12)) _scroll.Value = bounds.X - S(24);
            else if (bounds.Right > _scroll.Value + Width - S(12)) _scroll.Value = bounds.Right - Width + S(24);
        }

        e.Handled = true;
        Invalidate();
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Focus, _focusIndex + 1);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new PanoramaAccessible(this);

    private sealed class PanoramaAccessible : ControlAccessibleObject
    {
        private readonly EnterprisePanoramaControl _pano;

        public PanoramaAccessible(EnterprisePanoramaControl owner) : base(owner) => _pano = owner;

        private List<AccessibleObject> Children()
        {
            var list = new List<AccessibleObject>();
            foreach (var (tile, _, _) in _pano._layout) list.Add(new TileAccessible(_pano, tile, this));
            foreach (Control child in _pano.Controls)
            {
                if (child.Visible) list.Add(child.AccessibilityObject);
            }

            return list;
        }

        public override int GetChildCount() => Children().Count;

        public override AccessibleObject? GetChild(int index)
        {
            var children = Children();
            return index >= 0 && index < children.Count ? children[index] : null;
        }
    }

    private sealed class TileAccessible : AccessibleObject
    {
        private readonly EnterprisePanoramaControl _pano;
        private readonly EnterprisePanorama.LiveTileItem _tile;
        private readonly AccessibleObject _parent;

        public TileAccessible(EnterprisePanoramaControl pano, EnterprisePanorama.LiveTileItem tile, AccessibleObject parent)
        {
            _pano = pano;
            _tile = tile;
            _parent = parent;
        }

        private int Index => _pano._layout.FindIndex(t => t.Tile == _tile);

        public override string? Name { get => _tile.Title; set { } }
        public override string? Value => _tile.CurrentFrameText;
        public override string? Description => string.IsNullOrEmpty(_tile.BadgeText) ? _tile.Group : _tile.Group + ", " + _tile.BadgeText;
        public override AccessibleRole Role => AccessibleRole.ListItem;
        public override AccessibleObject? Parent => _parent;
        public override string? DefaultAction => "Open";

        public override Rectangle Bounds => Index is var i and >= 0 ? _pano.RectangleToScreen(_pano.Shifted(_pano._layout[i].Bounds)) : Rectangle.Empty;

        public override AccessibleStates State
        {
            get
            {
                var state = AccessibleStates.Focusable;
                var i = Index;
                if (i < 0) return state | AccessibleStates.Invisible;
                if (!_pano.ClientRectangle.IntersectsWith(_pano.Shifted(_pano._layout[i].Bounds))) state |= AccessibleStates.Offscreen;
                if (_pano.Focused && i == _pano._focusIndex) state |= AccessibleStates.Focused;
                return state;
            }
        }

        public override void DoDefaultAction()
        {
            var i = Index;
            if (i >= 0) _pano.ClickTile(i);
        }
    }

    // Tiles are laid out in logical left-to-right content space; under RTL the viewport is mirrored and scroll value 0 shows the right-hand start.
    private bool Rtl => RightToLeft == RightToLeft.Yes;

    private Rectangle Shifted(Rectangle r) => Rtl ? new Rectangle(Width - (r.Right - OffsetX), r.Y, r.Width, r.Height) : new Rectangle(r.X - OffsetX, r.Y, r.Width, r.Height);

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        Invalidate();
    }

    private Color TileColor(int groupIndex)
    {
        var c = Colors;
        var palette = new[] { c.Primary, Chrome.Blend(c.Success, Color.Black, 0.2), Chrome.Blend(c.Warning, Color.Black, 0.3), Chrome.Blend(c.Danger, Color.Black, 0.15), Chrome.Blend(c.Primary, Color.Black, 0.45) };
        return palette[groupIndex % palette.Length];
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var c = Colors;
        Chrome.Prepare(g);
        g.Clear(c.Surface);
        if (!string.IsNullOrEmpty(Model.HeaderTitle))
        {
            using var large = new Font(Font.FontFamily, Font.SizeInPoints * 2f, FontStyle.Regular, GraphicsUnit.Point);
            Chrome.DrawText(g, Model.HeaderTitle, large, new Rectangle(S(24), S(6), Width - S(48), S(52)), c.Text, rightToLeft: RightToLeft);
        }

        var state = g.Save();
        g.SetClip(new Rectangle(0, HeaderHeight, Width, Height - HeaderHeight));
        foreach (var (group, bounds) in _groupTitles)
            Chrome.DrawText(g, group, Font, Shifted(bounds), c.Muted, ContentAlignment.MiddleLeft, rightToLeft: RightToLeft);
        for (var i = 0; i < _layout.Count; i++)
        {
            var (tile, bounds, groupIndex) = _layout[i];
            var rect = Shifted(bounds);
            if (rect.Right < 0 || rect.X > Width) continue;
            var color = TileColor(groupIndex);
            var hot = tile == _hot;
            Chrome.FillRounded(g, rect, hot ? Chrome.Blend(color, Color.White, 0.12) : color, Chrome.Radius);
            var fore = Color.White;
            var inner = Rectangle.Inflate(rect, -S(10), -S(8));
            var clipState = g.Save();
            g.SetClip(Rectangle.Inflate(rect, -1, -1));
            Chrome.DrawText(g, tile.Title, Font, new Rectangle(Rtl ? inner.X + S(28) : inner.X, inner.Y, inner.Width - S(28), S(20)), Color.FromArgb(220, fore), rightToLeft: RightToLeft);
            var frame = tile.CurrentFrameText;
            using var big = new Font(Font.FontFamily, Font.SizeInPoints * 1.5f, FontStyle.Bold, GraphicsUnit.Point);
            var body = new Rectangle(inner.X, inner.Y + S(24), inner.Width, inner.Height - S(24));
            if (_animProgress < 1 && _previousFrames.TryGetValue(tile.Id, out var previous) && previous != frame)
            {
                var shift = (int)(body.Height * _animProgress);
                Chrome.DrawText(g, previous, big, new Rectangle(body.X, body.Y - shift, body.Width, body.Height), Color.FromArgb((int)(255 * (1 - _animProgress)), fore), ContentAlignment.MiddleLeft, true, RightToLeft);
                Chrome.DrawText(g, frame, big, new Rectangle(body.X, body.Y + body.Height - shift, body.Width, body.Height), Color.FromArgb((int)(255 * _animProgress), fore), ContentAlignment.MiddleLeft, true, RightToLeft);
            }
            else
            {
                Chrome.DrawText(g, frame, big, body, fore, ContentAlignment.MiddleLeft, true, RightToLeft);
            }

            g.Restore(clipState);
            if (!string.IsNullOrEmpty(tile.BadgeText))
            {
                var badge = new Rectangle(Rtl ? rect.X + S(8) : rect.Right - S(30), rect.Y + S(8), S(22), S(20));
                Chrome.FillRounded(g, badge, Color.FromArgb(60, Color.White), S(10));
                Chrome.DrawText(g, tile.BadgeText, Font, badge, fore, ContentAlignment.MiddleCenter, rightToLeft: RightToLeft);
            }

            if (tile.Frames.Count > 1)
            {
                for (var f = 0; f < tile.Frames.Count && f < 6; f++)
                {
                    var active = f == tile.ActiveFrameIndex % tile.Frames.Count;
                    using var brush = new SolidBrush(Color.FromArgb(active ? 255 : 110, fore));
                    g.FillEllipse(brush, Rtl ? rect.Right - S(10) - S(5) - f * S(8) : rect.X + S(10) + f * S(8), rect.Bottom - S(12), S(5), S(5));
                }
            }

            if (Focused && i == _focusIndex) Chrome.DrawFocusRing(g, rect, c);
        }

        g.Restore(state);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cycle.Dispose();
            _anim.Dispose();
        }

        base.Dispose(disposing);
    }
}
