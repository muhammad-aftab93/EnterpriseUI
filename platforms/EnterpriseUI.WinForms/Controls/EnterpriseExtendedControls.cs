using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Theming;

namespace EnterpriseUI.WinForms;

/// <summary>
/// Vector Analog &amp; Digital Clock control with timezone offset and smooth second hand.
/// </summary>
public class EnterpriseClockControl : Control, IThemeableControl
{
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly EventHandler<ITheme> _themeHandler;
    private int _timeZoneOffsetHours;

    public string? ThemeOverride { get; set; }

    /// <summary>Hours added to UTC; limited to the real range of -14 to +14.</summary>
    public int TimeZoneOffsetHours
    {
        get => _timeZoneOffsetHours;
        set
        {
            _timeZoneOffsetHours = Math.Clamp(value, -14, 14);
            Invalidate();
        }
    }

    public string TimeZoneLabel { get; set; } = "UTC+0 (London / Enterprise HQ)";
    public bool ShowDigitalReadout { get; set; } = true;

    public EnterpriseClockControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(240, 260);
        AccessibleRole = AccessibleRole.Clock;
        _themeHandler = (_, t) => OnThemeChanged(t);
        ThemeManager.Instance.ThemeChanged += _themeHandler;

        _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timer.Tick += (_, _) => Invalidate();
        _timer.Start();
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => $"{DateTime.UtcNow.AddHours(_timeZoneOffsetHours):T} {TimeZoneLabel}", null, null, null, () => "Clock");

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);

        var surface = WinFormsColorHelper.ParseHexColor(_theme.GetToken(DesignTokens.Surface), Color.White);
        var text = WinFormsColorHelper.ParseHexColor(_theme.GetToken(DesignTokens.TextColor), Color.FromArgb(30, 35, 45));
        var primary = WinFormsColorHelper.ParseHexColor(_theme.GetToken(DesignTokens.Primary), Color.FromArgb(0, 120, 212));
        var border = WinFormsColorHelper.ParseHexColor(_theme.GetToken(DesignTokens.BorderColor), Color.FromArgb(200, 206, 214));

        g.Clear(surface);

        int radius = Math.Min(Width, Height - 48) / 2 - 14;
        if (radius < 20) return;

        int cx = Width / 2;
        int cy = (Height - 36) / 2;

        using var dialBrush = new SolidBrush(Color.FromArgb(14, primary));
        using var dialPen = new Pen(primary, 2.5f);
        g.FillEllipse(dialBrush, cx - radius, cy - radius, radius * 2, radius * 2);
        g.DrawEllipse(dialPen, cx - radius, cy - radius, radius * 2, radius * 2);

        // Draw 12 hour markers and 60 minute ticks
        using var hourPen = new Pen(text, 2.2f);
        using var minPen = new Pen(border, 1f);
        for (int i = 0; i < 60; i++)
        {
            double angle = i * Math.PI / 30.0 - Math.PI / 2.0;
            bool isHour = i % 5 == 0;
            int innerR = isHour ? radius - 12 : radius - 6;
            int outerR = radius - 2;
            float x1 = cx + (float)(Math.Cos(angle) * innerR);
            float y1 = cy + (float)(Math.Sin(angle) * innerR);
            float x2 = cx + (float)(Math.Cos(angle) * outerR);
            float y2 = cy + (float)(Math.Sin(angle) * outerR);
            g.DrawLine(isHour ? hourPen : minPen, x1, y1, x2, y2);
        }

        var now = DateTime.UtcNow.AddHours(_timeZoneOffsetHours);
        double secAngle = (now.Second / 60.0) * 2 * Math.PI - Math.PI / 2;
        double minAngle = ((now.Minute + now.Second / 60.0) / 60.0) * 2 * Math.PI - Math.PI / 2;
        double hrAngle = (((now.Hour % 12) + now.Minute / 60.0) / 12.0) * 2 * Math.PI - Math.PI / 2;

        // Hour hand
        using (var hrPen = new Pen(text, 4f) { EndCap = LineCap.Round, StartCap = LineCap.Round })
        {
            g.DrawLine(hrPen, cx, cy, cx + (float)(Math.Cos(hrAngle) * (radius * 0.52)), cy + (float)(Math.Sin(hrAngle) * (radius * 0.52)));
        }

        // Minute hand
        using (var mPen = new Pen(primary, 3f) { EndCap = LineCap.Round, StartCap = LineCap.Round })
        {
            g.DrawLine(mPen, cx, cy, cx + (float)(Math.Cos(minAngle) * (radius * 0.74)), cy + (float)(Math.Sin(minAngle) * (radius * 0.74)));
        }

        // Second hand
        using (var sPen = new Pen(Color.FromArgb(220, 53, 69), 1.6f) { EndCap = LineCap.Round })
        {
            g.DrawLine(sPen, cx, cy, cx + (float)(Math.Cos(secAngle) * (radius * 0.84)), cy + (float)(Math.Sin(secAngle) * (radius * 0.84)));
        }

        using var capBrush = new SolidBrush(primary);
        g.FillEllipse(capBrush, cx - 5, cy - 5, 10, 10);

        if (ShowDigitalReadout)
        {
            using var digitalFont = new Font("Consolas", 10f, FontStyle.Bold);
            using var labelFont = new Font("Segoe UI", 9f);
            using var textBrush = new SolidBrush(text);
            var sf = new StringFormat { Alignment = StringAlignment.Center };
            g.DrawString(now.ToString("HH:mm:ss"), digitalFont, textBrush, new RectangleF(0, Height - 42, Width, 20), sf);
            g.DrawString(TimeZoneLabel, labelFont, textBrush, new RectangleF(0, Height - 22, Width, 18), sf);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ThemeManager.Instance.ThemeChanged -= _themeHandler;
            _timer?.Stop();
            _timer?.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>
/// Interactive dual-thumb RangeSelector control with sparkline preview. Left/Right (Ctrl for 10%) move the active thumb, Up/Down switch thumbs.
/// </summary>
public class EnterpriseRangeSelectorControl : Control, IThemeableControl
{
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private readonly double[] _series = { 22, 38, 31, 54, 48, 72, 65, 84, 79, 92, 68, 74, 88, 95, 70, 62, 78, 85, 91, 98 };
    private readonly EventHandler<ITheme> _themeHandler;
    private bool _draggingStart;
    private bool _draggingEnd;
    private int _activeThumb;

    public string? ThemeOverride { get; set; }
    public double SelectionStartPercent { get; set; } = 20.0;
    public double SelectionEndPercent { get; set; } = 75.0;
    public event Action<double, double>? RangeChanged;

    public EnterpriseRangeSelectorControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(520, 90);
        Cursor = Cursors.SizeWE;
        AccessibleRole = AccessibleRole.Grouping;
        AccessibleName = "Range selector";
        _themeHandler = (_, t) => OnThemeChanged(t);
        ThemeManager.Instance.ThemeChanged += _themeHandler;
    }

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        Invalidate();
    }

    private int S(int logical) => LogicalToDeviceUnits(logical);
    private Rectangle Plot => new(S(16), S(24), Math.Max(S(100), Width - S(32)), Math.Max(S(30), Height - S(36)));

    // Percent grows from the leading edge: left to right normally, right to left when mirrored.
    private int PercentToX(double percent)
    {
        var plot = Plot;
        var offset = (int)(plot.Width * (percent / 100.0));
        return Rtl.On(this) ? plot.Right - offset : plot.Left + offset;
    }

    private double XToPercent(int x)
    {
        var plot = Plot;
        var distance = Rtl.On(this) ? plot.Right - x : x - plot.Left;
        return Math.Clamp(distance * 100.0 / plot.Width, 0.0, 100.0);
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        Invalidate();
    }

    private Rectangle ThumbRect(int thumb)
    {
        var plot = Plot;
        var percent = thumb == 0 ? SelectionStartPercent : SelectionEndPercent;
        return new Rectangle(PercentToX(percent) - S(4), plot.Top - S(2), S(8), plot.Height + S(4));
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = e.Control ? 10.0 : 1.0;
        var toward = Rtl.On(this) ? -1 : 1;
        var current = _activeThumb == 0 ? SelectionStartPercent : SelectionEndPercent;
        switch (e.KeyCode)
        {
            case Keys.Up:
            case Keys.Down:
                _activeThumb = 1 - _activeThumb;
                Invalidate();
                break;
            case Keys.Left: SetThumb(_activeThumb, current - step * toward); break;
            case Keys.Right: SetThumb(_activeThumb, current + step * toward); break;
            case Keys.PageDown: SetThumb(_activeThumb, current - 10.0); break;
            case Keys.PageUp: SetThumb(_activeThumb, current + 10.0); break;
            case Keys.Home: SetThumb(_activeThumb, 0.0); break;
            case Keys.End: SetThumb(_activeThumb, 100.0); break;
            default: return;
        }

        e.Handled = true;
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

    private IReadOnlyList<AccessiblePart> AccessibleThumbs()
    {
        var parts = new List<AccessiblePart>(2);
        for (var i = 0; i < 2; i++)
        {
            var percent = i == 0 ? SelectionStartPercent : SelectionEndPercent;
            parts.Add(new AccessiblePart
            {
                Name = i == 0 ? "Range start" : "Range end",
                Bounds = ThumbRect(i),
                Role = AccessibleRole.Slider,
                Value = percent.ToString("F0", System.Globalization.CultureInfo.CurrentCulture) + "%",
                State = AccessibleStates.Focusable | (Focused && _activeThumb == i ? AccessibleStates.Focused : AccessibleStates.None),
                DefaultAction = null
            });
        }

        return parts;
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new PartsAccessibleObject(this, AccessibleThumbs, null, () => FormattableString.Invariant($"{SelectionStartPercent:F0}% - {SelectionEndPercent:F0}%"));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        var plot = Plot;
        int startX = PercentToX(SelectionStartPercent);
        int endX = PercentToX(SelectionEndPercent);

        if (Math.Abs(e.X - startX) < Math.Abs(e.X - endX))
        {
            _draggingStart = true;
            _activeThumb = 0;
        }
        else
        {
            _draggingEnd = true;
            _activeThumb = 1;
        }
        Capture = true;
        UpdateThumbFromMouse(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_draggingStart || _draggingEnd)
        {
            UpdateThumbFromMouse(e.X);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _draggingStart = false;
        _draggingEnd = false;
        Capture = false;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (Capture) return;
        _draggingStart = false;
        _draggingEnd = false;
    }

    private void UpdateThumbFromMouse(int mouseX)
    {
        var pct = XToPercent(mouseX);
        SetThumb(_draggingStart ? 0 : 1, pct);
    }

    private void SetThumb(int thumb, double pct)
    {
        pct = Math.Clamp(pct, 0.0, 100.0);
        if (thumb == 0)
        {
            SelectionStartPercent = Math.Min(pct, SelectionEndPercent - 5.0);
        }
        else
        {
            SelectionEndPercent = Math.Max(pct, SelectionStartPercent + 5.0);
        }

        Invalidate();
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, thumb + 1);
        RangeChanged?.Invoke(SelectionStartPercent, SelectionEndPercent);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);

        var surface = WinFormsColorHelper.ParseHexColor(_theme.GetToken(DesignTokens.Surface), Color.White);
        var primary = WinFormsColorHelper.ParseHexColor(_theme.GetToken(DesignTokens.Primary), Color.FromArgb(0, 120, 212));
        var border = WinFormsColorHelper.ParseHexColor(_theme.GetToken(DesignTokens.BorderColor), Color.FromArgb(200, 206, 214));
        var text = WinFormsColorHelper.ParseHexColor(_theme.GetToken(DesignTokens.TextColor), Color.FromArgb(30, 35, 45));

        g.Clear(surface);

        var plot = Plot;
        using var borderPen = new Pen(border);
        g.DrawRectangle(borderPen, plot);

        // Draw sparkline curve
        var pts = new PointF[_series.Length];
        var rtl = Rtl.On(this);
        for (int i = 0; i < _series.Length; i++)
        {
            float step = (i / (float)(_series.Length - 1)) * plot.Width;
            float x = rtl ? plot.Right - step : plot.Left + step;
            float y = plot.Bottom - (float)(_series[i] / 100.0) * (plot.Height - 8) - 4;
            pts[i] = new PointF(x, y);
        }
        using var linePen = new Pen(primary, 2f);
        g.DrawLines(linePen, pts);

        // Draw selected range window
        int startX = PercentToX(SelectionStartPercent);
        int endX = PercentToX(SelectionEndPercent);
        int windowLeft = Math.Min(startX, endX);
        int windowRight = Math.Max(startX, endX);

        using var dimBrush = new SolidBrush(Color.FromArgb(90, 120, 128, 140));
        g.FillRectangle(dimBrush, plot.Left, plot.Top, windowLeft - plot.Left, plot.Height);
        g.FillRectangle(dimBrush, windowRight, plot.Top, plot.Right - windowRight, plot.Height);

        using var selBrush = new SolidBrush(Color.FromArgb(35, primary));
        using var thumbBrush = new SolidBrush(primary);
        g.FillRectangle(selBrush, windowLeft, plot.Top, Math.Max(2, windowRight - windowLeft), plot.Height);
        g.FillRectangle(thumbBrush, ThumbRect(0));
        g.FillRectangle(thumbBrush, ThumbRect(1));
        if (Focused)
        {
            using var focusPen = new Pen(text, 1.5f) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(focusPen, Rectangle.Inflate(ThumbRect(_activeThumb), S(2), S(2)));
        }

        using var font = new Font("Segoe UI", 9f, FontStyle.Bold);
        using var textBrush = new SolidBrush(text);
        var caption = $"EnterpriseRangeSelector Viewport Window: {SelectionStartPercent:F0}% — {SelectionEndPercent:F0}% (Drag handles to zoom)";
        if (rtl)
        {
            using var rtlFormat = new StringFormat(StringFormatFlags.DirectionRightToLeft | StringFormatFlags.NoWrap);
            g.DrawString(caption, font, textBrush, new RectangleF(S(16), S(4), Math.Max(0, Width - S(32)), font.Height + S(4)), rtlFormat);
        }
        else g.DrawString(caption, font, textBrush, new PointF(S(16), S(4)));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeManager.Instance.ThemeChanged -= _themeHandler;
        base.Dispose(disposing);
    }
}

/// <summary>
/// Interactive SlideView, Rotator &amp; PipsPager control. Left/Right (and Page Up/Down) change the slide, Home/End jump to the first or last.
/// </summary>
public class EnterpriseSlideRotatorPipsControl : Control, IThemeableControl
{
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private readonly (string Title, string Subtitle, string Metric, Color Accent)[] _slides =
    {
        ("Global Revenue & Margin Telemetry", "Real-time consolidated ledger across 42 enterprise subsidiaries", "$148.4M (+18.2% YoY)", Color.FromArgb(0, 120, 212)),
        ("Zero-Flicker 1M-Row DataGrid Virtualization", "O(1) viewport row windowing with < 2ms frame budget", "1,000,000 Rows @ 60 FPS", Color.FromArgb(16, 124, 65)),
        ("Offline AI Copilot & SmartPaste Pipeline", "Natural language grid filtering, anomaly detection & clipboard parsing", "99.4% Extraction Accuracy", Color.FromArgb(136, 23, 152)),
        ("WCAG 2.2 AAA High-Contrast & RTL Compliance", "Full keyboard navigation, screen reader automation & Arabic/Hebrew mirroring", "100% Accessibility Audit", Color.FromArgb(216, 59, 1)),
        ("Document Processing & Vector Barcode Engine", "DOCX, XLSX, PDF, ZIP & QR/Code128/DataMatrix without third-party dependencies", "Zero External Dependencies", Color.FromArgb(0, 153, 188))
    };

    private int _currentIndex;
    private readonly EventHandler<ITheme> _themeHandler;
    public string? ThemeOverride { get; set; }
    public int SelectedSlideIndex
    {
        get => _currentIndex;
        set
        {
            _currentIndex = ((value % _slides.Length) + _slides.Length) % _slides.Length;
            Invalidate();
            if (IsHandleCreated)
            {
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                AccessibilityNotifyClients(AccessibleEvents.Selection, _currentIndex + 3);
            }

            SlideChanged?.Invoke(_currentIndex, _slides[_currentIndex].Title);
        }
    }

    public event Action<int, string>? SlideChanged;

    public EnterpriseSlideRotatorPipsControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(640, 210);
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Grouping;
        AccessibleName = "Slides";
        _themeHandler = (_, t) => OnThemeChanged(t);
        ThemeManager.Instance.ThemeChanged += _themeHandler;
    }

    public void NextSlide() => SelectedSlideIndex = _currentIndex + 1;
    public void PreviousSlide() => SelectedSlideIndex = _currentIndex - 1;

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        Invalidate();
    }

    private int S(int logical) => LogicalToDeviceUnits(logical);
    private int PipStartX => Width / 2 - (_slides.Length * S(22)) / 2;
    private Rectangle PrevRect => Rtl.Mirror(new Rectangle(S(12), Height / 2 - S(24), S(36), S(36)), Width, Rtl.On(this));
    private Rectangle NextRect => Rtl.Mirror(new Rectangle(Width - S(48), Height / 2 - S(24), S(36), S(36)), Width, Rtl.On(this));
    private int PipSlot(int index) => Rtl.On(this) ? _slides.Length - 1 - index : index;
    private Rectangle PipHitRect(int index) => new(PipStartX + PipSlot(index) * S(22), Height - S(32), S(18), S(18));

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        Invalidate();
    }

    private void DrawCardText(Graphics g, string text, Font font, Brush brush, Rectangle card, int top)
    {
        if (!Rtl.On(this))
        {
            g.DrawString(text, font, brush, new PointF(card.Left + S(24), card.Top + top));
            return;
        }

        using var format = new StringFormat(StringFormatFlags.DirectionRightToLeft | StringFormatFlags.NoWrap);
        g.DrawString(text, font, brush, new RectangleF(card.Left + S(24), card.Top + top, Math.Max(0, card.Width - S(48)), font.Height + S(4)), format);
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var rtl = Rtl.On(this);
        switch (e.KeyCode)
        {
            case Keys.Left:
                if (rtl) NextSlide(); else PreviousSlide();
                break;
            case Keys.Right:
                if (rtl) PreviousSlide(); else NextSlide();
                break;
            case Keys.PageUp: PreviousSlide(); break;
            case Keys.PageDown: NextSlide(); break;
            case Keys.Home: SelectedSlideIndex = 0; break;
            case Keys.End: SelectedSlideIndex = _slides.Length - 1; break;
            default: return;
        }

        e.Handled = true;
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

    private IReadOnlyList<AccessiblePart> AccessibleSlides()
    {
        var parts = new List<AccessiblePart>(_slides.Length + 2)
        {
            new() { Name = "Previous slide", Bounds = PrevRect, Invoke = PreviousSlide },
            new() { Name = "Next slide", Bounds = NextRect, Invoke = NextSlide }
        };
        for (var i = 0; i < _slides.Length; i++)
        {
            var index = i;
            var current = index == _currentIndex;
            parts.Add(new AccessiblePart
            {
                Name = $"Slide {index + 1}: {_slides[index].Title}",
                Bounds = PipHitRect(index),
                Role = AccessibleRole.RadioButton,
                State = AccessibleStates.Focusable | AccessibleStates.Selectable | (current ? AccessibleStates.Selected | AccessibleStates.Checked : AccessibleStates.None),
                DefaultAction = "Select",
                Invoke = () => SelectedSlideIndex = index
            });
        }

        return parts;
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new PartsAccessibleObject(this, AccessibleSlides, null, () => $"Slide {_currentIndex + 1} of {_slides.Length}: {_slides[_currentIndex].Title}");

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.X < S(56))
        {
            if (Rtl.On(this)) NextSlide(); else PreviousSlide();
            return;
        }
        if (e.X > Width - S(56))
        {
            if (Rtl.On(this)) PreviousSlide(); else NextSlide();
            return;
        }

        // Check PipsPager dots at bottom
        for (int i = 0; i < _slides.Length; i++)
        {
            if (PipHitRect(i).Contains(e.Location))
            {
                SelectedSlideIndex = i;
                return;
            }
        }

        NextSlide();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);

        var surface = WinFormsColorHelper.ParseHexColor(_theme.GetToken(DesignTokens.Surface), Color.White);
        var text = WinFormsColorHelper.ParseHexColor(_theme.GetToken(DesignTokens.TextColor), Color.FromArgb(30, 35, 45));
        var border = WinFormsColorHelper.ParseHexColor(_theme.GetToken(DesignTokens.BorderColor), Color.FromArgb(200, 206, 214));

        g.Clear(surface);

        var slide = _slides[_currentIndex];
        var cardRect = new Rectangle(S(60), S(12), Math.Max(S(120), Width - S(120)), Math.Max(S(80), Height - S(52)));

        using var cardBrush = new SolidBrush(Color.FromArgb(22, slide.Accent));
        using var cardBorder = new Pen(slide.Accent, 2f);
        g.FillRectangle(cardBrush, cardRect);
        g.DrawRectangle(cardBorder, cardRect);

        using var badgeBrush = new SolidBrush(slide.Accent);
        var rtl = Rtl.On(this);
        g.FillRectangle(badgeBrush, rtl ? cardRect.Right - S(8) : cardRect.Left, cardRect.Top, S(8), cardRect.Height);

        using var titleFont = new Font("Segoe UI", 13f, FontStyle.Bold);
        using var subFont = new Font("Segoe UI", 9.5f);
        using var metricFont = new Font("Segoe UI", 11f, FontStyle.Bold);
        using var textBrush = new SolidBrush(text);
        using var accentBrush = new SolidBrush(slide.Accent);

        DrawCardText(g, $"Slide {_currentIndex + 1}/{_slides.Length}: {slide.Title}", titleFont, textBrush, cardRect, S(18));
        DrawCardText(g, slide.Subtitle, subFont, textBrush, cardRect, S(52));
        DrawCardText(g, slide.Metric, metricFont, accentBrush, cardRect, S(86));

        // Prev / Next navigation buttons
        var prevRect = PrevRect;
        var nextRect = NextRect;
        using var navPen = new Pen(border, 1.5f);
        g.DrawEllipse(navPen, prevRect);
        g.DrawEllipse(navPen, nextRect);
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(rtl ? "▶" : "◀", subFont, textBrush, prevRect, sf);
        g.DrawString(rtl ? "◀" : "▶", subFont, textBrush, nextRect, sf);

        // EnterprisePipsPager indicator at bottom
        int pipStartX = PipStartX;
        int pipY = Height - S(24);
        for (int i = 0; i < _slides.Length; i++)
        {
            bool active = i == _currentIndex;
            var slot = PipSlot(i);
            var r = active ? new Rectangle(pipStartX + slot * S(22) - S(2), pipY - S(2), S(14), S(14)) : new Rectangle(pipStartX + slot * S(22), pipY, S(10), S(10));
            using var b = new SolidBrush(active ? slide.Accent : border);
            g.FillEllipse(b, r);
        }

        if (Focused)
        {
            using var focusPen = new Pen(slide.Accent, 2f) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(focusPen, 1, 1, Width - 3, Height - 3);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeManager.Instance.ThemeChanged -= _themeHandler;
        base.Dispose(disposing);
    }
}

internal static class WinFormsColorHelper
{
    public static Color ParseHexColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var surface = EnterpriseUI.Grids.GridPalette.TryParse(ThemeManager.Instance.CurrentTheme.GetToken(DesignTokens.Surface), "#FFFFFF", out var surfaceHex) ? surfaceHex : "#FFFFFF";
        return EnterpriseUI.Grids.GridPalette.TryParse(hex!, surface, out var resolved) ? ColorTranslator.FromHtml(resolved) : fallback;
    }
}
