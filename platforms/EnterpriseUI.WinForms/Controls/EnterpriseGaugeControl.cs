using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Gauges;
using EnterpriseUI.Theming;
using EnterpriseUI.WinForms;

namespace EnterpriseUI.WinForms;

public class EnterpriseGaugeControl : Control, IThemeableControl
{
    private readonly EnterpriseRadialGauge _gauge = new();
    private readonly EventHandler<ITheme> _themeHandler;
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private bool _isLinear;
    public string? ThemeOverride { get; set; }

    public double Value
    {
        get => _gauge.Value;
        set { _gauge.Value = value; ValueChanged(); }
    }

    public double Min
    {
        get => _gauge.Min;
        set { _gauge.Min = value; ValueChanged(); }
    }

    public double Max
    {
        get => _gauge.Max;
        set { _gauge.Max = value; ValueChanged(); }
    }

    public double StartAngle
    {
        get => _gauge.StartAngle;
        set { _gauge.StartAngle = value; Invalidate(); }
    }

    public double EndAngle
    {
        get => _gauge.EndAngle;
        set { _gauge.EndAngle = value; Invalidate(); }
    }

    public string? Unit
    {
        get => _gauge.Unit;
        set { _gauge.Unit = value ?? string.Empty; ValueChanged(); }
    }

    public string? AriaLabel
    {
        get => _gauge.AriaLabel;
        set
        {
            _gauge.AriaLabel = value;
            UpdateAccessibleName();
            Invalidate();
        }
    }

    public List<GaugeRange> Ranges => _gauge.Ranges;

    public bool IsLinear
    {
        get => _isLinear;
        set
        {
            if (_isLinear == value) return;
            _isLinear = value;
            UpdateAccessibleName();
            Invalidate();
        }
    }

    public EnterpriseGaugeControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);

        DoubleBuffered = true;
        Size = new Size(260, 260);
        Font = new Font("Segoe UI", 10f);
        AccessibleRole = AccessibleRole.ProgressBar;

        _gauge.Min = 0;
        _gauge.Max = 100;
        _gauge.Value = 68;
        _gauge.Ranges.Add(new GaugeRange { From = 0, To = 50, Color = "#107c10" });
        _gauge.Ranges.Add(new GaugeRange { From = 50, To = 80, Color = "#ffb900" });
        _gauge.Ranges.Add(new GaugeRange { From = 80, To = 100, Color = "#d13438" });
        UpdateAccessibleName();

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

    private string Label => string.IsNullOrWhiteSpace(_gauge.AriaLabel) ? (_isLinear ? "Linear Progress" : "Radial Metric") : _gauge.AriaLabel!;

    private void UpdateAccessibleName()
    {
        AccessibleName = Label;
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
    }

    private void ValueChanged()
    {
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new SpecializedAccessibleObject(
        this, AccessibleRole.ProgressBar,
        value: () => $"{_gauge.Value:F0}{_gauge.Unit}",
        description: () => $"Range {_gauge.Min:F0} to {_gauge.Max:F0}");

    private float RatioOf(double value)
    {
        var span = _gauge.Max - _gauge.Min;
        if (!(span > 0) || double.IsNaN(value)) return 0f;
        return (float)Math.Clamp((value - _gauge.Min) / span, 0d, 1d);
    }

    private Color ValueColor(Color fallback)
    {
        var active = _gauge.Ranges.FirstOrDefault(r => _gauge.Value >= r.From && _gauge.Value <= r.To);
        return active == null ? fallback : SpecializedSupport.ParseColor(active.Color, fallback);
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
        var primary = EnterpriseThemeEngine.GetColor(_theme, DesignTokens.Primary, Color.FromArgb(0, 120, 215));

        g.Clear(bg);

        if (_isLinear)
        {
            DrawLinear(g, fg, border, primary);
        }
        else
        {
            DrawRadial(g, fg, border, primary);
        }
    }

    private void DrawRadial(Graphics g, Color fg, Color border, Color primary)
    {
        var cx = Width / 2f;
        var cy = Height / 2f;
        var scale = DeviceDpi / 96f;
        var stroke = 16f * scale;
        var radius = Math.Min(cx, cy) - S(24);

        if (radius > stroke)
        {
            var rect = new RectangleF(cx - radius, cy - radius, radius * 2, radius * 2);

            // Track Arc
            using (var trackPen = new Pen(Color.FromArgb(50, border), stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(trackPen, rect, 135, 270);
            }

            // Range bands on an inner ring
            var rangeStroke = 6f * scale;
            var ringRadius = radius - stroke / 2 - rangeStroke;
            if (ringRadius > rangeStroke)
            {
                var ringRect = new RectangleF(cx - ringRadius, cy - ringRadius, ringRadius * 2, ringRadius * 2);
                foreach (var range in _gauge.Ranges)
                {
                    var from = RatioOf(range.From);
                    var to = RatioOf(range.To);
                    if (to <= from) continue;
                    using var rangePen = new Pen(SpecializedSupport.ParseColor(range.Color, primary), rangeStroke);
                    g.DrawArc(rangePen, ringRect, 135 + from * 270f, (to - from) * 270f);
                }
            }

            // Value Arc
            var sweep = RatioOf(_gauge.Value) * 270f;
            if (sweep > 0)
            {
                using var valuePen = new Pen(ValueColor(primary), stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawArc(valuePen, rect, 135, sweep);
            }
        }

        // Center Value Text
        using (var valFont = new Font("Segoe UI", 20f, FontStyle.Bold))
        using (var labelFont = new Font("Segoe UI", 10f))
        using (var textBrush = new SolidBrush(fg))
        {
            var valStr = $"{_gauge.Value:F0}{_gauge.Unit}";
            var sz = g.MeasureString(valStr, valFont);
            g.DrawString(valStr, valFont, textBrush, cx - (sz.Width / 2), cy - (sz.Height / 2) - S(4));

            var szT = g.MeasureString(Label, labelFont);
            g.DrawString(Label, labelFont, textBrush, cx - (szT.Width / 2), cy + S(22));
        }
    }

    private void DrawLinear(Graphics g, Color fg, Color border, Color primary)
    {
        var barRect = new RectangleF(S(24), Height / 2f - S(12), Math.Max(1, Width - S(48)), S(24));

        using (var trackBrush = new SolidBrush(Color.FromArgb(40, border)))
        {
            g.FillRectangle(trackBrush, barRect);
        }

        var fillW = barRect.Width * RatioOf(_gauge.Value);
        using (var valBrush = new SolidBrush(ValueColor(primary)))
        {
            g.FillRectangle(valBrush, barRect.X, barRect.Y, fillW, barRect.Height);
        }

        using (var outlinePen = new Pen(border, 1.5f))
        {
            g.DrawRectangle(outlinePen, barRect.X, barRect.Y, barRect.Width, barRect.Height);
        }

        foreach (var range in _gauge.Ranges)
        {
            var from = RatioOf(range.From);
            var to = RatioOf(range.To);
            if (to <= from) continue;
            using var rangeBrush = new SolidBrush(SpecializedSupport.ParseColor(range.Color, primary));
            g.FillRectangle(rangeBrush, barRect.X + barRect.Width * from, barRect.Bottom + S(4), barRect.Width * (to - from), S(6));
        }

        using (var font = new Font("Segoe UI", 9.5f, FontStyle.Bold))
        using (var textBrush = new SolidBrush(fg))
        {
            var txt = $"{Label}: {_gauge.Value:F0} / {_gauge.Max:F0}";
            g.DrawString(txt, font, textBrush, S(24), barRect.Top - S(26));
        }
    }
}
