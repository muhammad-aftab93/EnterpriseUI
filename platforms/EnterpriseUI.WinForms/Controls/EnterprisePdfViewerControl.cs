using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using EnterpriseUI.Pdf;

namespace EnterpriseUI.WinForms;

public enum PdfFitMode { None, FitWidth, FitPage }

/// <summary>
/// Document viewer for PDF files. It opens PDFs through <see cref="EnterprisePdfEngine"/> (uncompressed and Flate text content),
/// shows each page as paper with its text, and offers paging, zoom, fit to width or page, and text search with highlights.
/// Images and vector graphics inside a PDF are not rendered.
/// </summary>
[DefaultProperty("Document")]
[DefaultEvent("PageChanged")]
[ToolboxItem(true)]
[Description("PDF viewer with paging, zoom and search.")]
public class EnterprisePdfViewerControl : EnterpriseContainerBase
{
    private readonly ToolStrip _bar = new() { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top, CanOverflow = true, Padding = new Padding(4, 2, 4, 2) };
    private readonly PdfSurface _surface;
    private readonly ToolStripTextBox _pageBox = new() { Width = 46, TextBoxTextAlign = HorizontalAlignment.Center, ToolTipText = "Page number" };
    private readonly ToolStripLabel _pageCount = new("/ 0");
    private readonly ToolStripComboBox _zoomBox = new() { Width = 86, DropDownStyle = ComboBoxStyle.DropDown, ToolTipText = "Zoom" };
    private readonly ToolStripTextBox _searchBox = new() { Width = 140, ToolTipText = "Find text" };
    private readonly ToolStripLabel _matches = new(string.Empty);
    private bool _showToolbar = true;
    private bool _syncing;

    public EnterprisePdfViewerControl()
    {
        Size = new Size(720, 520);
        AccessibleRole = AccessibleRole.Document;
        AccessibleName = "PDF viewer";
        _surface = new PdfSurface(this) { Dock = DockStyle.Fill };
        BuildToolbar();
        Controls.Add(_surface);
        Controls.Add(_bar);
        _surface.PageChanged += (_, _) =>
        {
            SyncToolbar();
            PageChanged?.Invoke(this, EventArgs.Empty);
        };
        _surface.ZoomChanged += (_, _) =>
        {
            SyncToolbar();
            ZoomChanged?.Invoke(this, EventArgs.Empty);
        };
        SyncToolbar();
        ApplyToolbarTheme();
    }

    [Category("Behavior")] public event EventHandler? PageChanged;
    [Category("Behavior")] public event EventHandler? ZoomChanged;

    /// <summary>Raised after a document was loaded.</summary>
    [Category("Behavior")] public event EventHandler? DocumentLoaded;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfDocument? Document
    {
        get => _surface.Document;
        set
        {
            _surface.Document = value;
            SyncToolbar();
            DocumentLoaded?.Invoke(this, EventArgs.Empty);
        }
    }

    [Browsable(false)] public int PageCount => _surface.Document?.Pages.Count ?? 0;

    /// <summary>The page that is mostly in view, counted from 1.</summary>
    [Browsable(false)]
    public int CurrentPage
    {
        get => _surface.CurrentPage;
        set => GoToPage(value);
    }

    /// <summary>1.0 is 100 percent (one PDF point is 96/72 pixels).</summary>
    [Category("Appearance"), DefaultValue(1.0)]
    public double ZoomFactor
    {
        get => _surface.Zoom;
        set => _surface.SetZoom(value, PdfFitMode.None);
    }

    [Category("Appearance"), DefaultValue(PdfFitMode.None)]
    public PdfFitMode FitMode
    {
        get => _surface.Fit;
        set => _surface.SetZoom(_surface.Zoom, value);
    }

    [Category("Appearance"), DefaultValue(true)]
    public bool ShowToolbar
    {
        get => _showToolbar;
        set { _showToolbar = value; _bar.Visible = value; }
    }

    [Browsable(false)] public int MatchCount => _surface.MatchCount;

    public void LoadFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Load(File.ReadAllBytes(path));
    }

    public void Load(byte[] data) => Document = EnterprisePdfEngine.Read(data);

    /// <summary>Lays out <paramref name="text"/> onto pages and shows it.</summary>
    public void LoadText(string title, string text) =>
        Document = EnterprisePdfEngine.CreateFromLines(title, (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'));

    public void Save(string path)
    {
        if (_surface.Document is null) throw new InvalidOperationException("No document is loaded.");
        File.WriteAllBytes(path, EnterprisePdfEngine.Write(_surface.Document));
    }

    public void GoToPage(int page) => _surface.GoToPage(page);
    public void NextPage() => _surface.GoToPage(_surface.CurrentPage + 1);
    public void PreviousPage() => _surface.GoToPage(_surface.CurrentPage - 1);
    public void ZoomIn() => _surface.SetZoom(_surface.Zoom * 1.25, PdfFitMode.None);
    public void ZoomOut() => _surface.SetZoom(_surface.Zoom / 1.25, PdfFitMode.None);

    /// <summary>Highlights every occurrence of <paramref name="text"/> and scrolls to the first; returns the number of matches.</summary>
    public int Find(string text)
    {
        var count = _surface.Search(text);
        _matches.Text = string.IsNullOrEmpty(text) ? string.Empty : count == 0 ? "No matches" : count.ToString(CultureInfo.CurrentCulture) + " found";
        return count;
    }

    public void FindNext() => _surface.StepMatch(1);
    public void FindPrevious() => _surface.StepMatch(-1);

    /// <summary>The text of one page, or of the whole document when <paramref name="page"/> is 0.</summary>
    public string GetText(int page = 0)
    {
        var document = _surface.Document;
        if (document is null) return string.Empty;
        if (page == 0) return EnterprisePdfEngine.ExtractText(document);
        return page > document.Pages.Count ? string.Empty : string.Join(Environment.NewLine, document.Pages[page - 1].TextElements);
    }

    private void BuildToolbar()
    {
        ToolStripButton Button(string text, string tip, Action action)
        {
            var button = new ToolStripButton(text) { ToolTipText = tip, DisplayStyle = ToolStripItemDisplayStyle.Text, AutoSize = true, Font = new Font("Segoe UI Symbol", 10f) };
            button.Click += (_, _) => action();
            return button;
        }

        var open = Button("\U0001F4C2", "Open a PDF file", () =>
        {
            using var dialog = new OpenFileDialog { Filter = "PDF files (*.pdf)|*.pdf|All files (*.*)|*.*" };
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
            try { LoadFile(dialog.FileName); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                EnterpriseMessageBox.ShowMessage(ex.Message, "PDF viewer");
            }
        });
        _bar.Items.Add(open);
        _bar.Items.Add(new ToolStripSeparator());
        _bar.Items.Add(Button("\u25C0", "Previous page", PreviousPage));
        _bar.Items.Add(_pageBox);
        _bar.Items.Add(_pageCount);
        _bar.Items.Add(Button("\u25B6", "Next page", NextPage));
        _bar.Items.Add(new ToolStripSeparator());
        _bar.Items.Add(Button("\u2212", "Zoom out", ZoomOut));
        _zoomBox.Items.AddRange(new object[] { "50%", "75%", "100%", "125%", "150%", "200%", "300%", "Fit width", "Fit page" });
        _bar.Items.Add(_zoomBox);
        _bar.Items.Add(Button("+", "Zoom in", ZoomIn));
        _bar.Items.Add(new ToolStripSeparator());
        _bar.Items.Add(_searchBox);
        _bar.Items.Add(Button("\u25B2", "Previous match", FindPrevious));
        _bar.Items.Add(Button("\u25BC", "Next match", FindNext));
        _bar.Items.Add(_matches);

        _pageBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            if (int.TryParse(_pageBox.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var page)) GoToPage(page);
            e.Handled = e.SuppressKeyPress = true;
        };
        _zoomBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            ApplyZoomText(_zoomBox.Text);
            e.Handled = e.SuppressKeyPress = true;
        };
        _zoomBox.SelectedIndexChanged += (_, _) => { if (!_syncing) ApplyZoomText(_zoomBox.Text); };
        _searchBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            if (_searchBox.Text == _surface.SearchText && _surface.MatchCount > 0) FindNext();
            else Find(_searchBox.Text);
            e.Handled = e.SuppressKeyPress = true;
        };
    }

    private void ApplyZoomText(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.StartsWith("Fit w", StringComparison.OrdinalIgnoreCase)) { FitMode = PdfFitMode.FitWidth; return; }
        if (trimmed.StartsWith("Fit p", StringComparison.OrdinalIgnoreCase)) { FitMode = PdfFitMode.FitPage; return; }
        if (double.TryParse(trimmed.TrimEnd('%'), NumberStyles.Float, CultureInfo.CurrentCulture, out var percent) && percent > 0) ZoomFactor = percent / 100.0;
        else SyncToolbar();
    }

    private void SyncToolbar()
    {
        _syncing = true;
        try
        {
            _pageBox.Text = PageCount == 0 ? string.Empty : _surface.CurrentPage.ToString(CultureInfo.CurrentCulture);
            _pageCount.Text = "/ " + PageCount.ToString(CultureInfo.CurrentCulture);
            _zoomBox.Text = _surface.Fit switch
            {
                PdfFitMode.FitWidth => "Fit width",
                PdfFitMode.FitPage => "Fit page",
                _ => Math.Round(_surface.Zoom * 100).ToString("0", CultureInfo.CurrentCulture) + "%"
            };
        }
        finally { _syncing = false; }
    }

    protected override void OnThemeApplied()
    {
        base.OnThemeApplied();
        if (_surface is not null) ApplyToolbarTheme();
    }

    private void ApplyToolbarTheme()
    {
        EnterpriseMenuRenderer.Apply(_bar);
        var c = Colors;
        foreach (var box in new[] { _pageBox.TextBox, _searchBox.TextBox })
        {
            box.BackColor = c.Surface;
            box.ForeColor = c.Text;
        }

        _zoomBox.ComboBox.BackColor = c.Surface;
        _zoomBox.ComboBox.ForeColor = c.Text;
        _zoomBox.ComboBox.FlatStyle = FlatStyle.Flat;
        _pageCount.ForeColor = c.Muted;
        _matches.ForeColor = c.Muted;
        _surface.Invalidate();
    }

    /// <summary>The scrolling page surface.</summary>
    private sealed class PdfSurface : EnterpriseScrollableControl
    {
        private const double PointToPixel = 96.0 / 72.0;
        private readonly EnterprisePdfViewerControl _owner;
        private readonly List<(int Page, int Line, int Start, int Length)> _hits = new();
        private PdfDocument? _document;
        private double _zoom = 1.0;
        private PdfFitMode _fit;
        private int _currentPage = 1;
        private int _currentHit = -1;
        private string _searchText = string.Empty;
        private Font? _font;
        private float _fontSize;

        public PdfSurface(EnterprisePdfViewerControl owner)
        {
            _owner = owner;
            TabStop = true;
        }

        public event EventHandler? PageChanged;
        public event EventHandler? ZoomChanged;

        public PdfDocument? Document
        {
            get => _document;
            set
            {
                _document = value;
                _currentPage = 1;
                _hits.Clear();
                _currentHit = -1;
                _searchText = string.Empty;
                RecalculateFit();
                UpdateScrollBars();
                ScrollTo(0, 0);
                Invalidate();
            }
        }

        public double Zoom => _zoom;
        public PdfFitMode Fit => _fit;
        public int CurrentPage => _currentPage;
        public int MatchCount => _hits.Count;
        public string SearchText => _searchText;

        private float Scale => (float)(_zoom * PointToPixel * DpiScale);
        private int Gap => S(14);
        private int Pad => S(18);

        protected override int LineHeight => S(48);

        protected override Size ContentSize
        {
            get
            {
                if (_document is null || _document.Pages.Count == 0) return Size.Empty;
                var width = _document.Pages.Max(p => (int)Math.Ceiling(p.Width * Scale)) + Pad * 2;
                var height = _document.Pages.Sum(p => (int)Math.Ceiling(p.Height * Scale) + Gap) + Pad * 2 - Gap;
                return new Size(width, height);
            }
        }

        public void SetZoom(double zoom, PdfFitMode fit)
        {
            _fit = fit;
            var target = fit == PdfFitMode.None ? Math.Max(0.1, Math.Min(8.0, zoom)) : ComputeFit(fit);
            var changed = Math.Abs(target - _zoom) > 1e-6;
            var page = _currentPage;
            _zoom = target;
            UpdateScrollBars();
            if (changed) GoToPage(page);
            ZoomChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }

        private double ComputeFit(PdfFitMode fit)
        {
            if (_document is null || _document.Pages.Count == 0) return _zoom;
            var view = ViewPort;
            var page = _document.Pages[Math.Max(0, Math.Min(_document.Pages.Count - 1, _currentPage - 1))];
            var byWidth = (view.Width - Pad * 2 - ScrollBarSize) / (page.Width * PointToPixel * DpiScale);
            if (fit == PdfFitMode.FitWidth) return Math.Max(0.1, Math.Min(8.0, byWidth));
            var byHeight = (view.Height - Pad * 2) / (page.Height * PointToPixel * DpiScale);
            return Math.Max(0.1, Math.Min(8.0, Math.Min(byWidth, byHeight)));
        }

        private void RecalculateFit()
        {
            if (_fit != PdfFitMode.None) _zoom = ComputeFit(_fit);
        }

        protected override void OnResize(EventArgs e)
        {
            if (_fit != PdfFitMode.None && _document is not null)
            {
                var before = _zoom;
                RecalculateFit();
                if (Math.Abs(before - _zoom) > 1e-6) ZoomChanged?.Invoke(this, EventArgs.Empty);
            }

            base.OnResize(e);
        }

        private int PageTop(int index)
        {
            var top = Pad;
            for (var i = 0; i < index; i++) top += (int)Math.Ceiling(_document!.Pages[i].Height * Scale) + Gap;
            return top;
        }

        public void GoToPage(int page)
        {
            if (_document is null || _document.Pages.Count == 0) return;
            page = Math.Max(1, Math.Min(_document.Pages.Count, page));
            ScrollTo(ScrollX, Math.Max(0, PageTop(page - 1) - Gap));
            SetCurrent(page);
        }

        private void SetCurrent(int page)
        {
            if (page == _currentPage) return;
            _currentPage = page;
            PageChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnScrolled()
        {
            base.OnScrolled();
            if (_document is null) return;
            var probe = ScrollY + ViewPort.Height / 3;
            var top = Pad;
            for (var i = 0; i < _document.Pages.Count; i++)
            {
                var height = (int)Math.Ceiling(_document.Pages[i].Height * Scale);
                if (probe < top + height + Gap / 2 || i == _document.Pages.Count - 1) { SetCurrent(i + 1); return; }
                top += height + Gap;
            }
        }

        // ---- search ----

        public int Search(string text)
        {
            _searchText = text ?? string.Empty;
            _hits.Clear();
            _currentHit = -1;
            if (_document is not null && _searchText.Length > 0)
            {
                for (var p = 0; p < _document.Pages.Count; p++)
                {
                    var lines = _document.Pages[p].TextElements;
                    for (var l = 0; l < lines.Count; l++)
                    {
                        var index = 0;
                        while ((index = lines[l].IndexOf(_searchText, index, StringComparison.CurrentCultureIgnoreCase)) >= 0)
                        {
                            _hits.Add((p, l, index, _searchText.Length));
                            index += Math.Max(1, _searchText.Length);
                        }
                    }
                }
            }

            if (_hits.Count > 0) StepMatch(1);
            Invalidate();
            return _hits.Count;
        }

        public void StepMatch(int direction)
        {
            if (_hits.Count == 0) return;
            _currentHit = (_currentHit + direction + _hits.Count) % _hits.Count;
            var hit = _hits[_currentHit];
            var y = PageTop(hit.Page) + (int)((54 + hit.Line * 14) * Scale);
            ScrollTo(ScrollX, Math.Max(0, y - ViewPort.Height / 3));
            Invalidate();
        }

        // ---- input ----

        protected override bool IsInputKey(Keys keyData) =>
            (keyData & Keys.KeyCode) is Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End or Keys.Up or Keys.Down or Keys.Left or Keys.Right || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.PageDown: _owner.NextPage(); break;
                case Keys.PageUp: _owner.PreviousPage(); break;
                case Keys.Home when e.Control: GoToPage(1); break;
                case Keys.End when e.Control: GoToPage(int.MaxValue); break;
                case Keys.Down: ScrollTo(ScrollX, ScrollY + LineHeight); break;
                case Keys.Up: ScrollTo(ScrollX, Math.Max(0, ScrollY - LineHeight)); break;
                case Keys.Right: ScrollTo(ScrollX + S(40), ScrollY); break;
                case Keys.Left: ScrollTo(Math.Max(0, ScrollX - S(40)), ScrollY); break;
                case Keys.Add or Keys.Oemplus when e.Control: _owner.ZoomIn(); break;
                case Keys.Subtract or Keys.OemMinus when e.Control: _owner.ZoomOut(); break;
                case Keys.D0 or Keys.NumPad0 when e.Control: SetZoom(1.0, PdfFitMode.None); break;
                case Keys.F when e.Control: _owner._searchBox.Focus(); break;
                case Keys.F3: StepMatch(e.Shift ? -1 : 1); break;
                default: return;
            }

            e.Handled = true;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) == Keys.Control)
            {
                SetZoom(_zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1), PdfFitMode.None);
                return;
            }

            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
        }

        // ---- painting ----

        private Font TextFont()
        {
            var size = Math.Max(1f, 11f * Scale);
            if (_font is not null && Math.Abs(_fontSize - size) < 0.01f) return _font;
            _font?.Dispose();
            _fontSize = size;
            return _font = new Font("Arial", size, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Chrome.Prepare(g);
            g.Clear(Colors.HighContrast ? Colors.Surface : Chrome.Blend(Colors.Header, Colors.Border, 0.35));
            var view = ViewPort;
            using (var frame = new Pen(Colors.Border)) g.DrawRectangle(frame, 0, 0, Width - 1, Height - 1);
            if (_document is null || _document.Pages.Count == 0)
            {
                Chrome.DrawText(g, "Open a PDF file to view it.", Font, view, Colors.Muted, ContentAlignment.MiddleCenter);
                return;
            }

            var state = g.Save();
            g.SetClip(view);
            var content = ContentSize;
            var offsetX = content.Width < view.Width ? (view.Width - content.Width) / 2 : -ScrollX;
            g.TranslateTransform(view.X + offsetX, view.Y - ScrollY);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var font = TextFont();
            using var format = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };
            var scale = Scale;
            var y = Pad;
            for (var p = 0; p < _document.Pages.Count; p++)
            {
                var page = _document.Pages[p];
                var rect = new Rectangle(Pad, y, (int)Math.Ceiling(page.Width * scale), (int)Math.Ceiling(page.Height * scale));
                y += rect.Height + Gap;
                var screen = new RectangleF(rect.X + offsetX + view.X, rect.Y - ScrollY + view.Y, rect.Width, rect.Height);
                if (!screen.IntersectsWith(view)) continue;

                using (var shadow = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillRectangle(shadow, rect.X + S(2), rect.Y + S(3), rect.Width, rect.Height);
                g.FillRectangle(Brushes.White, rect);
                using (var edge = new Pen(Color.FromArgb(90, 128, 128, 128))) g.DrawRectangle(edge, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);

                for (var l = 0; l < page.TextElements.Count; l++)
                {
                    var text = page.TextElements[l];
                    if (text.Length == 0) continue;
                    var ty = rect.Y + (54 + l * 14) * scale - 11 * scale * 0.2f;
                    var tx = rect.X + 54 * scale;
                    PaintHits(g, p, l, text, font, format, tx, ty, scale);
                    g.DrawString(text, font, Brushes.Black, tx, ty, format);
                }

                var label = $"{p + 1} / {_document.Pages.Count}";
                using var small = new Font("Arial", Math.Max(1f, 8f * scale), FontStyle.Regular, GraphicsUnit.Pixel);
                g.DrawString(label, small, Brushes.Gray, rect.Right - 54 * scale - g.MeasureString(label, small).Width, rect.Bottom - 40 * scale, format);
            }

            g.Restore(state);
        }

        private void PaintHits(Graphics g, int page, int line, string text, Font font, StringFormat format, float x, float y, float scale)
        {
            if (_hits.Count == 0) return;
            for (var i = 0; i < _hits.Count; i++)
            {
                var hit = _hits[i];
                if (hit.Page != page || hit.Line != line) continue;
                var before = hit.Start == 0 ? 0f : g.MeasureString(text.Substring(0, hit.Start), font, PointF.Empty, format).Width;
                var width = g.MeasureString(text.Substring(hit.Start, hit.Length), font, PointF.Empty, format).Width;
                using var brush = new SolidBrush(i == _currentHit ? Color.FromArgb(200, 255, 150, 40) : Color.FromArgb(150, 255, 235, 59));
                g.FillRectangle(brush, x + before, y - 1, Math.Max(2f, width), 12.5f * scale);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _font?.Dispose();
            base.Dispose(disposing);
        }
    }
}
