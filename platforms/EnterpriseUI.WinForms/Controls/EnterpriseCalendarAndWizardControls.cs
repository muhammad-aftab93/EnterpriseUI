using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using EnterpriseUI.Layout;

namespace EnterpriseUI.WinForms;

/// <summary>Standalone month calendar with a selected date, minimum and maximum, blackout dates, week numbers and keyboard navigation.</summary>
[DefaultProperty("SelectedDate")]
[DefaultEvent("SelectionChanged")]
[ToolboxItem(true)]
[Description("Month calendar.")]
public class EnterpriseCalendarControl : EnterpriseContainerBase
{
    private MonthGridPanel _grid;
    private DateOnly? _selected;
    private DateOnly _min = DateOnly.MinValue;
    private DateOnly _max = DateOnly.MaxValue;
    private DayOfWeek _firstDay = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
    private bool _weekNumbers;
    private readonly HashSet<DateOnly> _blackout = new();

    public EnterpriseCalendarControl()
    {
        _grid = CreateGrid();
        Controls.Add(_grid);
        Size = _grid.Size;
        AccessibleRole = AccessibleRole.Grouping;
        AccessibleName = "Calendar";
    }

    /// <summary>Raised when the selected date changes.</summary>
    [Category("Property Changed")] public event EventHandler? SelectionChanged;

    [Category("Data")]
    public DateTime? SelectedDate
    {
        get => _selected?.ToDateTime(TimeOnly.MinValue);
        set
        {
            DateOnly? date = value is { } v ? DateOnly.FromDateTime(v) : null;
            if (date is { } d && !IsAllowed(d)) return;
            if (date == _selected) return;
            _selected = date;
            if (date is { } shown) _grid.GoTo(shown);
            _grid.Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool ShouldSerializeSelectedDate() => _selected is not null;
    private void ResetSelectedDate() => SelectedDate = null;

    [Category("Behavior")]
    public DateTime MinDate
    {
        get => _min.ToDateTime(TimeOnly.MinValue);
        set { _min = DateOnly.FromDateTime(value); _grid.Invalidate(); }
    }

    [Category("Behavior")]
    public DateTime MaxDate
    {
        get => _max.ToDateTime(TimeOnly.MinValue);
        set { _max = DateOnly.FromDateTime(value); _grid.Invalidate(); }
    }

    private bool ShouldSerializeMinDate() => _min != DateOnly.MinValue;
    private void ResetMinDate() => MinDate = DateTime.MinValue;
    private bool ShouldSerializeMaxDate() => _max != DateOnly.MaxValue;
    private void ResetMaxDate() => MaxDate = DateTime.MaxValue;

    [Category("Behavior")]
    public DayOfWeek FirstDayOfWeek
    {
        get => _firstDay;
        set { _firstDay = value; Rebuild(); }
    }

    private bool ShouldSerializeFirstDayOfWeek() => _firstDay != CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
    private void ResetFirstDayOfWeek() => FirstDayOfWeek = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;

    [Category("Appearance"), DefaultValue(false)]
    public bool ShowWeekNumbers
    {
        get => _weekNumbers;
        set { _weekNumbers = value; Rebuild(); }
    }

    /// <summary>Dates that cannot be selected.</summary>
    [Browsable(false)] public ISet<DateOnly> BlackoutDates => _blackout;

    /// <summary>Shows the month that contains <paramref name="date"/>.</summary>
    public void GoToDate(DateTime date) => _grid.GoTo(DateOnly.FromDateTime(date));

    public void GoToToday() => GoToDate(DateTime.Today);

    private bool IsAllowed(DateOnly date) => date >= _min && date <= _max && !_blackout.Contains(date);

    private MonthGridPanel CreateGrid()
    {
        var grid = new MonthGridPanel(() => _selected, IsAllowed, Pick, _firstDay, _weekNumbers) { Location = Point.Empty };
        return grid;
    }

    private void Pick(DateOnly date)
    {
        if (date == _selected) return;
        _selected = date;
        _grid.Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Rebuild()
    {
        var old = _grid;
        _grid = CreateGrid();
        Controls.Add(_grid);
        Controls.Remove(old);
        old.Dispose();
        if (_selected is { } selected) _grid.GoTo(selected);
        Size = _grid.Size;
    }

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        BackColor = Colors.Surface;
    }
}

public enum WizardPageType { Standard, Welcome, Completion }

/// <summary>A page of an <see cref="EnterpriseWizardViewControl"/>; put the controls of the step on it.</summary>
[ToolboxItem(false)]
[Designer("System.Windows.Forms.Design.ScrollableControlDesigner, System.Design")]
public class EnterpriseWizardPage : EnterpriseContainerBase
{
    public EnterpriseWizardPage()
    {
        Dock = DockStyle.None;
        Visible = false;
    }

    /// <summary>Heading shown in the header, or the banner of a welcome or completion page.</summary>
    [Category("Appearance"), DefaultValue(""), Localizable(true)]
    public string Title { get; set; } = string.Empty;

    /// <summary>Line shown under the title.</summary>
    [Category("Appearance"), DefaultValue(""), Localizable(true)]
    public string Description { get; set; } = string.Empty;

    [Category("Behavior"), DefaultValue(WizardPageType.Standard)]
    public WizardPageType PageType { get; set; } = WizardPageType.Standard;

    /// <summary>Runs before the wizard leaves the page forward; return false to stay.</summary>
    [Browsable(false)] public Func<bool>? ValidateStep { get; set; }

    /// <summary>Lets the user go back from this page.</summary>
    [Category("Behavior"), DefaultValue(true)]
    public bool AllowBack { get; set; } = true;
}

public sealed class WizardPageChangingEventArgs : CancelEventArgs
{
    public WizardPageChangingEventArgs(EnterpriseWizardPage? from, EnterpriseWizardPage to) { From = from; To = to; }
    public EnterpriseWizardPage? From { get; }
    public EnterpriseWizardPage To { get; }
}

/// <summary>Multi-step dialog surface: a header with the step title, a step indicator, the page content and Back, Next, Finish and Cancel buttons.</summary>
[DefaultEvent("Finished")]
[ToolboxItem(true)]
[Description("Wizard with pages, validation and navigation buttons.")]
public class EnterpriseWizardViewControl : EnterpriseContainerBase
{
    private readonly List<EnterpriseWizardPage> _pages = new();
    private readonly EnterpriseWizardControl _model = new();
    private readonly EnterpriseButtonControl _back = new() { Variant = EnterpriseButtonVariant.Secondary, Width = 96, Height = 32 };
    private readonly EnterpriseButtonControl _next = new() { Variant = EnterpriseButtonVariant.Primary, Width = 96, Height = 32 };
    private readonly EnterpriseButtonControl _cancel = new() { Variant = EnterpriseButtonVariant.Outline, Width = 96, Height = 32 };
    private bool _showSteps = true;
    private bool _showCancel = true;

    public EnterpriseWizardViewControl()
    {
        Size = new Size(640, 420);
        AccessibleRole = AccessibleRole.Dialog;
        AccessibleName = "Wizard";
        BackText = "Back";
        NextText = "Next";
        FinishText = "Finish";
        CancelText = "Cancel";
        _back.Click += (_, _) => Back();
        _next.Click += (_, _) => { if (SelectedIndex == _pages.Count - 1) Finish(); else Next(); };
        _cancel.Click += (_, _) => Cancel();
        Controls.Add(_back);
        Controls.Add(_next);
        Controls.Add(_cancel);
        ApplyButtons();
    }

    /// <summary>Raised before the wizard shows another page; cancel to stay on the current one.</summary>
    [Category("Behavior")] public event EventHandler<WizardPageChangingEventArgs>? PageChanging;

    [Category("Behavior")] public event EventHandler? PageChanged;

    /// <summary>Raised when the user finishes the last page.</summary>
    [Category("Behavior")] public event EventHandler? Finished;

    [Category("Behavior")] public event EventHandler? Cancelled;

    [Browsable(false)] public EnterpriseWizardControl Model => _model;
    [Browsable(false)] public IReadOnlyList<EnterpriseWizardPage> Pages => _pages;

    [Browsable(false)]
    public int SelectedIndex
    {
        get => _model.SelectedPageIndex;
        set => ShowPage(value, validate: false);
    }

    [Browsable(false)] public EnterpriseWizardPage? SelectedPage => _pages.Count == 0 ? null : _pages[Math.Min(_model.SelectedPageIndex, _pages.Count - 1)];

    [Category("Appearance"), DefaultValue(true)]
    public bool ShowStepIndicator { get => _showSteps; set { _showSteps = value; Invalidate(); } }

    [Category("Behavior"), DefaultValue(true)]
    public bool ShowCancelButton { get => _showCancel; set { _showCancel = value; ApplyButtons(); PerformLayout(); } }

    [Category("Appearance"), DefaultValue("Back"), Localizable(true)] public string BackText { get; set; }
    [Category("Appearance"), DefaultValue("Next"), Localizable(true)] public string NextText { get; set; }
    [Category("Appearance"), DefaultValue("Finish"), Localizable(true)] public string FinishText { get; set; }
    [Category("Appearance"), DefaultValue("Cancel"), Localizable(true)] public string CancelText { get; set; }

    /// <summary>Adds a page at the end and returns it.</summary>
    public EnterpriseWizardPage AddPage(string title, string description = "", WizardPageType type = WizardPageType.Standard)
    {
        var page = new EnterpriseWizardPage { Title = title, Description = description, PageType = type };
        AddPage(page);
        return page;
    }

    public void AddPage(EnterpriseWizardPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        _pages.Add(page);
        _model.Pages.Add(new EnterpriseWizardControl.WizardPage
        {
            Title = page.Title,
            HeaderDescription = page.Description,
            IsWelcomePage = page.PageType == WizardPageType.Welcome,
            IsCompletionPage = page.PageType == WizardPageType.Completion,
            ValidateStep = () => page.ValidateStep?.Invoke() ?? true,
            Content = page
        });
        page.Visible = false;
        Controls.Add(page);
        if (_pages.Count == 1) ShowPage(0, validate: false);
        ApplyButtons();
        PerformLayout();
    }

    /// <summary>Goes to the next page when the current page validates and no handler cancels.</summary>
    public bool Next()
    {
        var index = _model.SelectedPageIndex;
        if (index >= _pages.Count - 1 || SelectedPage is null) return false;
        return ShowPage(index + 1, validate: true);
    }

    public bool Back()
    {
        var index = _model.SelectedPageIndex;
        if (index <= 0 || SelectedPage is { AllowBack: false }) return false;
        return ShowPage(index - 1, validate: false);
    }

    public void Finish()
    {
        if (_pages.Count == 0 || !(SelectedPage?.ValidateStep?.Invoke() ?? true)) return;
        _model.Finish();
        Finished?.Invoke(this, EventArgs.Empty);
    }

    public void Cancel() => Cancelled?.Invoke(this, EventArgs.Empty);

    private bool ShowPage(int index, bool validate)
    {
        if (_pages.Count == 0) return false;
        index = Math.Max(0, Math.Min(_pages.Count - 1, index));
        var from = SelectedPage;
        var to = _pages[index];
        if (ReferenceEquals(from, to) && to.Visible) return false;
        if (validate && !(from?.ValidateStep?.Invoke() ?? true)) return false;
        var args = new WizardPageChangingEventArgs(from, to);
        PageChanging?.Invoke(this, args);
        if (args.Cancel) return false;
        _model.SelectedPageIndex = index;
        foreach (var page in _pages) page.Visible = ReferenceEquals(page, to);
        ApplyButtons();
        PerformLayout();
        Invalidate();
        to.Focus();
        PageChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void ApplyButtons()
    {
        var index = _pages.Count == 0 ? 0 : _model.SelectedPageIndex;
        var last = index >= _pages.Count - 1;
        _back.Text = BackText;
        _next.Text = last ? FinishText : NextText;
        _cancel.Text = CancelText;
        _back.Enabled = index > 0 && SelectedPage is not { AllowBack: false } && SelectedPage?.PageType != WizardPageType.Completion;
        _cancel.Visible = _showCancel && SelectedPage?.PageType != WizardPageType.Completion;
        _next.Enabled = _pages.Count > 0;
    }

    private bool IsBanner => SelectedPage is { PageType: not WizardPageType.Standard };
    private int HeaderHeight => IsBanner ? 0 : S(72);
    private int FooterHeight => S(56);
    private int BannerWidth => IsBanner ? S(190) : 0;

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var footerTop = Height - FooterHeight;
        var y = footerTop + (FooterHeight - S(32)) / 2;
        var rtl = RightToLeft == RightToLeft.Yes;
        var gap = S(8);
        var edge = S(16);
        var buttons = new List<Control>();
        if (_cancel.Visible) buttons.Add(_cancel);
        buttons.Add(_next);
        buttons.Add(_back);
        var x = rtl ? edge : Width - edge;
        foreach (var button in buttons)
        {
            button.Size = new Size(S(96), S(32));
            if (rtl) { button.Location = new Point(x, y); x += button.Width + gap; }
            else { x -= button.Width; button.Location = new Point(x, y); x -= gap; }
        }

        foreach (var page in _pages)
        {
            var left = rtl ? 0 : BannerWidth;
            page.SetBounds(left, HeaderHeight, Math.Max(0, Width - BannerWidth), Math.Max(0, footerTop - HeaderHeight));
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        PerformLayout();
    }

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        BackColor = Colors.Surface;
        foreach (var page in _pages) page.BackColor = Colors.Surface;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var rtl = RightToLeft == RightToLeft.Yes;
        var footer = new Rectangle(0, Height - FooterHeight, Width, FooterHeight);
        using (var back = new SolidBrush(c.Header)) g.FillRectangle(back, footer);
        using (var line = new Pen(c.Border)) g.DrawLine(line, 0, footer.Y, Width, footer.Y);

        var page = SelectedPage;
        if (page is null) return;
        using var titleFont = new Font(Font.FontFamily, Font.SizeInPoints * 1.35f, FontStyle.Bold);
        if (IsBanner)
        {
            var banner = Rtl.Mirror(new Rectangle(0, 0, BannerWidth, Height - FooterHeight), Width, rtl);
            Chrome.FillSurface(g, banner, Chrome.Blend(c.Surface, c.Primary, 0.92), 0, Chrome.Style.HeaderFill, c);
            var inner = Rectangle.Inflate(banner, -S(18), -S(24));
            Chrome.DrawText(g, page.Title, titleFont, new Rectangle(inner.X, inner.Y, inner.Width, S(90)), c.PrimaryText, ContentAlignment.TopLeft, wrap: true, rightToLeft: RightToLeft);
            Chrome.DrawText(g, page.Description, Font, new Rectangle(inner.X, inner.Y + S(96), inner.Width, Math.Max(0, inner.Height - S(96))), Chrome.Blend(c.PrimaryText, c.Primary, 0.15), ContentAlignment.TopLeft, wrap: true, rightToLeft: RightToLeft);
            return;
        }

        var header = new Rectangle(0, 0, Width, HeaderHeight);
        Chrome.FillHeader(g, header, c.Header, c);
        using (var line = new Pen(c.Border)) g.DrawLine(line, 0, header.Bottom - 1, Width, header.Bottom - 1);
        var stepWidth = _showSteps ? Math.Min(S(26) * _pages.Count + S(30), Width / 2) : 0;
        var textArea = rtl ? new Rectangle(S(16) + stepWidth, S(10), Math.Max(0, Width - S(32) - stepWidth), HeaderHeight - S(20)) : new Rectangle(S(16), S(10), Math.Max(0, Width - S(32) - stepWidth), HeaderHeight - S(20));
        Chrome.DrawText(g, page.Title, titleFont, new Rectangle(textArea.X, textArea.Y, textArea.Width, textArea.Height / 2), c.Text, ContentAlignment.BottomLeft, rightToLeft: RightToLeft);
        Chrome.DrawText(g, page.Description, Font, new Rectangle(textArea.X, textArea.Y + textArea.Height / 2, textArea.Width, textArea.Height / 2), c.Muted, ContentAlignment.TopLeft, rightToLeft: RightToLeft);
        if (_showSteps) PaintSteps(g, c, header, rtl);
    }

    private void PaintSteps(Graphics g, ControlColors c, Rectangle header, bool rtl)
    {
        var count = _pages.Count;
        if (count < 2) return;
        var size = S(18);
        var step = S(26);
        var total = step * (count - 1) + size;
        var left = rtl ? S(16) : header.Width - S(16) - total;
        var cy = header.Height / 2;
        var current = _model.SelectedPageIndex;
        using var track = new Pen(c.Border, 2f);
        using var done = new Pen(c.Primary, 2f);
        for (var i = 0; i < count - 1; i++)
        {
            var x1 = left + i * step + size;
            var x2 = left + (i + 1) * step;
            g.DrawLine(i < current ? done : track, x1, cy, x2, cy);
        }

        for (var i = 0; i < count; i++)
        {
            var dot = new Rectangle(left + i * step, cy - size / 2, size, size);
            var reached = i <= current;
            Chrome.FillRounded(g, dot, reached ? c.Primary : c.Surface, Chrome.PillRadius);
            Chrome.DrawRoundedBorder(g, dot, reached ? c.Primary : c.Border, Chrome.PillRadius, 1.5f);
            if (i < current)
            {
                using var tick = new Pen(c.PrimaryText, 1.6f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
                g.DrawLines(tick, new[] { new PointF(dot.X + dot.Width * 0.27f, dot.Y + dot.Height * 0.52f), new PointF(dot.X + dot.Width * 0.44f, dot.Y + dot.Height * 0.7f), new PointF(dot.X + dot.Width * 0.75f, dot.Y + dot.Height * 0.32f) });
            }
            else Chrome.DrawText(g, (i + 1).ToString(CultureInfo.CurrentCulture), Font, dot, reached ? c.PrimaryText : c.Muted, ContentAlignment.MiddleCenter);
        }
    }
}
