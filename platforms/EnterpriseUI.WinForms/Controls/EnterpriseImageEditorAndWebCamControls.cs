using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using EnterpriseUI.Media;

namespace EnterpriseUI.WinForms;

public enum ImageEditorTool { Pan, Crop }

/// <summary>
/// Image editor: open and save PNG, JPEG, BMP, GIF and TIFF files, rotate, flip, crop, brightness, contrast, grayscale, sepia, invert,
/// zoom and pan, with undo and redo. The image is a copy; the original file is not touched until <see cref="SaveFile"/>.
/// </summary>
[DefaultProperty("Image")]
[DefaultEvent("ImageChanged")]
[ToolboxItem(true)]
[Description("Image editor with transform, crop and color adjustments.")]
public class EnterpriseImageEditorControl : EnterpriseContainerBase
{
    private const int MaxHistory = 20;
    private readonly ToolStrip _bar = new() { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top, CanOverflow = true, Padding = new Padding(4, 2, 4, 2) };
    private readonly ToolStripLabel _zoomLabel = new("100%");
    private readonly ToolStripLabel _info = new() { Alignment = ToolStripItemAlignment.Right };
    private readonly ToolStripButton _cropButton = new("Crop") { CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Drag to select an area, then press Enter" };
    private readonly Canvas _canvas;
    private readonly List<Bitmap> _undo = new();
    private readonly List<Bitmap> _redo = new();
    private readonly EnterpriseImageEditor _model = new();
    private Bitmap? _image;
    private string? _fileName;

    public EnterpriseImageEditorControl()
    {
        Size = new Size(720, 480);
        AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "Image editor";
        _canvas = new Canvas(this) { Dock = DockStyle.Fill };
        BuildToolbar();
        Controls.Add(_canvas);
        Controls.Add(_bar);
        ApplyTheme();
    }

    /// <summary>Raised when the picture changed because of an edit, undo or a new image.</summary>
    [Category("Property Changed")] public event EventHandler? ImageChanged;

    [Category("Property Changed")] public event EventHandler? ZoomChanged;

    [Browsable(false)] public EnterpriseImageEditor Model => _model;

    /// <summary>The current picture (a copy is returned).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Image? Image
    {
        get => _image is null ? null : (Image)_image.Clone();
        set
        {
            _undo.Clear();
            _redo.Clear();
            Replace(value is null ? null : ToBitmap(value), notify: true);
            _canvas.FitToView();
        }
    }

    [Browsable(false)] public bool HasImage => _image is not null;
    [Browsable(false)] public bool CanUndo => _undo.Count > 0;
    [Browsable(false)] public bool CanRedo => _redo.Count > 0;

    [Browsable(false)] public string? FileName => _fileName;

    [Category("Appearance"), DefaultValue(1.0)]
    public double Zoom
    {
        get => _canvas.Zoom;
        set => _canvas.SetZoom(value);
    }

    [Category("Behavior"), DefaultValue(ImageEditorTool.Pan)]
    public ImageEditorTool Tool
    {
        get => _canvas.Tool;
        set { _canvas.Tool = value; _cropButton.Checked = value == ImageEditorTool.Crop; }
    }

    [Category("Appearance"), DefaultValue(true)]
    public bool ShowToolbar { get => _bar.Visible; set => _bar.Visible = value; }

    public void LoadFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var loaded = System.Drawing.Image.FromStream(stream);
        _undo.Clear();
        _redo.Clear();
        _fileName = path;
        _model.ImageSource = path;
        Replace(ToBitmap(loaded), notify: true);
        _canvas.FitToView();
    }

    /// <summary>Saves in the format of the file extension (.png, .jpg, .bmp, .gif, .tif); PNG when unknown.</summary>
    public void SaveFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (_image is null) throw new InvalidOperationException("There is no image to save.");
        var format = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => ImageFormat.Jpeg,
            ".bmp" => ImageFormat.Bmp,
            ".gif" => ImageFormat.Gif,
            ".tif" or ".tiff" => ImageFormat.Tiff,
            _ => ImageFormat.Png
        };
        _image.Save(path, format);
        _fileName = path;
    }

    public void Undo()
    {
        if (_undo.Count == 0 || _image is null) return;
        _redo.Add(_image);
        var previous = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        Replace(previous, notify: true, keepHistory: true);
    }

    public void Redo()
    {
        if (_redo.Count == 0 || _image is null) return;
        _undo.Add(_image);
        var next = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        Replace(next, notify: true, keepHistory: true);
    }

    public void Rotate(RotateFlipType type) => Edit(bitmap => { var copy = (Bitmap)bitmap.Clone(); copy.RotateFlip(type); return copy; });
    public void RotateRight() { _model.RotateClockwise(); Rotate(RotateFlipType.Rotate90FlipNone); }
    public void RotateLeft() { _model.RotateCounterClockwise(); Rotate(RotateFlipType.Rotate270FlipNone); }
    public void FlipHorizontal() => Rotate(RotateFlipType.RotateNoneFlipX);
    public void FlipVertical() => Rotate(RotateFlipType.RotateNoneFlipY);

    public void Crop(Rectangle area)
    {
        if (_image is null) return;
        area.Intersect(new Rectangle(Point.Empty, _image.Size));
        if (area.Width < 1 || area.Height < 1) return;
        Edit(bitmap => bitmap.Clone(area, PixelFormat.Format32bppArgb));
    }

    /// <summary>Adds <paramref name="amount"/> (-1 to 1) to every color channel.</summary>
    public void AdjustBrightness(float amount) => ApplyMatrix(new[]
    {
        new float[] { 1, 0, 0, 0, 0 }, new float[] { 0, 1, 0, 0, 0 }, new float[] { 0, 0, 1, 0, 0 }, new float[] { 0, 0, 0, 1, 0 }, new[] { amount, amount, amount, 0, 1f }
    });

    /// <summary>Scales the distance of every channel from mid-gray; 1 keeps the image, above 1 adds contrast.</summary>
    public void AdjustContrast(float factor)
    {
        var shift = (1f - factor) / 2f;
        ApplyMatrix(new[]
        {
            new[] { factor, 0, 0, 0, 0 }, new[] { 0, factor, 0, 0, 0 }, new[] { 0, 0, factor, 0, 0 }, new float[] { 0, 0, 0, 1, 0 }, new[] { shift, shift, shift, 0, 1f }
        });
    }

    public void Grayscale() => ApplyMatrix(new[]
    {
        new[] { 0.299f, 0.299f, 0.299f, 0, 0 }, new[] { 0.587f, 0.587f, 0.587f, 0, 0 }, new[] { 0.114f, 0.114f, 0.114f, 0, 0 }, new float[] { 0, 0, 0, 1, 0 }, new float[] { 0, 0, 0, 0, 1 }
    });

    public void Sepia() => ApplyMatrix(new[]
    {
        new[] { 0.393f, 0.349f, 0.272f, 0, 0 }, new[] { 0.769f, 0.686f, 0.534f, 0, 0 }, new[] { 0.189f, 0.168f, 0.131f, 0, 0 }, new float[] { 0, 0, 0, 1, 0 }, new float[] { 0, 0, 0, 0, 1 }
    });

    public void Invert() => ApplyMatrix(new[]
    {
        new float[] { -1, 0, 0, 0, 0 }, new float[] { 0, -1, 0, 0, 0 }, new float[] { 0, 0, -1, 0, 0 }, new float[] { 0, 0, 0, 1, 0 }, new float[] { 1, 1, 1, 0, 1 }
    });

    public void ZoomIn() { _model.ZoomIn(); _canvas.SetZoom(_canvas.Zoom * 1.25); }
    public void ZoomOut() { _model.ZoomOut(); _canvas.SetZoom(_canvas.Zoom / 1.25); }
    public void FitToWindow() => _canvas.FitToView();

    private void ApplyMatrix(float[][] matrix) =>
        Edit(bitmap =>
        {
            var result = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(result);
            using var attributes = new ImageAttributes();
            attributes.SetColorMatrix(new ColorMatrix(matrix));
            g.DrawImage(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height), 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel, attributes);
            return result;
        });

    private void Edit(Func<Bitmap, Bitmap> change)
    {
        if (_image is null) return;
        var result = change(_image);
        _undo.Add(_image);
        if (_undo.Count > MaxHistory)
        {
            _undo[0].Dispose();
            _undo.RemoveAt(0);
        }

        foreach (var redo in _redo) redo.Dispose();
        _redo.Clear();
        Replace(result, notify: true, keepHistory: true);
    }

    private void Replace(Bitmap? bitmap, bool notify, bool keepHistory = false)
    {
        var old = _image;
        _image = bitmap;
        if (!keepHistory && old is not null) old.Dispose();
        _canvas.ImageReplaced();
        _info.Text = bitmap is null ? string.Empty : $"{bitmap.Width} \u00D7 {bitmap.Height}px";
        if (notify) ImageChanged?.Invoke(this, EventArgs.Empty);
    }

    private static Bitmap ToBitmap(Image image)
    {
        var bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
        bitmap.SetResolution(image.HorizontalResolution, image.VerticalResolution);
        using var g = Graphics.FromImage(bitmap);
        g.DrawImage(image, 0, 0, image.Width, image.Height);
        return bitmap;
    }

    private void BuildToolbar()
    {
        ToolStripButton Button(string text, string tip, Action action)
        {
            var button = new ToolStripButton(text) { ToolTipText = tip, DisplayStyle = ToolStripItemDisplayStyle.Text };
            button.Click += (_, _) => action();
            return button;
        }

        _bar.Items.Add(Button("Open", "Open an image file", () =>
        {
            using var dialog = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|All files|*.*" };
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
            try { LoadFile(dialog.FileName); }
            catch (Exception ex) when (ex is ArgumentException or IOException or OutOfMemoryException or UnauthorizedAccessException)
            {
                EnterpriseMessageBox.ShowMessage("The file is not a supported image.", "Image editor");
            }
        }));
        _bar.Items.Add(Button("Save", "Save the image", () =>
        {
            if (_image is null) return;
            using var dialog = new SaveFileDialog { Filter = "PNG|*.png|JPEG|*.jpg|Bitmap|*.bmp|GIF|*.gif|TIFF|*.tif", FileName = _fileName is null ? "image.png" : Path.GetFileName(_fileName) };
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) SaveFile(dialog.FileName);
        }));
        _bar.Items.Add(new ToolStripSeparator());
        _bar.Items.Add(Button("\u21B6", "Undo", Undo));
        _bar.Items.Add(Button("\u21B7", "Redo", Redo));
        _bar.Items.Add(new ToolStripSeparator());
        _bar.Items.Add(Button("\u27F2", "Rotate left", RotateLeft));
        _bar.Items.Add(Button("\u27F3", "Rotate right", RotateRight));
        _bar.Items.Add(Button("\u21C6", "Flip horizontally", FlipHorizontal));
        _bar.Items.Add(Button("\u21C5", "Flip vertically", FlipVertical));
        _cropButton.CheckedChanged += (_, _) => _canvas.Tool = _cropButton.Checked ? ImageEditorTool.Crop : ImageEditorTool.Pan;
        _bar.Items.Add(_cropButton);
        _bar.Items.Add(new ToolStripSeparator());

        var adjust = new ToolStripDropDownButton("Adjust") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        void Item(string text, Action action)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += (_, _) => action();
            adjust.DropDownItems.Add(item);
        }

        Item("Brighter", () => AdjustBrightness(0.08f));
        Item("Darker", () => AdjustBrightness(-0.08f));
        Item("More contrast", () => AdjustContrast(1.15f));
        Item("Less contrast", () => AdjustContrast(0.87f));
        adjust.DropDownItems.Add(new ToolStripSeparator());
        Item("Grayscale", Grayscale);
        Item("Sepia", Sepia);
        Item("Invert colors", Invert);
        _bar.Items.Add(adjust);
        _bar.Items.Add(new ToolStripSeparator());
        _bar.Items.Add(Button("\u2212", "Zoom out", ZoomOut));
        _bar.Items.Add(_zoomLabel);
        _bar.Items.Add(Button("+", "Zoom in", ZoomIn));
        _bar.Items.Add(Button("Fit", "Fit to window", FitToWindow));
        _bar.Items.Add(Button("100%", "Actual size", () => _canvas.SetZoom(1.0)));
        _bar.Items.Add(_info);
    }

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        if (_canvas is not null) ApplyTheme();
    }

    private void ApplyTheme()
    {
        EnterpriseMenuRenderer.Apply(_bar);
        _zoomLabel.ForeColor = Colors.Text;
        _info.ForeColor = Colors.Muted;
        _canvas.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _image?.Dispose();
            foreach (var bitmap in _undo.Concat(_redo)) bitmap.Dispose();
            _undo.Clear();
            _redo.Clear();
        }

        base.Dispose(disposing);
    }

    private sealed class Canvas : EnterpriseScrollableControl
    {
        private readonly EnterpriseImageEditorControl _owner;
        private double _zoom = 1.0;
        private Point _cropStart;
        private Rectangle _crop;
        private bool _selecting;
        private Point _panStart;
        private Point _panScroll;
        private bool _panning;

        public Canvas(EnterpriseImageEditorControl owner)
        {
            _owner = owner;
            TabStop = true;
        }

        public double Zoom => _zoom;
        public ImageEditorTool Tool { get; set; }

        protected override int LineHeight => S(40);

        protected override Size ContentSize => _owner._image is null ? Size.Empty : new Size((int)Math.Ceiling(_owner._image.Width * _zoom) + S(40), (int)Math.Ceiling(_owner._image.Height * _zoom) + S(40));

        public void SetZoom(double zoom)
        {
            _zoom = Math.Max(0.05, Math.Min(16, zoom));
            _owner._model.Zoom = _zoom;
            _owner._zoomLabel.Text = Math.Round(_zoom * 100).ToString("0", CultureInfo.CurrentCulture) + "%";
            UpdateScrollBars();
            Invalidate();
            _owner.ZoomChanged?.Invoke(_owner, EventArgs.Empty);
        }

        public void FitToView()
        {
            if (_owner._image is null) { SetZoom(1.0); return; }
            var view = ViewPort;
            var fit = Math.Min((view.Width - S(40)) / (double)_owner._image.Width, (view.Height - S(40)) / (double)_owner._image.Height);
            SetZoom(Math.Min(1.0, Math.Max(0.05, fit)));
        }

        public void ImageReplaced()
        {
            _crop = Rectangle.Empty;
            UpdateScrollBars();
            Invalidate();
        }

        private Rectangle ImageRect()
        {
            var image = _owner._image;
            if (image is null) return Rectangle.Empty;
            var view = ViewPort;
            var width = (int)Math.Round(image.Width * _zoom);
            var height = (int)Math.Round(image.Height * _zoom);
            var x = width + S(40) <= view.Width ? view.X + (view.Width - width) / 2 : view.X + S(20) - ScrollX;
            var y = height + S(40) <= view.Height ? view.Y + (view.Height - height) / 2 : view.Y + S(20) - ScrollY;
            return new Rectangle(x, y, width, height);
        }

        private Point ToImage(Point p)
        {
            var rect = ImageRect();
            return new Point((int)Math.Round((p.X - rect.X) / _zoom), (int)Math.Round((p.Y - rect.Y) / _zoom));
        }

        protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Enter or Keys.Escape || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter && Tool == ImageEditorTool.Crop && !_crop.IsEmpty)
            {
                _owner.Crop(_crop);
                _crop = Rectangle.Empty;
                _owner.Tool = ImageEditorTool.Pan;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape) { _crop = Rectangle.Empty; Invalidate(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.Z) { _owner.Undo(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.Y) { _owner.Redo(); e.Handled = true; }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) == Keys.Control)
            {
                SetZoom(_zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15));
                return;
            }

            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left || _owner._image is null) return;
            if (Tool == ImageEditorTool.Crop)
            {
                _cropStart = ToImage(e.Location);
                _crop = Rectangle.Empty;
                _selecting = true;
                Capture = true;
            }
            else
            {
                _panning = true;
                _panStart = e.Location;
                _panScroll = new Point(ScrollX, ScrollY);
                Capture = true;
                Cursor = Cursors.SizeAll;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_selecting && _owner._image is { } image)
            {
                var current = ToImage(e.Location);
                var rect = Rectangle.FromLTRB(Math.Min(_cropStart.X, current.X), Math.Min(_cropStart.Y, current.Y), Math.Max(_cropStart.X, current.X), Math.Max(_cropStart.Y, current.Y));
                rect.Intersect(new Rectangle(Point.Empty, image.Size));
                _crop = rect;
                Invalidate();
            }
            else if (_panning) ScrollTo(Math.Max(0, _panScroll.X - (e.X - _panStart.X)), Math.Max(0, _panScroll.Y - (e.Y - _panStart.Y)));
            else Cursor = Tool == ImageEditorTool.Crop ? Cursors.Cross : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _selecting = false;
            _panning = false;
            Capture = false;
            Cursor = Tool == ImageEditorTool.Crop ? Cursors.Cross : Cursors.Default;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Chrome.Prepare(g);
            var c = Colors;
            g.Clear(c.HighContrast ? c.Surface : Chrome.Blend(c.Header, c.Border, 0.3));
            var image = _owner._image;
            using (var frame = new Pen(c.Border)) g.DrawRectangle(frame, 0, 0, Width - 1, Height - 1);
            if (image is null)
            {
                Chrome.DrawText(g, "Open an image to edit it.", Font, ViewPort, c.Muted, ContentAlignment.MiddleCenter);
                return;
            }

            var rect = ImageRect();
            var state = g.Save();
            g.SetClip(ViewPort);
            using (var checker = new HatchBrush(HatchStyle.LargeCheckerBoard, Color.FromArgb(210, 210, 210), Color.White)) g.FillRectangle(checker, rect);
            g.InterpolationMode = _zoom < 1 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(image, rect);
            using (var edge = new Pen(c.Border)) g.DrawRectangle(edge, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);

            if (!_crop.IsEmpty)
            {
                var area = new Rectangle(rect.X + (int)(_crop.X * _zoom), rect.Y + (int)(_crop.Y * _zoom), (int)(_crop.Width * _zoom), (int)(_crop.Height * _zoom));
                using var dim = new SolidBrush(Color.FromArgb(120, 0, 0, 0));
                using (var region = new Region(rect))
                {
                    region.Exclude(area);
                    g.FillRegion(dim, region);
                }

                using var pen = new Pen(Color.White, 1.5f) { DashStyle = DashStyle.Dash };
                g.DrawRectangle(pen, area);
                var label = $"{_crop.Width} \u00D7 {_crop.Height}";
                Chrome.DrawText(g, label, Font, new Rectangle(area.X + 4, area.Y + 4, S(100), S(20)), Color.White);
            }

            g.Restore(state);
        }
    }
}

/// <summary>A source of video frames for <see cref="EnterpriseWebCamControl"/>; implement it with a capture library to show a real camera.</summary>
public interface IEnterpriseWebCamSource : IDisposable
{
    /// <summary>Name shown on the overlay.</summary>
    string Name { get; }

    /// <summary>Size of the frames in pixels.</summary>
    Size FrameSize { get; }

    void Start();
    void Stop();

    /// <summary>The newest frame, or null when none is ready. The caller owns the bitmap.</summary>
    Bitmap? GetFrame();
}

/// <summary>Generated test picture: a gradient with a moving bar and a clock. Use it to try the control without a camera.</summary>
public sealed class TestPatternWebCamSource : IEnterpriseWebCamSource
{
    private readonly System.Diagnostics.Stopwatch _clock = new();

    public string Name => "Test pattern 640x480";
    public Size FrameSize => new(640, 480);
    public void Start() => _clock.Start();
    public void Stop() => _clock.Reset();

    public Bitmap? GetFrame()
    {
        if (!_clock.IsRunning) return null;
        var t = _clock.Elapsed.TotalSeconds;
        var frame = new Bitmap(640, 480, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(frame);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new LinearGradientBrush(new Rectangle(0, 0, 640, 480), Color.FromArgb(30, 60, 110), Color.FromArgb(20, 140, 160), (float)(t * 20 % 360)))
            g.FillRectangle(back, 0, 0, 640, 480);
        var x = (float)(t * 120 % 700) - 30;
        using (var bar = new SolidBrush(Color.FromArgb(120, 255, 255, 255))) g.FillRectangle(bar, x, 0, 40, 480);
        using var pen = new Pen(Color.FromArgb(80, 255, 255, 255), 1f);
        for (var i = 0; i <= 640; i += 64) g.DrawLine(pen, i, 0, i, 480);
        for (var i = 0; i <= 480; i += 48) g.DrawLine(pen, 0, i, 640, i);
        using var font = new Font("Segoe UI", 28f, FontStyle.Bold);
        g.DrawString(DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture), font, Brushes.White, 20, 20);
        return frame;
    }

    public void Dispose() => _clock.Stop();
}

/// <summary>
/// Live video view with start, stop, snapshot and recording of frames to image files. Frames come from an
/// <see cref="IEnterpriseWebCamSource"/>; the default source is a generated test pattern, so connect your capture library by implementing the interface.
/// </summary>
[DefaultProperty("Source")]
[DefaultEvent("SnapshotTaken")]
[ToolboxItem(true)]
[Description("Live video view with snapshot and recording.")]
public class EnterpriseWebCamControl : EnterpriseContainerBase
{
    private readonly EnterpriseWebCam _model = new();
    private readonly Surface _surface;
    private readonly EnterpriseButtonControl _start = new() { Text = "Start", Variant = EnterpriseButtonVariant.Primary, Height = 30 };
    private readonly EnterpriseButtonControl _snapshot = new() { Text = "Snapshot", Variant = EnterpriseButtonVariant.Secondary, Height = 30 };
    private readonly EnterpriseButtonControl _record = new() { Text = "Record", Variant = EnterpriseButtonVariant.Outline, Height = 30 };
    private readonly Panel _bar = new() { Dock = DockStyle.Bottom };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
    private IEnterpriseWebCamSource _source = new TestPatternWebCamSource();
    private Bitmap? _frame;
    private int _frames;
    private long _fpsStart = Environment.TickCount64;
    private double _fps;
    private string? _recordFolder;
    private int _recordIndex;
    private long _lastRecorded;
    private bool _mirror;

    public EnterpriseWebCamControl()
    {
        Size = new Size(520, 420);
        AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "Camera";
        _surface = new Surface(this) { Dock = DockStyle.Fill };
        _bar.Height = 44;
        _bar.Controls.AddRange(new Control[] { _start, _snapshot, _record });
        Controls.Add(_surface);
        Controls.Add(_bar);
        _timer.Tick += OnTick;
        _start.Click += (_, _) => { if (IsStreaming) Stop(); else Start(); };
        _snapshot.Click += (_, _) => TakeSnapshot();
        _record.Click += (_, _) => ToggleRecording();
        UpdateButtons();
    }

    /// <summary>Raised when <see cref="TakeSnapshot"/> captured a frame; dispose the picture when done.</summary>
    [Category("Behavior")] public event EventHandler<Bitmap>? SnapshotTaken;

    [Category("Behavior")] public event EventHandler? StreamStateChanged;

    [Browsable(false)] public EnterpriseWebCam Model => _model;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IEnterpriseWebCamSource Source
    {
        get => _source;
        set
        {
            var running = IsStreaming;
            if (running) Stop();
            _source.Dispose();
            _source = value ?? throw new ArgumentNullException(nameof(value));
            _model.DeviceName = _source.Name;
            if (running) Start();
            _surface.Invalidate();
        }
    }

    [Browsable(false)] public bool IsStreaming => _timer.Enabled;
    [Browsable(false)] public bool IsRecording => _recordFolder is not null;
    [Browsable(false)] public double FramesPerSecond => _fps;

    /// <summary>Flips the picture horizontally, like a mirror.</summary>
    [Category("Appearance"), DefaultValue(false)]
    public bool Mirror { get => _mirror; set { _mirror = value; _surface.Invalidate(); } }

    [Category("Appearance"), DefaultValue(true)]
    public bool ShowOverlay { get; set; } = true;

    [Category("Appearance"), DefaultValue(true)]
    public bool ShowControlBar { get => _bar.Visible; set => _bar.Visible = value; }

    public void Start()
    {
        if (IsStreaming) return;
        _source.Start();
        _model.DeviceName = _source.Name;
        _model.StartStream();
        _frames = 0;
        _fpsStart = Environment.TickCount64;
        _timer.Start();
        UpdateButtons();
        StreamStateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Stop()
    {
        if (!IsStreaming) return;
        _timer.Stop();
        StopRecording();
        _source.Stop();
        _model.StopStream();
        UpdateButtons();
        _surface.Invalidate();
        StreamStateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Copies the current frame; returns null when nothing is streaming.</summary>
    public Bitmap? TakeSnapshot()
    {
        if (_frame is null) return null;
        var copy = (Bitmap)_frame.Clone();
        if (_mirror) copy.RotateFlip(RotateFlipType.RotateNoneFlipX);
        _model.TakeSnapshot();
        SnapshotTaken?.Invoke(this, copy);
        return copy;
    }

    /// <summary>Saves every frame (about ten per second) as a numbered JPEG in <paramref name="folder"/> until <see cref="StopRecording"/>.</summary>
    public void StartRecording(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        Directory.CreateDirectory(folder);
        _recordFolder = folder;
        _recordIndex = 0;
        _model.IsRecording = true;
        UpdateButtons();
    }

    public void StopRecording()
    {
        if (_recordFolder is null) return;
        _recordFolder = null;
        _model.IsRecording = false;
        UpdateButtons();
        _surface.Invalidate();
    }

    private void ToggleRecording()
    {
        if (IsRecording) { StopRecording(); return; }
        using var dialog = new FolderBrowserDialog { Description = "Folder for the recorded frames" };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        if (!IsStreaming) Start();
        StartRecording(dialog.SelectedPath);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var frame = _source.GetFrame();
        if (frame is null) return;
        var old = _frame;
        _frame = frame;
        old?.Dispose();
        _frames++;
        var elapsed = Environment.TickCount64 - _fpsStart;
        if (elapsed >= 1000)
        {
            _fps = _frames * 1000.0 / elapsed;
            _frames = 0;
            _fpsStart = Environment.TickCount64;
        }

        if (_recordFolder is not null && Environment.TickCount64 - _lastRecorded >= 100)
        {
            _lastRecorded = Environment.TickCount64;
            try { frame.Save(Path.Combine(_recordFolder, $"frame_{++_recordIndex:000000}.jpg"), ImageFormat.Jpeg); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException) { StopRecording(); }
        }

        _surface.Invalidate();
    }

    private void UpdateButtons()
    {
        _start.Text = IsStreaming ? "Stop" : "Start";
        _start.Variant = IsStreaming ? EnterpriseButtonVariant.Danger : EnterpriseButtonVariant.Primary;
        _snapshot.Enabled = IsStreaming;
        _record.Text = IsRecording ? "Stop rec" : "Record";
        _record.Variant = IsRecording ? EnterpriseButtonVariant.Danger : EnterpriseButtonVariant.Outline;
        PerformLayout();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var x = S(8);
        var y = (_bar.Height - S(30)) / 2;
        foreach (var button in new Control[] { _start, _snapshot, _record })
        {
            button.SetBounds(x, y, S(96), S(30));
            x += S(104);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _source.Dispose();
            _frame?.Dispose();
        }

        base.Dispose(disposing);
    }

    private sealed class Surface : EnterpriseControlBase
    {
        private readonly EnterpriseWebCamControl _owner;

        public Surface(EnterpriseWebCamControl owner)
        {
            _owner = owner;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Chrome.Prepare(g);
            g.Clear(Color.Black);
            var frame = _owner._frame;
            if (frame is null || !_owner.IsStreaming)
            {
                Chrome.DrawText(g, "Camera is off", Font, new Rectangle(0, 0, Width, Height), Color.FromArgb(170, 170, 170), ContentAlignment.MiddleCenter);
                return;
            }

            var scale = Math.Min(Width / (double)frame.Width, Height / (double)frame.Height);
            var rect = new Rectangle((int)((Width - frame.Width * scale) / 2), (int)((Height - frame.Height * scale) / 2), (int)(frame.Width * scale), (int)(frame.Height * scale));
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            if (_owner._mirror)
            {
                g.TranslateTransform(rect.Right + rect.X, 0);
                g.ScaleTransform(-1, 1);
            }

            g.DrawImage(frame, rect);
            g.ResetTransform();
            if (!_owner.ShowOverlay) return;
            var text = $"{_owner._source.Name}   {frame.Width}\u00D7{frame.Height}   {_owner._fps:0} fps";
            using (var back = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillRectangle(back, 0, 0, Width, S(24));
            Chrome.DrawText(g, text, Font, new Rectangle(S(8), 0, Width - S(16), S(24)), Color.White);
            if (_owner.IsRecording)
            {
                using var red = new SolidBrush(Color.FromArgb(230, 30, 30));
                g.FillEllipse(red, Width - S(28), S(6), S(12), S(12));
            }
        }
    }
}
