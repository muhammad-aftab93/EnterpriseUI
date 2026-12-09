using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Charts;
using EnterpriseUI.Theming;
using EnterpriseUI.WinForms;

namespace EnterpriseUI.WinForms;

/// <summary>
/// Chart view. With <see cref="EnableZoomPan"/> the wheel zooms, dragging pans and double-click resets;
/// Left/Right/Home/End move the point cursor, +/- zoom and Ctrl+0 resets.
/// </summary>
public class EnterpriseChartView : Control, IThemeableControl
{
    private readonly EnterpriseChart _chart = new();
    private readonly EventHandler<ITheme> _themeHandler;
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private int _hoveredIndex = -1;
    private double _viewMin;
    private double _viewSpan;
    private bool _panning;
    private int _panStartX;
    private double _panStartMin;

    public string? ThemeOverride { get; set; }

    public string? Title
    {
        get => _chart.Title;
        set
        {
            _chart.Title = value ?? string.Empty;
            AccessibleName = string.IsNullOrWhiteSpace(_chart.Title) ? "Chart" : _chart.Title;
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
            Invalidate();
        }
    }

    public List<ChartSeries> Series => _chart.Series;

    public ChartAxis XAxis
    {
        get => _chart.XAxis;
        set { _chart.XAxis = value; Invalidate(); }
    }

    public ChartAxis YAxis
    {
        get => _chart.YAxis;
        set { _chart.YAxis = value; Invalidate(); }
    }

    public bool EnableTooltips
    {
        get => _chart.EnableTooltips;
        set { _chart.EnableTooltips = value; Invalidate(); }
    }

    public bool EnableZoomPan
    {
        get => _chart.EnableZoomPan;
        set
        {
            _chart.EnableZoomPan = value;
            if (!value) ResetZoom();
            Invalidate();
        }
    }

    public EnterpriseChartView()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);

        DoubleBuffered = true;
        Font = new Font("Segoe UI", 10f);
        Size = new Size(600, 380);
        AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "Chart";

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

    // Left edge of a category slot; the first category is at the right edge in RTL.
    private float SlotLeft(RectangleF plot, double index, double viewMin, float slotWidth) =>
        IsRtl ? plot.Right - (float)((index - viewMin) * slotWidth) - slotWidth : plot.Left + (float)((index - viewMin) * slotWidth);

    // Fractional category position under an x coordinate.
    private double IndexAt(RectangleF plot, double x, double viewMin, double span) =>
        viewMin + (IsRtl ? plot.Right - x : x - plot.X) / (plot.Width / span);

    private StringFormat Format(StringAlignment horizontal, StringAlignment vertical = StringAlignment.Near, StringTrimming trimming = StringTrimming.None)
    {
        var format = new StringFormat { Alignment = horizontal, LineAlignment = vertical, Trimming = trimming, FormatFlags = StringFormatFlags.NoWrap };
        if (IsRtl) format.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
        return format;
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ChartAccessibleObject(this);

    private sealed class ChartAccessibleObject : ControlAccessibleObject
    {
        private readonly EnterpriseChartView _owner;

        public ChartAccessibleObject(EnterpriseChartView owner) : base(owner) => _owner = owner;

        public override AccessibleRole Role => AccessibleRole.Graphic;
        public override string? Name => string.IsNullOrWhiteSpace(_owner._chart.Title) ? "Chart" : _owner._chart.Title;
        public override string? Description => string.Join(". ", _owner.VisibleSeries().Select(Summary));
        public override int GetChildCount() => _owner.VisibleSeries().Count;
        public override AccessibleObject? GetChild(int index)
        {
            var series = _owner.VisibleSeries().ElementAtOrDefault(index);
            return series is null ? null : new ChartSeriesAccessibleObject(_owner, this, series, index);
        }

        public override AccessibleObject? Navigate(AccessibleNavigation navdir) => navdir switch
        {
            AccessibleNavigation.FirstChild => GetChild(0),
            AccessibleNavigation.LastChild => GetChild(GetChildCount() - 1),
            _ => base.Navigate(navdir)
        };

        private static string Summary(ChartSeries series)
        {
            if (series.DataPoints.Count == 0) return $"{series.Name}: no data";
            var values = series.DataPoints.Select(point => point.Value).ToArray();
            var first = series.DataPoints[0].Category?.ToString() ?? "first point";
            var last = series.DataPoints[^1].Category?.ToString() ?? "last point";
            return $"{series.Name}: {values.Length} points from {first} to {last}, minimum {values.Min().ToString("N2", CultureInfo.CurrentCulture)}, maximum {values.Max().ToString("N2", CultureInfo.CurrentCulture)}";
        }
    }

    private sealed class ChartSeriesAccessibleObject : AccessibleObject
    {
        private readonly AccessibleObject _parent;
        private readonly ChartSeries _series;
        private readonly int _index;

        public ChartSeriesAccessibleObject(EnterpriseChartView owner, AccessibleObject parent, ChartSeries series, int index)
        {
            Owner = owner;
            _parent = parent;
            _series = series;
            _index = index;
        }

        private EnterpriseChartView Owner { get; }
        public override AccessibleObject? Parent => _parent;
        public override AccessibleRole Role => AccessibleRole.List;
        public override string? Name => _series.Name;
        public override string? Value => _series.DataPoints.Count == 0 ? "No data" : $"{_series.DataPoints.Count} points";
        public override Rectangle Bounds => Owner.IsHandleCreated ? Owner.RectangleToScreen(Rectangle.Round(Owner.GetPlotRectangle())) : Rectangle.Empty;
        public override int GetChildCount() => _series.DataPoints.Count;
        public override AccessibleObject? GetChild(int index) =>
            index < 0 || index >= GetChildCount() ? null : Owner.CreatePointAccessible(this, _series, index);

        public override AccessibleObject? Navigate(AccessibleNavigation navdir)
        {
            if (Owner.IsRtl) navdir = navdir switch { AccessibleNavigation.Left => AccessibleNavigation.Right, AccessibleNavigation.Right => AccessibleNavigation.Left, _ => navdir };
            return navdir switch
            {
                AccessibleNavigation.FirstChild => GetChild(0),
                AccessibleNavigation.LastChild => GetChild(GetChildCount() - 1),
                AccessibleNavigation.Next or AccessibleNavigation.Down or AccessibleNavigation.Right => _parent.GetChild(_index + 1),
                AccessibleNavigation.Previous or AccessibleNavigation.Up or AccessibleNavigation.Left => _parent.GetChild(_index - 1),
                _ => base.Navigate(navdir)
            };
        }
    }

    private AccessibleObject CreatePointAccessible(AccessibleObject parent, ChartSeries series, int index)
    {
        var point = series.DataPoints[index];
        return new SpecializedItemAccessibleObject(
            this, parent, index, AccessibleRole.ListItem,
            () => point.Label ?? point.Category?.ToString() ?? $"Point {index + 1}",
            () => GetPointBounds(series, index),
            value: () => point.Value.ToString("N2", CultureInfo.CurrentCulture),
            description: () => point.High is { } high && point.Low is { } low
                ? $"{series.Name}; high {high.ToString("N2", CultureInfo.CurrentCulture)}, low {low.ToString("N2", CultureInfo.CurrentCulture)}"
                : series.Name,
            selected: () => _hoveredIndex == index,
            onSelect: () => ShowPoint(index),
            defaultAction: "Show details");
    }

    private void ShowPoint(int index)
    {
        _hoveredIndex = index;
        Invalidate();
    }

    private static bool IsPie(ChartSeries series) => series.Type is SeriesType.Pie or SeriesType.Donut;

    private List<ChartSeries> VisibleSeries() => _chart.Series.Where(s => s.Visible).ToList();

    private static int MaxCount(List<ChartSeries> list) => list.Count == 0 ? 0 : list.Max(s => s.DataPoints.Count);

    private static ChartSeries? FirstWithData(List<ChartSeries> list) => list.FirstOrDefault(s => s.DataPoints.Count > 0);

    private RectangleF GetPlotRectangle() => GetPlotRectangle(VisibleSeries().Count > 1);

    private RectangleF GetPlotRectangle(bool hasLegend)
    {
        var top = S(50) + (hasLegend ? S(22) : 0);
        return new RectangleF(IsRtl ? S(30) : S(60), top, Math.Max(1, Width - S(90)), Math.Max(1, Height - top - S(40)));
    }

    private RectangleF GetPieRect(RectangleF plot)
    {
        var pad = S(10);
        var size = Math.Max(1, plot.Height - pad * 2);
        return new RectangleF(plot.Left + (plot.Width - plot.Height) / 2, plot.Top + pad, size, size);
    }

    private static Color[] GetPalette(Color primary) => new[]
    {
        primary,
        Color.FromArgb(16, 124, 65),
        Color.FromArgb(232, 17, 35),
        Color.FromArgb(255, 140, 0),
        Color.FromArgb(136, 23, 152),
        Color.FromArgb(0, 153, 188)
    };

    private void GetView(int count, out double min, out double span)
    {
        if (_viewSpan <= 0 || _viewSpan >= count)
        {
            min = 0;
            span = Math.Max(1, count);
            return;
        }

        span = _viewSpan;
        min = Math.Clamp(_viewMin, 0d, count - span);
    }

    private void SetView(double min, double span, int count)
    {
        if (span >= count - 1e-6)
        {
            _viewSpan = 0;
            _viewMin = 0;
        }
        else
        {
            _viewSpan = span;
            _viewMin = Math.Clamp(min, 0d, count - span);
        }

        Invalidate();
    }

    private void ResetZoom()
    {
        _viewSpan = 0;
        _viewMin = 0;
        Invalidate();
    }

    private bool CanZoom(List<ChartSeries> list, out int count)
    {
        count = MaxCount(list);
        var first = FirstWithData(list);
        return _chart.EnableZoomPan && count > 1 && first != null && !IsPie(first);
    }

    private void ZoomView(double factor, double anchorFraction, int count)
    {
        GetView(count, out var min, out var span);
        var newSpan = Math.Clamp(span * factor, (double)Math.Min(3, count), count);
        var anchor = min + span * anchorFraction;
        SetView(anchor - newSpan * anchorFraction, newSpan, count);
    }

    private int HitTestIndex(List<ChartSeries> list, RectangleF plot, Point location)
    {
        var first = FirstWithData(list);
        if (first == null || !plot.Contains(location)) return -1;
        if (IsPie(first)) return PieSliceAt(first, plot, location);

        var count = MaxCount(list);
        GetView(count, out var min, out var span);
        var index = (int)Math.Floor(IndexAt(plot, location.X, min, span));
        return Math.Clamp(index, 0, count - 1);
    }

    private int PieSliceAt(ChartSeries series, RectangleF plot, Point location)
    {
        var rect = GetPieRect(plot);
        var radius = rect.Width / 2;
        var dx = location.X - (rect.X + radius);
        if (IsRtl) dx = -dx;
        var dy = location.Y - (rect.Y + radius);
        if (dx * dx + dy * dy > radius * radius) return -1;

        var angle = Math.Atan2(dy, dx) * 180 / Math.PI + 90;
        if (angle < 0) angle += 360;
        var total = series.DataPoints.Sum(p => p.Value);
        if (total <= 0) return -1;
        var accumulated = 0.0;
        for (var i = 0; i < series.DataPoints.Count; i++)
        {
            accumulated += series.DataPoints[i].Value / total * 360;
            if (angle <= accumulated) return i;
        }

        return -1;
    }

    private Rectangle GetPointBounds(ChartSeries series, int index)
    {
        var list = VisibleSeries();
        var plot = GetPlotRectangle(list.Count > 1);
        if (IsPie(series)) return Rectangle.Round(GetPieRect(plot));

        var count = MaxCount(list);
        if (count == 0) return Rectangle.Empty;
        GetView(count, out var min, out var span);
        var slot = plot.Width / (float)span;
        return Rectangle.Round(RectangleF.Intersect(new RectangleF(SlotLeft(plot, index, min, slot), plot.Top, slot, plot.Height), plot));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;

        var list = VisibleSeries();
        if (!CanZoom(list, out _) || !GetPlotRectangle(list.Count > 1).Contains(e.Location)) return;
        _panning = true;
        _panStartX = e.X;
        GetView(MaxCount(list), out _panStartMin, out _);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var list = VisibleSeries();
        var plot = GetPlotRectangle(list.Count > 1);

        if (_panning)
        {
            var count = MaxCount(list);
            GetView(count, out _, out var span);
            Cursor = Cursors.Hand;
            SetView(_panStartMin - (IsRtl ? -1 : 1) * (e.X - _panStartX) / (plot.Width / span), span, count);
            return;
        }

        var index = HitTestIndex(list, plot, e.Location);
        if (index != _hoveredIndex)
        {
            _hoveredIndex = index;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_panning) return;
        _panning = false;
        Cursor = Cursors.Default;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        var list = VisibleSeries();
        if (!CanZoom(list, out var count)) return;
        var plot = GetPlotRectangle(list.Count > 1);
        if (!plot.Contains(e.Location)) return;

        ZoomView(Math.Pow(0.8, e.Delta / 120.0), (IsRtl ? plot.Right - e.X : e.X - plot.X) / plot.Width, count);
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (_chart.EnableZoomPan) ResetZoom();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoveredIndex != -1)
        {
            _hoveredIndex = -1;
            Invalidate();
        }
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) switch
    {
        Keys.Left or Keys.Right or Keys.Home or Keys.End => true,
        _ => base.IsInputKey(keyData)
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var list = VisibleSeries();
        var first = FirstWithData(list);
        if (first == null) return;
        var pie = IsPie(first);
        var count = pie ? first.DataPoints.Count : MaxCount(list);

        switch (Rtl.FlipArrow(e.KeyCode, IsRtl))
        {
            case Keys.Left: MoveCursor(_hoveredIndex < 0 ? count - 1 : _hoveredIndex - 1, count, pie); break;
            case Keys.Right: MoveCursor(_hoveredIndex < 0 ? 0 : _hoveredIndex + 1, count, pie); break;
            case Keys.Home: MoveCursor(0, count, pie); break;
            case Keys.End: MoveCursor(count - 1, count, pie); break;
            case Keys.Add:
            case Keys.Oemplus:
                if (CanZoom(list, out var zoomCount)) ZoomView(0.8, 0.5, zoomCount);
                break;
            case Keys.Subtract:
            case Keys.OemMinus:
                if (CanZoom(list, out zoomCount)) ZoomView(1.25, 0.5, zoomCount);
                break;
            case Keys.D0 when e.Control:
            case Keys.NumPad0 when e.Control:
                ResetZoom();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void MoveCursor(int target, int count, bool pie)
    {
        _hoveredIndex = Math.Clamp(target, 0, count - 1);
        if (!pie && _viewSpan > 0)
        {
            GetView(count, out var min, out var span);
            if (_hoveredIndex < min) SetView(_hoveredIndex, span, count);
            else if (_hoveredIndex + 1 > min + span) SetView(_hoveredIndex + 1 - span, span, count);
        }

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

    private string? BuildTooltip(List<ChartSeries> seriesList, int index)
    {
        var lines = new List<string>();
        object? category = null;
        foreach (var s in seriesList)
        {
            if (index < 0 || index >= s.DataPoints.Count) continue;
            var pt = s.DataPoints[index];
            category ??= pt.Category;
            lines.Add(seriesList.Count > 1 ? $"{s.Name}: {pt.Value:N1}" : $"{pt.Category}: {pt.Value:N1}");
        }

        if (lines.Count == 0) return null;
        if (seriesList.Count == 1) return lines[0];
        lines.Insert(0, category?.ToString() ?? $"#{index + 1}");
        return string.Join("\n", lines);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Chrome.Prepare(g);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var bg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Surface, Color.White);
        var fg = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.TextColor, Color.FromArgb(32, 32, 32));
        var border = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.BorderColor, Color.FromArgb(220, 220, 220));
        var primary = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Primary, Color.FromArgb(0, 120, 215));
        var surfaceAlt = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.SurfaceAlt, Color.FromArgb(248, 248, 248));
        var scale = DeviceDpi / 96f;

        g.Clear(bg);

        var seriesList = VisibleSeries();
        var palette = GetPalette(primary);

        // Title
        using (var titleFont = new Font("Segoe UI", 11.5f, FontStyle.Bold))
        using (var textBrush = new SolidBrush(fg))
        using (var titleFormat = Format(StringAlignment.Near))
        {
            var title = string.IsNullOrEmpty(_chart.Title) ? "EnterpriseChart Visualization" : _chart.Title;
            g.DrawString(title, titleFont, textBrush, new RectangleF(S(18), S(14), Math.Max(1, Width - S(36)), titleFont.Height + S(4)), titleFormat);
        }

        if (seriesList.Count > 1)
        {
            using var legendFont = new Font(Font.FontFamily, Math.Max(8f, Font.SizeInPoints * 0.9f));
            using var legendBrush = new SolidBrush(fg);
            using var legendFormat = Format(StringAlignment.Near, StringAlignment.Near, StringTrimming.None);
            var swatch = S(10);
            var lx = (float)S(18);
            var ly = S(38);
            for (var i = 0; i < seriesList.Count; i++)
            {
                var name = seriesList[i].Name;
                var textWidth = g.MeasureString(name, legendFont).Width;
                if (lx + swatch + S(4) + textWidth > Width - S(10)) break;
                var entryWidth = swatch + S(4) + textWidth;
                var entryLeft = IsRtl ? Width - lx - entryWidth : lx;
                var swatchX = IsRtl ? entryLeft + entryWidth - swatch : entryLeft;
                var textX = IsRtl ? entryLeft : entryLeft + swatch + S(4);
                using (var swatchBrush = new SolidBrush(palette[i % palette.Length]))
                {
                    g.FillRectangle(swatchBrush, swatchX, ly + (legendFont.Height - swatch) / 2f, swatch, swatch);
                }

                g.DrawString(name, legendFont, legendBrush, new RectangleF(textX, ly, textWidth, legendFont.Height + S(2)), legendFormat);
                lx += entryWidth + S(16);
            }
        }

        var plotRect = GetPlotRectangle(seriesList.Count > 1);
        using (var plotBgBrush = new SolidBrush(surfaceAlt))
        using (var gridPen = new Pen(Color.FromArgb(85, border), 1f) { DashStyle = DashStyle.Dash })
        using (var axisPen = new Pen(border, 1.5f))
        {
            g.FillRectangle(plotBgBrush, plotRect);

            if (_chart.YAxis.ShowGridLines)
            {
                const int gridSteps = 5;
                for (var i = 0; i <= gridSteps; i++)
                {
                    var y = plotRect.Bottom - plotRect.Height / gridSteps * i;
                    g.DrawLine(gridPen, plotRect.Left, y, plotRect.Right, y);
                }
            }

            g.DrawRectangle(axisPen, plotRect.X, plotRect.Y, plotRect.Width, plotRect.Height);
        }

        var maxCount = MaxCount(seriesList);
        if (maxCount == 0)
        {
            DrawFocus(g, primary);
            return;
        }

        var allPoints = seriesList.SelectMany(s => s.DataPoints).ToList();
        double maxVal = allPoints.Max(p => Math.Max(p.Value, p.High ?? p.Value));
        double minVal = allPoints.Min(p => Math.Min(p.Value, p.Low ?? p.Value));
        if (minVal > 0) minVal = 0;
        if (maxVal <= minVal) maxVal = minVal + 100;
        if (_chart.YAxis.Min is { } yMin) minVal = yMin;
        if (_chart.YAxis.Max is { } yMax) maxVal = yMax;
        if (maxVal <= minVal) maxVal = minVal + 1;

        using (var axisFont = new Font(Font.FontFamily, Math.Max(8f, Font.SizeInPoints * 0.85f)))
        using (var axisBrush = new SolidBrush(fg))
        using (var axisFormat = Format(StringAlignment.Far, StringAlignment.Center))
        {
            const int tickCount = 5;
            for (var i = 0; i <= tickCount; i++)
            {
                var fraction = i / (double)tickCount;
                var value = minVal + (maxVal - minVal) * fraction;
                var y = plotRect.Bottom - (float)(plotRect.Height * fraction);
                var labelRect = IsRtl
                    ? new RectangleF(plotRect.Right + S(8), y - axisFont.Height / 2f, Math.Max(1, Width - plotRect.Right - S(8)), axisFont.Height)
                    : new RectangleF(0, y - axisFont.Height / 2f, plotRect.Left - S(8), axisFont.Height);
                g.DrawString(value.ToString("N0", CultureInfo.CurrentCulture), axisFont, axisBrush, labelRect, axisFormat);
            }

            if (!string.IsNullOrWhiteSpace(_chart.YAxis.Title))
            {
                var state = g.Save();
                g.TranslateTransform(IsRtl ? Width - S(16) : S(16), plotRect.Top + plotRect.Height / 2f);
                g.RotateTransform(-90);
                using var titleFormat = Format(StringAlignment.Center, StringAlignment.Center);
                g.DrawString(_chart.YAxis.Title, axisFont, axisBrush, new RectangleF(-plotRect.Height / 2f, -S(10), plotRect.Height, S(20)), titleFormat);
                g.Restore(state);
            }
        }

        GetView(maxCount, out var viewMin, out var viewSpan);
        var slotWidth = plotRect.Width / (float)viewSpan;
        var barSeries = seriesList.Where(s => (s.Type == SeriesType.Column || s.Type == SeriesType.Bar) && s.DataPoints.Count > 0).ToList();
        var markerSize = S(8);

        g.SetClip(plotRect);
        for (var sIdx = 0; sIdx < seriesList.Count; sIdx++)
        {
            var s = seriesList[sIdx];
            var pts = s.DataPoints;
            var count = pts.Count;
            if (count == 0) continue;
            var seriesColor = palette[sIdx % palette.Length];

            float SlotX(int i) => SlotLeft(plotRect, i, viewMin, slotWidth);

            switch (s.Type)
            {
                case SeriesType.Column:
                case SeriesType.Bar:
                    {
                        var groupCount = Math.Max(1, barSeries.Count);
                        var groupIdx = Math.Max(0, barSeries.IndexOf(s));
                        if (IsRtl) groupIdx = groupCount - 1 - groupIdx;
                        var barMargin = slotWidth * 0.15f;
                        var barWidth = (slotWidth - (barMargin * 2)) / groupCount;
                        for (int i = 0; i < count; i++)
                        {
                            var pt = pts[i];
                            var h = (float)((pt.Value - minVal) / (maxVal - minVal) * plotRect.Height);
                            var x = SlotX(i) + barMargin + barWidth * groupIdx;
                            var y = plotRect.Bottom - h;
                            var barRect = new RectangleF(x, y, barWidth, h);

                            using var brush = new SolidBrush(i == _hoveredIndex ? ControlPaint.Light(seriesColor) : seriesColor);
                            g.FillRectangle(brush, barRect);
                        }
                    }
                    break;

                case SeriesType.Line:
                case SeriesType.Spline:
                case SeriesType.Area:
                    {
                        var linePoints = new PointF[count];
                        for (int i = 0; i < count; i++)
                        {
                            var pt = pts[i];
                            var h = (float)((pt.Value - minVal) / (maxVal - minVal) * plotRect.Height);
                            linePoints[i] = new PointF(SlotX(i) + (slotWidth / 2), plotRect.Bottom - h);
                        }

                        if (s.Type == SeriesType.Area && count > 1)
                        {
                            using var areaPath = new GraphicsPath();
                            areaPath.AddLine(linePoints[0].X, plotRect.Bottom, linePoints[0].X, linePoints[0].Y);
                            areaPath.AddLines(linePoints);
                            areaPath.AddLine(linePoints[^1].X, plotRect.Bottom, linePoints[0].X, plotRect.Bottom);
                            using var areaBrush = new SolidBrush(Color.FromArgb(45, seriesColor));
                            g.FillPath(areaBrush, areaPath);
                        }

                        using var linePen = new Pen(seriesColor, 2.5f * scale) { LineJoin = LineJoin.Round };
                        if (count > 1)
                        {
                            g.DrawLines(linePen, linePoints);
                        }

                        // Markers
                        using var markerBrush = new SolidBrush(seriesColor);
                        using var markerPen = new Pen(bg, 2f);
                        for (int i = 0; i < count; i++)
                        {
                            var p = linePoints[i];
                            var size = i == _hoveredIndex ? markerSize * 1.4f : markerSize;
                            g.FillEllipse(markerBrush, p.X - size / 2, p.Y - size / 2, size, size);
                            g.DrawEllipse(markerPen, p.X - size / 2, p.Y - size / 2, size, size);
                        }
                    }
                    break;

                case SeriesType.Pie:
                case SeriesType.Donut:
                    {
                        var pieRect = GetPieRect(plotRect);
                        double total = pts.Sum(p => p.Value);
                        if (total <= 0) total = 1;
                        float startAngle = -90f;
                        var direction = IsRtl ? -1f : 1f;

                        for (int i = 0; i < count; i++)
                        {
                            var sweep = (float)(pts[i].Value / total * 360f) * direction;
                            var sliceColor = palette[i % palette.Length];
                            using var sliceBrush = new SolidBrush(i == _hoveredIndex ? ControlPaint.Light(sliceColor) : sliceColor);
                            g.FillPie(sliceBrush, pieRect.X, pieRect.Y, pieRect.Width, pieRect.Height, startAngle, sweep);
                            startAngle += sweep;
                        }

                        if (s.Type == SeriesType.Donut)
                        {
                            var innerMargin = pieRect.Width * 0.25f;
                            var innerRect = new RectangleF(pieRect.X + innerMargin, pieRect.Y + innerMargin, pieRect.Width - (innerMargin * 2), pieRect.Height - (innerMargin * 2));
                            using var innerBrush = new SolidBrush(bg);
                            g.FillEllipse(innerBrush, innerRect);
                        }
                    }
                    break;

                case SeriesType.Candlestick:
                    {
                        var slot = slotWidth * 0.8f;
                        for (int i = 0; i < count; i++)
                        {
                            var pt = pts[i];
                            var open = pt.Open ?? pt.Value;
                            var close = pt.Close ?? pt.Value;
                            var high = pt.High ?? Math.Max(open, close);
                            var low = pt.Low ?? Math.Min(open, close);

                            var isBullish = close >= open;
                            var candleColor = isBullish ? Color.FromArgb(16, 124, 65) : Color.FromArgb(232, 17, 35);
                            using var candlePen = new Pen(candleColor, 1.5f);
                            using var candleBrush = new SolidBrush(candleColor);

                            var xCenter = SlotX(i) + (slotWidth / 2);
                            var yHigh = (float)(plotRect.Bottom - ((high - minVal) / (maxVal - minVal) * plotRect.Height));
                            var yLow = (float)(plotRect.Bottom - ((low - minVal) / (maxVal - minVal) * plotRect.Height));
                            var yOpen = (float)(plotRect.Bottom - ((open - minVal) / (maxVal - minVal) * plotRect.Height));
                            var yClose = (float)(plotRect.Bottom - ((close - minVal) / (maxVal - minVal) * plotRect.Height));

                            // Wick
                            g.DrawLine(candlePen, xCenter, yHigh, xCenter, yLow);

                            // Body
                            var top = Math.Min(yOpen, yClose);
                            var bot = Math.Max(yOpen, yClose);
                            var candleW = Math.Max(4f, slot * 0.6f);
                            g.FillRectangle(candleBrush, xCenter - (candleW / 2), top, candleW, Math.Max(2f, bot - top));
                        }
                    }
                    break;
            }
        }

        g.ResetClip();

        var categoryPoints = seriesList.First(s => s.DataPoints.Count == maxCount).DataPoints;
        var firstVisible = Math.Max(0, (int)Math.Floor(viewMin));
        var lastVisible = Math.Min(categoryPoints.Count - 1, (int)Math.Ceiling(viewMin + viewSpan) - 1);
        var labelStep = Math.Max(1, (int)Math.Ceiling((lastVisible - firstVisible + 1) / 6d));
        using (var labelFont = new Font(Font, FontStyle.Regular))
        using (var labelBrush = new SolidBrush(fg))
        using (var labelFormat = Format(StringAlignment.Center, StringAlignment.Near, StringTrimming.EllipsisCharacter))
        {
            for (var i = firstVisible; i <= lastVisible; i++)
            {
                if (i % labelStep != 0 && i != lastVisible) continue;
                var x = SlotLeft(plotRect, i, viewMin, slotWidth);
                var center = x + slotWidth / 2;
                if (center < plotRect.Left || center > plotRect.Right) continue;
                var category = categoryPoints[i].Category?.ToString() ?? $"#{i + 1}";
                g.DrawString(category, labelFont, labelBrush, new RectangleF(x, plotRect.Bottom + S(6), slotWidth, S(20)), labelFormat);
            }

            if (!string.IsNullOrWhiteSpace(_chart.XAxis.Title))
                g.DrawString(_chart.XAxis.Title, labelFont, labelBrush, new RectangleF(plotRect.Left, plotRect.Bottom + S(28), plotRect.Width, S(20)), labelFormat);
        }

        // Tooltip for hovered item
        if (_chart.EnableTooltips && _hoveredIndex >= 0)
        {
            var first = FirstWithData(seriesList);
            var tipSeries = first != null && IsPie(first) ? new List<ChartSeries> { first } : seriesList;
            var info = BuildTooltip(tipSeries, _hoveredIndex);
            if (info != null)
            {
                using var tipFont = new Font("Segoe UI", 9f, FontStyle.Bold);
                var sz = g.MeasureString(info, tipFont);
                var tipRect = new RectangleF(IsRtl ? plotRect.Left + S(16) : Math.Max(S(4), plotRect.Right - sz.Width - S(16)), plotRect.Top + S(10), sz.Width + S(12), sz.Height + S(8));

                using var tipBg = new SolidBrush(Color.FromArgb(230, fg));
                using var tipFg = new SolidBrush(bg);
                using var tipFormat = Format(StringAlignment.Near);
                g.FillRectangle(tipBg, tipRect);
                g.DrawString(info, tipFont, tipFg, new RectangleF(tipRect.X + S(6), tipRect.Y + S(4), sz.Width, sz.Height), tipFormat);
            }
        }

        DrawFocus(g, primary);
    }

    private void DrawFocus(Graphics g, Color primary)
    {
        if (!Focused) return;
        using var focusPen = new Pen(primary, Chrome.FocusWidthFor(g));
        g.DrawRectangle(focusPen, 1, 1, Width - 3, Height - 3);
    }
}
