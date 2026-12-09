using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Scheduling;
using EnterpriseUI.Theming;
using EnterpriseUI.WinForms;

namespace EnterpriseUI.WinForms;

/// <summary>
/// Scheduler view. Day shows one day, WorkWeek Monday to Friday and every other view a full week starting on the culture's first day.
/// Arrow keys, Home and End select appointments in time order; Page Up/Page Down move one period.
/// </summary>
public class EnterpriseSchedulerControl : Control, IThemeableControl
{
    private readonly EnterpriseScheduler _scheduler = new();
    private readonly EventHandler<ITheme> _themeHandler;
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private Appointment? _selectedAppointment;
    public string? ThemeOverride { get; set; }

    public DateTime SelectedDate
    {
        get => _scheduler.SelectedDate;
        set { _scheduler.SelectedDate = value; Invalidate(); }
    }

    public SchedulerViewType ActiveView
    {
        get => _scheduler.ActiveView;
        set { _scheduler.ActiveView = value; Invalidate(); }
    }

    public List<Appointment> Appointments => _scheduler.Appointments;
    public List<SchedulerResource> Resources => _scheduler.Resources;

    public TimeSpan DayStartTime
    {
        get => _scheduler.DayStartTime;
        set { _scheduler.DayStartTime = value; Invalidate(); }
    }

    public TimeSpan DayEndTime
    {
        get => _scheduler.DayEndTime;
        set { _scheduler.DayEndTime = value; Invalidate(); }
    }

    public int TimeSlotMinutes
    {
        get => _scheduler.TimeSlotMinutes;
        set { _scheduler.TimeSlotMinutes = value; Invalidate(); }
    }

    public string? AriaLabel
    {
        get => _scheduler.AriaLabel;
        set
        {
            _scheduler.AriaLabel = value;
            UpdateAccessibleName();
        }
    }

    public Appointment? SelectedAppointment
    {
        get => _selectedAppointment;
        set => SelectAppointment(value);
    }

    public event EventHandler? SelectedAppointmentChanged;

    private readonly struct SchedulerLayout
    {
        public readonly int TimeColW;
        public readonly int HeaderH;
        public readonly int DayCount;
        public readonly float DayColW;
        public readonly TimeSpan DayStart;
        public readonly TimeSpan DayEnd;
        public readonly float PxPerMinute;
        public readonly DateTime FirstDate;

        public SchedulerLayout(int timeColW, int headerH, int dayCount, float dayColW, TimeSpan dayStart, TimeSpan dayEnd, float pxPerMinute, DateTime firstDate)
        {
            TimeColW = timeColW;
            HeaderH = headerH;
            DayCount = dayCount;
            DayColW = dayColW;
            DayStart = dayStart;
            DayEnd = dayEnd;
            PxPerMinute = pxPerMinute;
            FirstDate = firstDate;
        }

        public double TotalMinutes => (DayEnd - DayStart).TotalMinutes;
    }

    public EnterpriseSchedulerControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);

        DoubleBuffered = true;
        TabStop = true;
        Size = new Size(680, 420);
        Font = new Font("Segoe UI", 10f);
        AccessibleRole = AccessibleRole.List;
        UpdateAccessibleName();

        _scheduler.SelectedDate = DateTime.Today;
        _scheduler.ActiveView = SchedulerViewType.Week;

        // Default appointments
        _scheduler.Appointments.Add(new Appointment
        {
            Subject = "Executive Quarterly Review",
            Start = DateTime.Today.AddHours(9),
            End = DateTime.Today.AddHours(10.5),
            Color = "#0078d4",
            Location = "Boardroom A"
        });
        _scheduler.Appointments.Add(new Appointment
        {
            Subject = "Architecture Alignment & Design",
            Start = DateTime.Today.AddHours(11),
            End = DateTime.Today.AddHours(12.5),
            Color = "#107c10",
            Location = "Virtual Teams"
        });
        _scheduler.Appointments.Add(new Appointment
        {
            Subject = "Release Verification Sprint",
            Start = DateTime.Today.AddDays(1).AddHours(14),
            End = DateTime.Today.AddDays(1).AddHours(16),
            Color = "#d13438",
            Location = "QA Lab 3"
        });

        _themeHandler = (_, newTheme) => OnThemeChanged(newTheme);
        ThemeManager.Instance.ThemeChanged += _themeHandler;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeManager.Instance.ThemeChanged -= _themeHandler;
        base.Dispose(disposing);
    }

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        Invalidate();
    }

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    private bool IsRtl => RightToLeft == RightToLeft.Yes;

    // In RTL the time gutter is on the right and the first day is next to it.
    private float ColumnLeft(in SchedulerLayout layout, int day) =>
        IsRtl ? Width - layout.TimeColW - (day + 1) * layout.DayColW : layout.TimeColW + day * layout.DayColW;

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        Invalidate();
    }

    private void UpdateAccessibleName()
    {
        AccessibleName = string.IsNullOrWhiteSpace(_scheduler.AriaLabel) ? "Schedule" : _scheduler.AriaLabel;
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
    }

    private static TimeSpan ClampTime(TimeSpan value) =>
        value < TimeSpan.Zero ? TimeSpan.Zero : value > TimeSpan.FromHours(24) ? TimeSpan.FromHours(24) : value;

    private int PeriodDays => _scheduler.ActiveView switch
    {
        SchedulerViewType.Day => 1,
        SchedulerViewType.WorkWeek => 5,
        _ => 7
    };

    private DateTime FirstVisibleDate()
    {
        var date = _scheduler.SelectedDate.Date;
        switch (_scheduler.ActiveView)
        {
            case SchedulerViewType.Day:
                return date;
            case SchedulerViewType.WorkWeek:
                return date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
            default:
                var first = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
                return date.AddDays(-(((int)date.DayOfWeek - (int)first + 7) % 7));
        }
    }

    private SchedulerLayout GetLayout()
    {
        var start = ClampTime(_scheduler.DayStartTime);
        var end = ClampTime(_scheduler.DayEndTime);
        if (end <= start)
        {
            start = TimeSpan.FromHours(8);
            end = TimeSpan.FromHours(18);
        }

        var timeColW = S(72);
        var headerH = S(36);
        var days = PeriodDays;
        var dayColW = Math.Max(1f, (Width - timeColW) / (float)days);
        var pxPerMinute = Math.Max(1, Height - headerH) / (float)(end - start).TotalMinutes;
        return new SchedulerLayout(timeColW, headerH, days, dayColW, start, end, pxPerMinute, FirstVisibleDate());
    }

    private int SlotMinutes(in SchedulerLayout layout)
    {
        var slot = _scheduler.TimeSlotMinutes <= 0 ? 30 : Math.Min(_scheduler.TimeSlotMinutes, 24 * 60);
        return slot * layout.PxPerMinute < S(6) ? 60 : slot;
    }

    // Appointments clipped to the visible hours, ordered by start time; one entry per day an appointment spans.
    private List<KeyValuePair<Appointment, RectangleF>> LayoutAppointments(in SchedulerLayout layout)
    {
        var result = new List<KeyValuePair<Appointment, RectangleF>>();
        foreach (var appt in _scheduler.Appointments.OrderBy(a => a.Start).ThenBy(a => a.End))
        {
            for (var d = 0; d < layout.DayCount; d++)
            {
                var from = layout.FirstDate.AddDays(d) + layout.DayStart;
                var to = layout.FirstDate.AddDays(d) + layout.DayEnd;
                var segStart = appt.Start > from ? appt.Start : from;
                var segEnd = appt.End < to ? appt.End : to;
                if (segEnd <= segStart) continue;

                var x = ColumnLeft(layout, d) + S(4);
                var y = layout.HeaderH + (float)((segStart - from).TotalMinutes * layout.PxPerMinute) + S(2);
                var h = Math.Max(S(18), (float)((segEnd - segStart).TotalMinutes * layout.PxPerMinute) - S(4));
                result.Add(new KeyValuePair<Appointment, RectangleF>(appt, new RectangleF(x, y, Math.Max(1f, layout.DayColW - S(8)), h)));
            }
        }

        return result;
    }

    private List<Appointment> VisibleAppointments() =>
        LayoutAppointments(GetLayout()).Select(pair => pair.Key).Distinct().ToList();

    private Rectangle AppointmentBounds(Appointment appointment)
    {
        var entry = LayoutAppointments(GetLayout()).FirstOrDefault(pair => ReferenceEquals(pair.Key, appointment));
        return entry.Key == null ? Rectangle.Empty : Rectangle.Round(entry.Value);
    }

    private void SelectAppointment(Appointment? appointment)
    {
        if (appointment != null && !_scheduler.Appointments.Contains(appointment)) appointment = null;
        if (ReferenceEquals(appointment, _selectedAppointment)) return;
        _selectedAppointment = appointment;
        if (appointment != null && IsHandleCreated)
        {
            var index = VisibleAppointments().IndexOf(appointment);
            if (index >= 0)
            {
                AccessibilityNotifyClients(AccessibleEvents.Focus, index);
                AccessibilityNotifyClients(AccessibleEvents.Selection, index);
            }
        }

        SelectedAppointmentChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) switch
    {
        Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown => true,
        _ => base.IsInputKey(keyData)
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.PageUp or Keys.PageDown)
        {
            SelectedDate = _scheduler.SelectedDate.AddDays(e.KeyCode == Keys.PageUp ? -PeriodDays : PeriodDays);
            e.Handled = true;
            return;
        }

        var visible = VisibleAppointments();
        if (visible.Count == 0) return;
        var current = _selectedAppointment == null ? -1 : visible.IndexOf(_selectedAppointment);
        int target;
        switch (Rtl.FlipArrow(e.KeyCode, IsRtl))
        {
            case Keys.Down:
            case Keys.Right: target = current + 1; break;
            case Keys.Up:
            case Keys.Left: target = current < 0 ? visible.Count - 1 : current - 1; break;
            case Keys.Home: target = 0; break;
            case Keys.End: target = visible.Count - 1; break;
            default: return;
        }

        SelectAppointment(visible[Math.Clamp(target, 0, visible.Count - 1)]);
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;

        var entries = LayoutAppointments(GetLayout());
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            if (entries[i].Value.Contains(e.Location))
            {
                SelectAppointment(entries[i].Key);
                return;
            }
        }

        SelectAppointment(null);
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

    protected override AccessibleObject CreateAccessibilityInstance() => new SpecializedAccessibleObject(
        this, AccessibleRole.List,
        count: () => VisibleAppointments().Count,
        child: CreateAppointmentAccessible,
        selected: () => _selectedAppointment == null ? -1 : VisibleAppointments().IndexOf(_selectedAppointment),
        value: () =>
        {
            var first = FirstVisibleDate();
            return $"{first.ToString("d", CultureInfo.CurrentCulture)} to {first.AddDays(PeriodDays - 1).ToString("d", CultureInfo.CurrentCulture)}";
        });

    private AccessibleObject? CreateAppointmentAccessible(SpecializedAccessibleObject parent, int index)
    {
        var appointment = VisibleAppointments().ElementAtOrDefault(index);
        if (appointment == null) return null;
        return new SpecializedItemAccessibleObject(
            this, parent, index, AccessibleRole.ListItem,
            () => appointment.Subject,
            () => AppointmentBounds(appointment),
            value: () => $"{appointment.Start.ToString("g", CultureInfo.CurrentCulture)} to {appointment.End.ToString("g", CultureInfo.CurrentCulture)}",
            description: () => string.Join(", ", new[] { appointment.Location, appointment.Description }.Where(s => !string.IsNullOrEmpty(s))),
            selected: () => ReferenceEquals(_selectedAppointment, appointment),
            onSelect: () => SelectAppointment(appointment),
            defaultAction: "Select");
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var bg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Surface, Color.White);
        var fg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.TextColor, Color.Black);
        var border = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.BorderColor, Color.FromArgb(220, 220, 220));
        var surfaceAlt = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.SurfaceAlt, Color.FromArgb(245, 245, 245));
        var primary = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Primary, Color.FromArgb(0, 120, 215));

        g.Clear(bg);

        var layout = GetLayout();
        var timeColWidth = layout.TimeColW;
        var headerHeight = layout.HeaderH;
        var daysCount = layout.DayCount;
        var dayColWidth = layout.DayColW;

        using var borderPen = new Pen(border);
        using var textBrush = new SolidBrush(fg);
        using var boldFont = new Font(Font, FontStyle.Bold);
        using var clipFormat = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap | (IsRtl ? StringFormatFlags.DirectionRightToLeft : 0) };

        // Draw Time Slots
        using (var gridPen = new Pen(Color.FromArgb(60, border)))
        using (var timeBrush = new SolidBrush(Color.FromArgb(120, fg)))
        {
            var slot = SlotMinutes(layout);
            var slotPx = slot * layout.PxPerMinute;
            var minLabelGap = Font.Height + S(2);
            for (var minute = 0.0; minute < layout.TotalMinutes; minute += slot)
            {
                var y = headerHeight + (float)(minute * layout.PxPerMinute);
                g.DrawLine(gridPen, 0, y, Width, y);

                var time = layout.DayStart + TimeSpan.FromMinutes(minute);
                if (slotPx >= minLabelGap || time.Minutes == 0)
                {
                    g.DrawString(DateTime.Today.Add(time).ToString("t", CultureInfo.CurrentCulture), Font, timeBrush, new RectangleF(IsRtl ? Width - timeColWidth : S(6), y + S(2), timeColWidth - S(6), Font.Height + S(2)), clipFormat);
                }
            }
        }

        // Draw Header
        using (var headerBrush = new SolidBrush(surfaceAlt))
        {
            g.FillRectangle(headerBrush, 0, 0, Width, headerHeight);
            g.DrawLine(borderPen, 0, headerHeight, Width, headerHeight);

            // Time column header
            g.DrawString("Time", boldFont, textBrush, IsRtl ? new RectangleF(Width - timeColWidth, S(10), timeColWidth - S(12), boldFont.Height + S(2)) : new RectangleF(S(12), S(10), timeColWidth - S(12), boldFont.Height + S(2)), clipFormat);
            var gutterX = IsRtl ? Width - timeColWidth : timeColWidth;
            g.DrawLine(borderPen, gutterX, 0, gutterX, Height);

            // Day headers
            for (var d = 0; d < daysCount; d++)
            {
                var curDay = layout.FirstDate.AddDays(d);
                var x = ColumnLeft(layout, d);
                g.DrawLine(borderPen, x, 0, x, Height);
                var title = curDay.ToString("ddd, MMM d", CultureInfo.CurrentCulture);
                g.DrawString(title, boldFont, textBrush, new RectangleF(IsRtl ? x + S(2) : x + S(8), S(10), dayColWidth - S(10), boldFont.Height + S(2)), clipFormat);
            }
        }

        // Draw Appointments
        using var titleBrush = new SolidBrush(Color.FromArgb(30, 30, 30));
        using var locFont = new Font(Font.FontFamily, 9f);
        using var focusPen = new Pen(primary, Chrome.FocusWidthFor(g));
        foreach (var entry in LayoutAppointments(layout))
        {
            var appt = entry.Key;
            var apptRect = entry.Value;
            var apptColor = SpecializedSupport.ParseColor(appt.Color, primary);
            var selected = ReferenceEquals(appt, _selectedAppointment);

            using var fillBrush = new SolidBrush(Color.FromArgb(selected ? 90 : 40, apptColor));
            using var barBrush = new SolidBrush(apptColor);
            using var apptPen = new Pen(apptColor, selected ? 2f : 1f);

            g.FillRoundedRectangle(fillBrush, apptRect, S(4));
            g.DrawRoundedRectangle(apptPen, apptRect, S(4));
            // Color accent bar on the leading edge
            g.FillRectangle(barBrush, IsRtl ? apptRect.Right - S(4) : apptRect.X, apptRect.Y, S(4), apptRect.Height);
            if (selected && Focused) g.DrawRoundedRectangle(focusPen, RectangleF.Inflate(apptRect, S(2), S(2)), S(5));

            var textWidth = Math.Max(1f, apptRect.Width - S(12));
            var textX = IsRtl ? apptRect.X + S(4) : apptRect.X + S(8);
            g.DrawString(appt.Subject, boldFont, titleBrush, new RectangleF(textX, apptRect.Y + S(4), textWidth, Math.Min(boldFont.Height + S(2), apptRect.Height - S(4))), clipFormat);
            if (!string.IsNullOrEmpty(appt.Location) && apptRect.Height >= boldFont.Height + locFont.Height + S(8))
            {
                g.DrawString(appt.Location, locFont, titleBrush, new RectangleF(textX, apptRect.Y + S(4) + boldFont.Height, textWidth, locFont.Height + S(2)), clipFormat);
            }
        }
    }
}
