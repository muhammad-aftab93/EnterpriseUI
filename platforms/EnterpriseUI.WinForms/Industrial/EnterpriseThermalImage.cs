using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using EnterpriseUI.Editors.Industrial;

namespace EnterpriseUI.WinForms;

/// <summary>A drawing laid over or under the image of an <see cref="EnterpriseThermalImageControl"/>; positions come from the processor's millimetre dimensions.</summary>
public interface IThermalImageLayer
{
    /// <summary>Background layers are drawn before the temperature image, foreground layers after it.</summary>
    bool IsBackground { get; }

    void Draw(Graphics g, Rectangle area, ThermalImageProcessor processor);
}

/// <summary>Maps millimetre positions of a thermal image to pixels.</summary>
public static class ThermalLayerGeometry
{
    public static float X(Rectangle area, ThermalImageProcessor p, double mm) => area.X + (float)(mm / p.WidthMm * area.Width);
    public static float Y(Rectangle area, ThermalImageProcessor p, double mm) => area.Y + (float)(mm / p.LengthMm * area.Height);
}

/// <summary>Table border and evenly spaced rollers (dark grey lines across the table).</summary>
public sealed class ThermalConveyorBackgroundLayer : IThermalImageLayer
{
    public bool IsBackground => true;
    public int RollerCount { get; set; } = 45;

    public void Draw(Graphics g, Rectangle area, ThermalImageProcessor processor)
    {
        using var line = new Pen(Color.FromArgb(70, 70, 74));
        for (var i = 0; i < RollerCount; i++)
        {
            var y = area.Y + (i + 0.5f) * area.Height / RollerCount;
            g.DrawLine(line, area.X, y, area.Right - 1, y);
        }

        using var border = new Pen(Color.FromArgb(110, 110, 116));
        g.DrawRectangle(border, area.X, area.Y, area.Width - 1, area.Height - 1);
    }
}

/// <summary>Table border and six arrows that show the direction of travel.</summary>
public sealed class ThermalArrowsBackgroundLayer : IThermalImageLayer
{
    public bool IsBackground => true;

    public void Draw(Graphics g, Rectangle area, ThermalImageProcessor processor)
    {
        using var border = new Pen(Color.FromArgb(110, 110, 116));
        g.DrawRectangle(border, area.X, area.Y, area.Width - 1, area.Height - 1);
        using var brush = new SolidBrush(Color.FromArgb(60, 255, 255, 255));
        var size = Math.Min(area.Width, area.Height) / 10f;
        for (var i = 0; i < 6; i++)
        {
            var cx = area.X + area.Width / 2f;
            var cy = area.Y + (i + 0.5f) * area.Height / 6f;
            g.FillPolygon(brush, new[] { new PointF(cx - size / 2, cy - size / 2), new PointF(cx + size / 2, cy - size / 2), new PointF(cx, cy + size / 2) });
        }
    }
}

/// <summary>Calibration factor in a box at the bottom-left corner.</summary>
public sealed class ThermalCalibrationLayer : IThermalImageLayer
{
    public ThermalCalibrationLayer(float factor) => Factor = factor;

    public float Factor { get; }
    public bool IsBackground => false;

    public void Draw(Graphics g, Rectangle area, ThermalImageProcessor processor)
    {
        using var font = new Font("Segoe UI", 9f);
        var text = "Factor " + Factor.ToString("F2", CultureInfo.CurrentCulture);
        var size = TextRenderer.MeasureText(text, font);
        var box = new Rectangle(area.X + 6, area.Bottom - size.Height - 10, size.Width + 8, size.Height + 4);
        using (var back = new SolidBrush(Color.FromArgb(20, 22, 26))) g.FillRectangle(back, box);
        TextRenderer.DrawText(g, text, font, box, Color.White, Color.FromArgb(20, 22, 26), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

/// <summary>Grid every 500 mm with the distances written along the first row, counted from the right edge.</summary>
public sealed class ThermalMeasurementGridLayer : IThermalImageLayer
{
    public ThermalMeasurementGridLayer(double loadLengthMm, double widthMm, double lengthMm)
    {
        LoadLengthMm = loadLengthMm;
        WidthMm = widthMm;
        LengthMm = lengthMm;
    }

    public double LoadLengthMm { get; }
    public double WidthMm { get; }
    public double LengthMm { get; }
    public double SpacingMm { get; set; } = 500;
    public bool IsBackground => false;

    public void Draw(Graphics g, Rectangle area, ThermalImageProcessor p)
    {
        using var line = new Pen(Color.FromArgb(90, 255, 255, 255)) { DashStyle = DashStyle.Dot };
        using var font = new Font("Segoe UI", 8f);
        for (var mm = SpacingMm; mm < WidthMm; mm += SpacingMm)
        {
            var x = area.Right - (float)(mm / WidthMm * area.Width);
            g.DrawLine(line, x, area.Y, x, area.Bottom - 1);
            var text = mm.ToString("0", CultureInfo.CurrentCulture);
            var size = TextRenderer.MeasureText(text, font);
            TextRenderer.DrawText(g, text, font, new Rectangle((int)x - size.Width / 2, area.Y + 2, size.Width + 2, size.Height), Color.White, Color.Transparent, TextFormatFlags.NoPadding);
        }

        for (var mm = SpacingMm; mm < Math.Min(LengthMm, LoadLengthMm > 0 ? LoadLengthMm : LengthMm); mm += SpacingMm)
        {
            var y = area.Y + (float)(mm / LengthMm * area.Height);
            g.DrawLine(line, area.X, y, area.Right - 1, y);
        }
    }
}

/// <summary>Pairs of horizontal reference lines at a fixed spacing; the selected line is red.</summary>
public sealed class ThermalReferenceLinesLayer : IThermalImageLayer
{
    public ThermalReferenceLinesLayer(double offsetMm, double widthMm, int selectedIndex = -1)
    {
        OffsetMm = offsetMm;
        WidthMm = widthMm;
        SelectedIndex = selectedIndex;
    }

    public double OffsetMm { get; }
    public double WidthMm { get; }
    public int SelectedIndex { get; }
    public double PairSpacingMm { get; set; } = 120;
    public bool IsBackground => false;

    public void Draw(Graphics g, Rectangle area, ThermalImageProcessor p)
    {
        var index = 0;
        for (var mm = OffsetMm; mm < p.LengthMm; mm += PairSpacingMm, index++)
        {
            var y = ThermalLayerGeometry.Y(area, p, mm);
            var left = ThermalLayerGeometry.X(area, p, (p.WidthMm - WidthMm) / 2);
            var right = ThermalLayerGeometry.X(area, p, (p.WidthMm + WidthMm) / 2);
            using var pen = new Pen(index == SelectedIndex ? Color.FromArgb(235, 40, 40) : Color.FromArgb(160, 255, 255, 255), index == SelectedIndex ? 2f : 1f);
            g.DrawLine(pen, left, y, right, y);
        }
    }
}

/// <summary>Box of one load on the image with its mean temperature and spread.</summary>
public sealed record ThermalItemBox(int Id, double XMm, double YMm, double WidthMm, double LengthMm, double MeanTemperature, double Deviation);

/// <summary>Draws the analysed loads: an outline, the identifier and the mean temperature with its deviation.</summary>
public sealed class ThermalAnalysisLayer : IThermalImageLayer
{
    public ThermalAnalysisLayer(IReadOnlyList<ThermalItemBox> boxes) => Boxes = boxes;

    public IReadOnlyList<ThermalItemBox> Boxes { get; }
    public bool IsBackground => false;

    public void Draw(Graphics g, Rectangle area, ThermalImageProcessor p)
    {
        using var font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        foreach (var box in Boxes)
        {
            var x0 = ThermalLayerGeometry.X(area, p, box.XMm);
            var y0 = ThermalLayerGeometry.Y(area, p, box.YMm);
            var x1 = ThermalLayerGeometry.X(area, p, box.XMm + box.WidthMm);
            var y1 = ThermalLayerGeometry.Y(area, p, box.YMm + box.LengthMm);
            using var pen = new Pen(Color.White, 1.5f) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(pen, x0, y0, x1 - x0, y1 - y0);
            var text = $"#{box.Id}  {box.MeanTemperature:0} ± {box.Deviation:0.0}";
            var size = TextRenderer.MeasureText(text, font);
            var label = new Rectangle((int)x0 + 3, (int)y0 + 3, size.Width + 6, size.Height + 2);
            using (var back = new SolidBrush(Color.FromArgb(20, 22, 26))) g.FillRectangle(back, label);
            TextRenderer.DrawText(g, text, font, label, Color.White, Color.FromArgb(20, 22, 26), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}

public sealed class ThermalHoverEventArgs : EventArgs
{
    public ThermalHoverEventArgs(double xMm, double yMm, double temperature)
    {
        XMm = xMm;
        YMm = yMm;
        Temperature = temperature;
    }

    public double XMm { get; }
    public double YMm { get; }
    public double Temperature { get; }
}

/// <summary>
/// Thermal image of a load scanned by a line scanner: the temperature matrix is scaled with bilinear filtering, corrected for the viewing angle,
/// edge filtered and coloured with a palette. Background and foreground layers (rollers, arrows, grid, reference lines, analysis results, calibration factor) can be added.
/// Statistics (minimum, maximum, average, spread, coverage) are available, and the temperature under the pointer is shown in a tooltip.
/// </summary>
public class EnterpriseThermalImageControl : EnterpriseControlBase
{
    private readonly ThemedToolTip _tip;
    private readonly List<IThermalImageLayer> _layers = new();
    private Bitmap? _cache;
    private Size _cacheSize;
    private bool _dirty = true;
    private bool _highDynamic;
    private bool _showStatistics;
    private EnterprisePaletteScaleControl? _scale;

    public EnterpriseThermalImageControl()
    {
        Size = new Size(300, 420);
        AccessibleRole = AccessibleRole.Graphic;
        _tip = new ThemedToolTip(() => Colors, () => Font);
        Processor = new ThermalImageProcessor();
        _layers.Add(new ThermalConveyorBackgroundLayer());
    }

    /// <summary>The temperature matrix, the dimensions, the palette and the statistics.</summary>
    [Browsable(false)]
    public ThermalImageProcessor Processor { get; }

    /// <summary>The layers in drawing order within their kind (background first, then the image, then foreground).</summary>
    [Browsable(false)]
    public IList<IThermalImageLayer> Layers => _layers;

    /// <summary>Uses the wide palette for scans that vary a lot.</summary>
    [DefaultValue(false)]
    public bool HighDynamicColorMode
    {
        get => _highDynamic;
        set
        {
            _highDynamic = value;
            Processor.Palette = value ? ThermalPalette.HighDynamic : ThermalPalette.Normal;
            if (_scale != null) _scale.HighDynamicColorMode = value;
            RefreshImage();
        }
    }

    [DefaultValue(false)]
    public bool ShowStatistics
    {
        get => _showStatistics;
        set { _showStatistics = value; Invalidate(); }
    }

    /// <summary>A colour scale that follows the palette and marks the temperature under the pointer.</summary>
    [Browsable(false)]
    public EnterprisePaletteScaleControl? LinkedScale
    {
        get => _scale;
        set
        {
            _scale = value;
            if (value != null) value.HighDynamicColorMode = _highDynamic;
        }
    }

    public event EventHandler<ThermalHoverEventArgs>? TemperatureHovered;

    public void SetDimensions(double widthMm, double lengthMm)
    {
        Processor.SetDimensions(widthMm, lengthMm);
        RefreshImage();
    }

    public void SetMeasurement(short[,] temperatures)
    {
        Processor.SetMeasurement(temperatures);
        RefreshImage();
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
    }

    public void AddLayer(IThermalImageLayer layer)
    {
        _layers.Add(layer);
        Invalidate();
    }

    public void ClearLayers()
    {
        _layers.Clear();
        Invalidate();
    }

    /// <summary>Call after changing <see cref="Processor"/> settings or the layer list in place.</summary>
    public void RefreshImage()
    {
        _dirty = true;
        Invalidate();
    }

    /// <summary>Renders the image with its layers into a bitmap of the given size.</summary>
    public Bitmap GetImage(Size size)
    {
        var bitmap = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        Chrome.PrepareOffscreen(g);
        g.Clear(Color.FromArgb(22, 24, 28));
        DrawImageAndLayers(g, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
        return bitmap;
    }

    private Rectangle ImageArea()
    {
        var avail = new Rectangle(S(2), S(2), Width - S(4), Height - S(4));
        var scale = Math.Min(avail.Width / Processor.WidthMm, avail.Height / Processor.LengthMm);
        var w = Math.Max(8, (int)(Processor.WidthMm * scale));
        var h = Math.Max(8, (int)(Processor.LengthMm * scale));
        return new Rectangle(avail.X + (avail.Width - w) / 2, avail.Y + (avail.Height - h) / 2, w, h);
    }

    private void DrawImageAndLayers(Graphics g, Rectangle area)
    {
        foreach (var layer in _layers.Where(l => l.IsBackground)) layer.Draw(g, area, Processor);
        if (Processor.HasData)
        {
            var size = area.Size;
            if (_cache == null || _dirty || _cacheSize != size)
            {
                _cache?.Dispose();
                _cache = Render(size);
                _cacheSize = size;
                _dirty = false;
            }

            g.DrawImageUnscaled(_cache, area.Location);
        }

        foreach (var layer in _layers.Where(l => !l.IsBackground)) layer.Draw(g, area, Processor);
    }

    private Bitmap Render(Size size)
    {
        var w = Math.Min(size.Width, 1200);
        var h = Math.Min(size.Height, 1200);
        var pixels = Processor.RenderPixels(w, h);
        var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
        finally { bitmap.UnlockBits(data); }
        if (w == size.Width && h == size.Height) return bitmap;
        var scaled = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(scaled))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(bitmap, new Rectangle(Point.Empty, size));
        }

        bitmap.Dispose();
        return scaled;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var area = ImageArea();
        if (!area.Contains(e.Location) || !Processor.HasData)
        {
            _tip.Hide();
            if (_scale != null) _scale.ChosenValue = null;
            return;
        }

        var xMm = (e.X - area.X) / (double)area.Width * Processor.WidthMm;
        var yMm = (e.Y - area.Y) / (double)area.Height * Processor.LengthMm;
        var t = Processor.TemperatureAt(xMm, yMm);
        if (_scale != null) _scale.ChosenValue = t > 0 ? t : null;
        TemperatureHovered?.Invoke(this, new ThermalHoverEventArgs(xMm, yMm, t));
        _tip.Show(this, t > 0 ? $"{t:0.#} °  ({xMm:0}, {yMm:0} mm)" : $"No load  ({xMm:0}, {yMm:0} mm)", new Point(e.X + S(14), e.Y - S(30)));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _tip.Hide();
        if (_scale != null) _scale.ChosenValue = null;
    }

    protected override AccessibleObject CreateAccessibilityInstance() =>
        new ValueAccessibleObject(this, () => Processor.HasData
            ? $"Minimum {Processor.Minimum:0}, maximum {Processor.Maximum:0}, average {Processor.Average:0}, coverage {Processor.CoveragePercent:0} percent"
            : "No measurement", name: () => "Thermal image");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Chrome.Prepare(g);
        var c = Colors;
        g.Clear(Parent?.BackColor ?? c.Surface);
        var area = ImageArea();
        using (var back = new SolidBrush(Color.FromArgb(22, 24, 28))) g.FillRectangle(back, area);
        DrawImageAndLayers(g, area);
        if (_showStatistics && Processor.HasData)
        {
            var lines = new[]
            {
                $"Min {Processor.Minimum:0}", $"Max {Processor.Maximum:0}", $"Avg {Processor.Average:0.#}",
                $"Dev75 {Processor.Deviation75:0.#}", $"Cover {Processor.CoveragePercent:0}%  {Processor.CoverageAreaSquareMetres:0.00} m²"
            };
            var w = lines.Max(l => Chrome.MeasureText(l, Font)) + S(14);
            var box = new Rectangle(S(6), S(6), w, lines.Length * Font.Height + S(10));
            using (var back = new SolidBrush(Color.FromArgb(20, 22, 26))) g.FillRectangle(back, box);
            for (var i = 0; i < lines.Length; i++)
                Chrome.DrawText(g, lines[i], Font, new Rectangle(box.X + S(7), box.Y + S(5) + i * Font.Height, box.Width - S(10), Font.Height), Color.White, back: Color.FromArgb(20, 22, 26));
        }

        using var border = new Pen(c.Border);
        g.DrawRectangle(border, area.X, area.Y, area.Width - 1, area.Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cache?.Dispose();
            _tip.Dispose();
        }

        base.Dispose(disposing);
    }
}
