using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

/// <summary>One line of an <see cref="EnterpriseInfoGroupControl"/>: a description, a value and an optional unit.</summary>
public sealed class InfoGroupRow
{
    public InfoGroupRow(string description, string value = "", string unit = "", string key = "")
    {
        Description = description;
        Value = value;
        Unit = unit;
        Key = key.Length > 0 ? key : description;
    }

    public string Key { get; }
    public string Description { get; set; }
    public string Value { get; set; }
    public string Unit { get; set; }

    /// <summary>The value differs from what is stored; it is shown in the modified colour.</summary>
    public bool Modified { get; set; }
}

public enum InfoGroupLayout
{
    /// <summary>One description and value per line under the title.</summary>
    Rows,

    /// <summary>Descriptions and values flow left to right and wrap onto further lines.</summary>
    Inline
}

/// <summary>A titled group of read-only facts (description, value, unit): parameter set and batch information, statistics, machine data.</summary>
public class EnterpriseInfoGroupControl : EnterpriseControlBase
{
    private readonly List<InfoGroupRow> _rows = new();
    private string _title = string.Empty;
    private InfoGroupLayout _layout = InfoGroupLayout.Rows;
    private bool _upperCaseTitle = true;
    private bool _showTitle = true;
    private bool _alternate = true;
    private Color _modifiedColor = Color.Empty;

    public EnterpriseInfoGroupControl()
    {
        Size = new Size(280, 160);
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.Table;
    }

    [DefaultValue("")]
    [Localizable(true)]
    public string Title
    {
        get => _title;
        set { _title = value ?? string.Empty; Invalidate(); }
    }

    [DefaultValue(true)]
    public bool ShowTitle
    {
        get => _showTitle;
        set { _showTitle = value; Invalidate(); }
    }

    [DefaultValue(true)]
    public bool UpperCaseTitle
    {
        get => _upperCaseTitle;
        set { _upperCaseTitle = value; Invalidate(); }
    }

    [DefaultValue(InfoGroupLayout.Rows)]
    public InfoGroupLayout Layout
    {
        get => _layout;
        set { _layout = value; Invalidate(); }
    }

    /// <summary>Alternate rows are tinted.</summary>
    [DefaultValue(true)]
    public bool AlternateRows
    {
        get => _alternate;
        set { _alternate = value; Invalidate(); }
    }

    public Color ModifiedColor
    {
        get => _modifiedColor;
        set { _modifiedColor = value; Invalidate(); }
    }

    private bool ShouldSerializeModifiedColor() => !_modifiedColor.IsEmpty;
    private void ResetModifiedColor() => ModifiedColor = Color.Empty;

    [Browsable(false)]
    public IReadOnlyList<InfoGroupRow> Rows => _rows;

    /// <summary>Replaces the rows with one row per description.</summary>
    public void Init(string title, params string[] descriptions)
    {
        _title = title ?? string.Empty;
        _rows.Clear();
        foreach (var d in descriptions) _rows.Add(new InfoGroupRow(d));
        Invalidate();
    }

    public InfoGroupRow AddRow(string description, string value = "", string unit = "", string key = "")
    {
        var row = new InfoGroupRow(description, value, unit, key);
        _rows.Add(row);
        Invalidate();
        return row;
    }

    public void ClearRows()
    {
        _rows.Clear();
        Invalidate();
    }

    /// <summary>Sets the value of a row by index; out-of-range indices are ignored.</summary>
    public void SetValue(int index, string value, bool modified = false, string? unit = null)
    {
        if (index < 0 || index >= _rows.Count) return;
        _rows[index].Value = value;
        _rows[index].Modified = modified;
        if (unit != null) _rows[index].Unit = unit;
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
    }

    public bool SetValue(string key, string value, bool modified = false, string? unit = null)
    {
        var index = _rows.FindIndex(r => string.Equals(r.Key, key, StringComparison.Ordinal));
        if (index < 0) return false;
        SetValue(index, value, modified, unit);
        return true;
    }

    private int RowHeight => Font.Height + S(8);
    private int TitleHeight => _showTitle && _title.Length > 0 ? BoldFont.Height + S(12) : 0;

    public override Size GetPreferredSize(Size proposedSize) => new(Math.Max(S(160), Width), TitleHeight + (_layout == InfoGroupLayout.Rows ? _rows.Count * RowHeight : InlineLines(Width) * RowHeight) + S(6));

    private int InlineLines(int width)
    {
        var lines = 1;
        var x = 0;
        foreach (var row in _rows)
        {
            var w = Chrome.MeasureText(ItemText(row), Font) + S(24);
            if (x > 0 && x + w > width - S(8)) { lines++; x = 0; }
            x += w;
        }

        return lines;
    }

    private static string ItemText(InfoGroupRow row) => $"{row.Description}: {row.Value}{(row.Unit.Length > 0 ? " " + row.Unit : string.Empty)}";

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => string.Join("; ", _rows.Select(ItemText)), name: () => _title);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var surface = Parent?.BackColor ?? c.Surface;
        g.Clear(surface);
        var y = 0;
        if (TitleHeight > 0)
        {
            var title = _upperCaseTitle ? _title.ToUpper(CultureInfo.CurrentCulture) : _title;
            Chrome.DrawText(g, title, BoldFont, new Rectangle(S(4), 0, Width - S(8), TitleHeight - S(4)), c.Text, ContentAlignment.MiddleLeft, rightToLeft: RightToLeft, back: surface);
            using var line = new Pen(c.Primary, Math.Max(2f, S(2)));
            g.DrawLine(line, 0, TitleHeight - S(2), Width, TitleHeight - S(2));
            y = TitleHeight;
        }

        var modified = _modifiedColor.IsEmpty ? c.Warning : _modifiedColor;
        if (_layout == InfoGroupLayout.Rows)
        {
            for (var i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                var r = new Rectangle(0, y + i * RowHeight, Width, RowHeight);
                var back = _alternate && i % 2 == 1 ? Chrome.Blend(c.Surface, c.Alt, 0.7) : surface;
                using (var brush = new SolidBrush(back)) g.FillRectangle(brush, r);
                var unit = row.Unit.Length > 0 ? Chrome.MeasureText(row.Unit, Font) + S(8) : 0;
                var left = RightToLeft == RightToLeft.Yes ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
                var right = RightToLeft == RightToLeft.Yes ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight;
                Chrome.DrawText(g, row.Description, Font, new Rectangle(r.X + S(6), r.Y, r.Width / 2 - S(6), r.Height), c.Muted, left, rightToLeft: RightToLeft, back: back);
                Chrome.DrawText(g, row.Value, BoldFont, new Rectangle(r.X + r.Width / 2, r.Y, r.Width / 2 - unit - S(6), r.Height), row.Modified ? modified : c.Text, right, rightToLeft: RightToLeft, back: back);
                if (unit > 0) Chrome.DrawText(g, row.Unit, Font, new Rectangle(r.Right - unit - S(6), r.Y, unit, r.Height), c.Muted, left, rightToLeft: RightToLeft, back: back);
            }

            return;
        }

        var x = S(6);
        foreach (var row in _rows)
        {
            var text = ItemText(row);
            var w = Chrome.MeasureText(text, BoldFont) + S(24);
            if (x > S(6) && x + w > Width - S(8))
            {
                x = S(6);
                y += RowHeight;
            }

            var desc = row.Description + ": ";
            var dw = Chrome.MeasureText(desc, Font);
            Chrome.DrawText(g, desc, Font, new Rectangle(x, y, dw + S(4), RowHeight), c.Muted, back: surface);
            Chrome.DrawText(g, row.Value + (row.Unit.Length > 0 ? " " + row.Unit : string.Empty), BoldFont, new Rectangle(x + dw, y, w, RowHeight), row.Modified ? modified : c.Text, back: surface);
            x += w + dw;
        }
    }
}

public sealed class TimeFilterChangedEventArgs : EventArgs
{
    public TimeFilterChangedEventArgs(DateTime start, DateTime end, TimeFilterSpan span)
    {
        Start = start;
        End = end;
        Span = span;
    }

    public DateTime Start { get; }
    public DateTime End { get; }
    public TimeFilterSpan Span { get; }
    public TimeGranularity Granularity => (End - Start).TotalDays switch { > 59 => TimeGranularity.Months, > 2 => TimeGranularity.Days, _ => TimeGranularity.Hours };
}

/// <summary>
/// Chooses a time window: day, week (starting Monday), month, year or a custom span, with back and forward buttons and the current range shown in the middle.
/// The window never moves into the future and never before <see cref="RangeStartLimit"/>. The Custom choice opens a dialog for the start and the length.
/// </summary>
[DefaultEvent("TimeFilterChanged")]
public class EnterpriseTimeFilterControl : EnterpriseControlBase
{
    private readonly TimeFilterModel _model;
    private readonly EnterpriseButtonControl _back = new() { Text = "‹", Variant = EnterpriseButtonVariant.Outline, AccessibleName = "Previous period" };
    private readonly EnterpriseButtonControl _forward = new() { Text = "›", Variant = EnterpriseButtonVariant.Outline, AccessibleName = "Next period" };
    private readonly EnterpriseItemSliderControl _span = new() { ItemSize = 70, AccessibleName = "Period" };
    private bool _syncing;

    public EnterpriseTimeFilterControl() : this(DateTime.Now)
    {
    }

    public EnterpriseTimeFilterControl(DateTime now)
    {
        _model = new TimeFilterModel(now);
        Size = new Size(700, 38);
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        _span.SetItems(new[] { "Day", "Week", "Month", "Year", "Custom" }, 0);
        _span.SelectedIndexChanged += (_, _) => OnSpanSelected();
        _back.Click += (_, _) => { _model.Back(); };
        _forward.Click += (_, _) => { _model.Forward(); };
        _model.Changed += (_, _) =>
        {
            UpdateButtons();
            Invalidate();
            if (!_syncing) TimeFilterChanged?.Invoke(this, new TimeFilterChangedEventArgs(_model.RangeStart, _model.RangeEnd, _model.Span));
        };
        Controls.Add(_back);
        Controls.Add(_forward);
        Controls.Add(_span);
        UpdateButtons();
        LayoutParts();
    }

    [Browsable(false)]
    public TimeFilterModel Model => _model;

    [Browsable(false)]
    public DateTime RangeStart => _model.RangeStart;

    [Browsable(false)]
    public DateTime RangeEnd => _model.RangeEnd;

    [Browsable(false)]
    public TimeFilterSpan SelectedTimeSpan
    {
        get => _model.Span;
        set
        {
            if (value == TimeFilterSpan.Custom) return;
            _syncing = true;
            _span.SelectedIndex = (int)value;
            _syncing = false;
            _model.SetSpan(value);
        }
    }

    /// <summary>Earliest start that can be reached with the back button.</summary>
    [Browsable(false)]
    public DateTime? RangeStartLimit
    {
        get => _model.StartLimit;
        set { _model.StartLimit = value; UpdateButtons(); }
    }

    public event EventHandler<TimeFilterChangedEventArgs>? TimeFilterChanged;

    /// <summary>Tells the filter what time it is now (the forward limit).</summary>
    public void SetCurrentTime(DateTime now)
    {
        _model.SetCurrentTime(now);
        UpdateButtons();
    }

    /// <summary>Selects a custom window directly.</summary>
    public void SetCustomRange(DateTime start, TimeSpan length)
    {
        _syncing = true;
        _span.SelectedIndex = 4;
        _syncing = false;
        _model.SetCustom(start, length);
    }

    private void OnSpanSelected()
    {
        if (_syncing) return;
        var index = _span.SelectedIndex;
        if (index == 4)
        {
            using var popup = new EnterpriseTimeFilterPopup(_model.RangeStart, _model.CustomLength, _model.StartLimit, DateTime.Now);
            if (popup.ShowDialog(FindForm()) == DialogResult.OK) _model.SetCustom(popup.Start, popup.Length);
            else
            {
                _syncing = true;
                _span.SelectedIndex = (int)_model.Span;
                _syncing = false;
            }

            return;
        }

        _model.SetSpan((TimeFilterSpan)index);
    }

    private void UpdateButtons()
    {
        _back.Enabled = _model.CanGoBack;
        _forward.Enabled = _model.CanGoForward;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutParts();
    }

    private bool Stacked => Width < S(560);

    private Rectangle LabelRect()
    {
        var row = Stacked ? Height / 2 : Height;
        return new Rectangle(S(40), 0, Stacked ? Width - S(80) : Math.Max(S(120), Width - S(40) * 2 - S(8) - SpanWidth), row);
    }

    private int SpanWidth => Math.Min(S(380), Width / 2);

    private void LayoutParts()
    {
        if (_back == null) return;
        var row = Stacked ? Height / 2 : Height;
        _back.SetBounds(0, 0, S(36), row);
        var label = LabelRect();
        _forward.SetBounds(label.Right + S(4), 0, S(36), row);
        if (Stacked) _span.SetBounds(0, row + S(2), Width, Height - row - S(2));
        else _span.SetBounds(Width - SpanWidth, 0, SpanWidth, Height);
    }

    private string RangeText()
    {
        var s = _model.RangeStart;
        var e = _model.RangeEnd;
        var culture = CultureInfo.CurrentCulture;
        return _model.Span switch
        {
            TimeFilterSpan.Day => s.ToString("dddd, d MMMM yyyy", culture),
            TimeFilterSpan.Week => $"{s.ToString("d MMM", culture)} – {e.ToString("d MMM yyyy", culture)}",
            TimeFilterSpan.Month => s.ToString("MMMM yyyy", culture),
            TimeFilterSpan.Year => s.ToString("yyyy", culture),
            _ => $"{s.ToString("g", culture)} – {e.ToString("g", culture)}"
        };
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, RangeText, name: () => "Time filter");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        var surface = Parent?.BackColor ?? c.Surface;
        g.Clear(surface);
        Chrome.DrawText(g, RangeText(), BoldFont, LabelRect(), c.Text, ContentAlignment.MiddleCenter, back: surface);
    }

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        LayoutParts();
    }
}

/// <summary>Dialog for the Custom choice of <see cref="EnterpriseTimeFilterControl"/>: start date and time, and a length in hours, days or months.</summary>
internal sealed class EnterpriseTimeFilterPopup : EnterpriseForm
{
    private readonly EnterpriseDateOnlyPickerControl _date = new() { Width = 200 };
    private readonly EnterpriseTimeOnlyPickerControl _time = new() { Width = 120, Is24Hour = true };
    private readonly EnterpriseSpinEditorControl _amount = new() { Width = 120, Minimum = 0.5m, Maximum = 1000m, Increment = 0.5m, DecimalPlaces = 1, Value = 24m };
    private readonly EnterpriseItemSliderControl _unit = new() { ItemSize = 80, Width = 260, Height = 36 };
    private readonly EnterpriseButtonControl _ok = new() { Text = "&OK", Width = 90, Height = 34, DialogResult = DialogResult.OK };
    private readonly EnterpriseButtonControl _cancel = new() { Text = "&Cancel", Width = 90, Height = 34, Variant = EnterpriseButtonVariant.Outline, DialogResult = DialogResult.Cancel };
    private readonly DateTime _now;
    private readonly DateTime? _limit;

    public EnterpriseTimeFilterPopup(DateTime start, TimeSpan length, DateTime? limit, DateTime now)
    {
        _now = now;
        _limit = limit;
        Text = "Custom period";
        AllowResize = false;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(440, 280);
        _date.Value = DateOnly.FromDateTime(start);
        _time.Value = TimeOnly.FromDateTime(start);
        _unit.SetItems(new[] { "Hours", "Days", "Months" }, length.TotalDays > 59 ? 2 : length.TotalHours > 48 ? 1 : 0);
        _amount.Value = (decimal)Math.Max(0.5, Math.Round(_unit.SelectedIndex == 0 ? length.TotalHours : _unit.SelectedIndex == 1 ? length.TotalDays : length.TotalDays / 30.4, 1));
        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20) };
        Controls.Add(host);
        host.BringToFront();
        var y = 24;
        void Row(string caption, Control control)
        {
            host.Controls.Add(new Label { Text = caption, Left = 20, Top = y + 6, Width = 90, AutoSize = false, UseMnemonic = false });
            control.Location = new Point(120, y);
            host.Controls.Add(control);
            y += 48;
        }

        Row("Start date", _date);
        Row("Start time", _time);
        Row("Length", _amount);
        Row("Unit", _unit);
        _ok.Location = new Point(240, y + 8);
        _cancel.Location = new Point(340, y + 8);
        host.Controls.Add(_ok);
        host.Controls.Add(_cancel);
        AcceptButton = _ok;
        CancelButton = _cancel;
    }

    /// <summary>The chosen start; moved back when the window would end in the future.</summary>
    public DateTime Start
    {
        get
        {
            var date = _date.Value ?? DateOnly.FromDateTime(_now);
            var time = _time.Value ?? TimeOnly.MinValue;
            var start = date.ToDateTime(time);
            var latest = _now - Length;
            if (start > latest) start = latest;
            if (_limit is { } limit && start < limit) start = limit;
            return start;
        }
    }

    public TimeSpan Length
    {
        get
        {
            var date = _date.Value ?? DateOnly.FromDateTime(_now);
            var time = _time.Value ?? TimeOnly.MinValue;
            var unit = (TimeFilterUnit)Math.Clamp(_unit.SelectedIndex, 0, 2);
            var length = TimeFilterModel.LengthFor(date.ToDateTime(time), (double)_amount.Value, unit);
            return length <= TimeSpan.Zero ? TimeSpan.FromHours(1) : length;
        }
    }
}

/// <summary>Dialog that shows the alarms of an <see cref="AlarmQueue"/> one at a time with an icon for the severity, the time and code, a scrollable message, a counter and an acknowledge button.</summary>
public class EnterpriseAlarmDialog : EnterpriseForm
{
    private sealed class Body : Control
    {
        private readonly EnterpriseAlarmDialog _owner;
        private readonly VScrollBar _scroll = new() { Dock = DockStyle.Right, Visible = false };

        public Body(EnterpriseAlarmDialog owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Controls.Add(_scroll);
            _scroll.Scroll += (_, _) => Invalidate();
        }

        private Rectangle TextArea => new(S(100), S(70), Width - S(100) - S(24) - (_scroll.Visible ? _scroll.Width : 0), Height - S(70) - S(8));

        private int S(int v) => (int)Math.Round(v * DeviceDpi / 96.0);

        private Size MeasureMessage(string text, int width) => TextRenderer.MeasureText(text, Font, new Size(Math.Max(10, width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

        public void SyncMessage()
        {
            var message = _owner.Queue.Current?.Message ?? string.Empty;
            var area = TextArea;
            var total = MeasureMessage(message, area.Width).Height;
            _scroll.Visible = total > area.Height;
            if (_scroll.Visible)
            {
                _scroll.Minimum = 0;
                _scroll.Maximum = total;
                _scroll.LargeChange = Math.Max(1, area.Height);
                _scroll.SmallChange = Font.Height;
                _scroll.Value = 0;
            }

            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!_scroll.Visible) return;
            _scroll.Value = Math.Clamp(_scroll.Value - Math.Sign(e.Delta) * _scroll.SmallChange * 3, _scroll.Minimum, Math.Max(_scroll.Minimum, _scroll.Maximum - _scroll.LargeChange + 1));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var c = _owner.PaletteColors;
            Chrome.Prepare(g);
            g.Clear(c.Surface);
            var message = _owner.Queue.Current;
            if (message == null)
            {
                Chrome.DrawText(g, "No messages", Font, ClientRectangle, c.Muted, ContentAlignment.MiddleCenter, back: c.Surface);
                return;
            }

            var accent = EnterpriseAlarmDialog.AccentOf(message.Severity, c);
            DrawIcon(g, new Rectangle(S(24), S(24), S(56), S(56)), message.Severity, accent, c);
            using var titleFont = new Font(Font.FontFamily, Font.SizeInPoints * 1.25f, FontStyle.Bold);
            Chrome.DrawText(g, message.Title, titleFont, new Rectangle(S(100), S(14), Width - S(124), titleFont.Height + S(4)), c.Text, back: c.Surface);
            var meta = message.Timestamp.ToString("g", CultureInfo.CurrentCulture) + (message.Code.Length > 0 ? "   ·   " + message.Code : string.Empty);
            Chrome.DrawText(g, meta, Font, new Rectangle(S(100), S(14) + titleFont.Height + S(4), Width - S(124), Font.Height + S(2)), c.Muted, back: c.Surface);
            var area = TextArea;
            var state = g.Save();
            g.IntersectClip(area);
            var offset = _scroll.Visible ? _scroll.Value : 0;
            var height = MeasureMessage(message.Message, area.Width).Height;
            Chrome.DrawText(g, message.Message, Font, new Rectangle(area.X, area.Y - offset, area.Width, height + S(4)), c.Text, ContentAlignment.TopLeft, wrap: true, back: c.Surface);
            g.Restore(state);
            using var line = new Pen(accent, Math.Max(2f, S(3)));
            g.DrawLine(line, 0, 0, Width, 0);
        }

        private static void DrawIcon(Graphics g, Rectangle r, AlarmSeverity severity, Color accent, ControlColors c)
        {
            using var fill = new SolidBrush(accent);
            using var white = new SolidBrush(Color.White);
            using var pen = new Pen(Color.White, Math.Max(3f, r.Width / 10f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            switch (severity)
            {
                case AlarmSeverity.Warning:
                    g.FillPolygon(fill, new[] { new PointF(r.X + r.Width / 2f, r.Y + 1), new PointF(r.Right - 1, r.Bottom - 3), new PointF(r.X + 1, r.Bottom - 3) });
                    g.DrawLine(pen, r.X + r.Width / 2f, r.Y + r.Height * 0.38f, r.X + r.Width / 2f, r.Y + r.Height * 0.65f);
                    g.FillEllipse(white, r.X + r.Width / 2f - pen.Width / 2, r.Y + r.Height * 0.74f, pen.Width, pen.Width);
                    break;
                case AlarmSeverity.Alarm:
                    g.FillEllipse(fill, r);
                    var m = r.Width * 0.3f;
                    g.DrawLine(pen, r.X + m, r.Y + m, r.Right - m, r.Bottom - m);
                    g.DrawLine(pen, r.Right - m, r.Y + m, r.X + m, r.Bottom - m);
                    break;
                default:
                    g.FillEllipse(fill, r);
                    g.FillEllipse(white, r.X + r.Width / 2f - pen.Width / 2, r.Y + r.Height * 0.22f, pen.Width, pen.Width);
                    g.DrawLine(pen, r.X + r.Width / 2f, r.Y + r.Height * 0.42f, r.X + r.Width / 2f, r.Y + r.Height * 0.76f);
                    break;
            }
        }
    }

    private readonly Body _body;
    private readonly EnterpriseButtonControl _acknowledge = new() { Text = "&Acknowledge", Height = 38, Width = 170 };
    private readonly EnterpriseButtonControl _previous = new() { Text = "‹", Width = 36, Height = 30, Variant = EnterpriseButtonVariant.Outline, AccessibleName = "Previous message" };
    private readonly EnterpriseButtonControl _next = new() { Text = "›", Width = 36, Height = 30, Variant = EnterpriseButtonVariant.Outline, AccessibleName = "Next message" };
    private readonly Label _counter = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Width = 80, Height = 30, UseMnemonic = false };
    private readonly Label _info = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false, Height = 22 };
    private readonly Panel _footer = new() { Dock = DockStyle.Bottom, Height = 124 };
    private string _acknowledgeInfo = string.Empty;

    public EnterpriseAlarmDialog() : this(new AlarmQueue())
    {
    }

    public EnterpriseAlarmDialog(AlarmQueue queue)
    {
        Queue = queue;
        Text = "Message";
        AllowResize = false;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(560, 380);
        _body = new Body(this) { Dock = DockStyle.Fill };
        Controls.Add(_body);
        Controls.Add(_footer);
        _body.BringToFront();
        _footer.Controls.AddRange(new Control[] { _previous, _counter, _next, _acknowledge, _info });
        _previous.Click += (_, _) => Queue.MovePrevious();
        _next.Click += (_, _) => Queue.MoveNext();
        _acknowledge.Click += (_, _) =>
        {
            var message = Queue.Current;
            if (message == null) return;
            AcknowledgeClicked?.Invoke(this, message);
            Queue.Acknowledge();
            if (Queue.Count == 0 && CloseWhenEmpty) Close();
        };
        Queue.Changed += (_, _) => Sync();
        Resize += (_, _) => LayoutFooter();
        Sync();
    }

    public AlarmQueue Queue { get; }

    /// <summary>Closes the dialog when the last message has been acknowledged.</summary>
    [DefaultValue(true)]
    public bool CloseWhenEmpty { get; set; } = true;

    [DefaultValue("&Acknowledge")]
    public string AcknowledgeText
    {
        get => _acknowledge.Text;
        set => _acknowledge.Text = value;
    }

    /// <summary>Small text under the button, for example who may acknowledge.</summary>
    public string AcknowledgeInfoText
    {
        get => _acknowledgeInfo;
        set { _acknowledgeInfo = value ?? string.Empty; _info.Text = _acknowledgeInfo; }
    }

    public bool AcknowledgeEnabled
    {
        get => _acknowledge.Enabled;
        set => _acknowledge.Enabled = value;
    }

    public bool ShowAcknowledge
    {
        get => _acknowledge.Visible;
        set { _acknowledge.Visible = value; LayoutFooter(); }
    }

    /// <summary>The operator acknowledged a message; raised before it is removed from the queue.</summary>
    public event EventHandler<AlarmMessage>? AcknowledgeClicked;

    internal ControlColors PaletteColors => Colors;

    internal static Color AccentOf(AlarmSeverity severity, ControlColors c) => severity switch
    {
        AlarmSeverity.Alarm => c.Danger,
        AlarmSeverity.Warning => c.Warning,
        _ => c.Primary
    };

    public static void ShowMessage(IWin32Window? owner, AlarmMessage message, string acknowledgeText = "&OK")
    {
        var queue = new AlarmQueue();
        queue.Add(message);
        using var dialog = new EnterpriseAlarmDialog(queue) { AcknowledgeText = acknowledgeText, Text = message.Severity.ToString() };
        dialog.ShowDialog(owner);
    }

    private void Sync()
    {
        var current = Queue.Current;
        Text = current == null ? "Message" : current.Severity.ToString();
        _counter.Text = $"{Queue.Position} / {Queue.Count}";
        _previous.Enabled = Queue.Position > 1;
        _next.Enabled = Queue.Position < Queue.Count;
        _previous.Visible = _next.Visible = _counter.Visible = Queue.Count > 1;
        _body.SyncMessage();
        LayoutFooter();
    }

    private void LayoutFooter()
    {
        if (_footer == null) return;
        var w = _footer.ClientSize.Width;
        var rowTop = 8;
        _previous.Location = new Point(w / 2 - 80 - 36, rowTop);
        _counter.Location = new Point(w / 2 - 40, rowTop);
        _next.Location = new Point(w / 2 + 44, rowTop);
        _acknowledge.Location = new Point((w - _acknowledge.Width) / 2, rowTop + 40);
        _info.SetBounds(20, rowTop + 40 + 42, w - 40, 22);
    }

}
