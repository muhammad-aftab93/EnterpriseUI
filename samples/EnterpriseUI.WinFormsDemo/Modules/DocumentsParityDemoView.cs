using System.Text;
using EnterpriseUI.Office;
using EnterpriseUI.Pdf;
using EnterpriseUI.RichText;
using EnterpriseUI.WinForms;
using EnterpriseUI.WinFormsDemo.Infrastructure;

namespace EnterpriseUI.WinFormsDemo.Modules;

/// <summary>Demonstrates the PDF viewer, rich text editor, spreadsheet, image editor and web cam controls.</summary>
public sealed class DocumentsParityDemoView : UserControl
{
    private readonly BaseDemoView _baseView = new();
    private readonly TabControl _pages = new() { Dock = DockStyle.Fill };

    public DocumentsParityDemoView(DemoItem metadata)
    {
        Dock = DockStyle.Fill;
        Font = new Font("Segoe UI", 10f);
        _baseView.Dock = DockStyle.Fill;
        _baseView.BindDemoMetadata(metadata);
        Controls.Add(_baseView);

        _baseView.DemoContainer.Controls.Add(_pages);
        BuildPdf(AddTab("PDF viewer"));
        BuildRichText(AddTab("Rich text"));
        BuildSpreadsheet(AddTab("Spreadsheet"));
        BuildImage(AddTab("Image editor"));
        BuildWebCam(AddTab("Web cam"));
    }

    private Control AddTab(string title)
    {
        var tab = new TabPage(title) { BackColor = SystemColors.Window };
        _pages.TabPages.Add(tab);
        return tab;
    }
    /// <summary>Selects every page in turn and saves a screenshot of the demo area.</summary>
    internal async Task CapturePagesAsync(string directory, string prefix)
    {
        Directory.CreateDirectory(directory);
        for (var i = 0; i < _pages.TabCount; i++)
        {
            _pages.SelectedIndex = i;
            _baseView.DemoContainer.PerformLayout();
            await Task.Delay(300);
            Application.DoEvents();
            using var image = new Bitmap(_baseView.DemoContainer.Width, _baseView.DemoContainer.Height);
            _baseView.DemoContainer.DrawToBitmap(image, _baseView.DemoContainer.ClientRectangle);
            image.Save(Path.Combine(directory, $"{prefix}-{i}-{_pages.TabPages[i].Text.Replace(' ', '-')}.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    private static void BuildPdf(Control page)
    {
        var viewer = new EnterprisePdfViewerControl { Dock = DockStyle.Fill };
        var text = new StringBuilder();
        for (var i = 1; i <= 140; i++) text.AppendLine($"Line {i}: EnterpriseUI renders the text content of a PDF as pages. Use the toolbar to page, zoom, fit and search this text.");
        viewer.LoadText("Sample document", text.ToString());
        viewer.FitMode = PdfFitMode.FitWidth;
        page.Controls.Add(viewer);
    }

    private static void BuildRichText(Control page)
    {
        var editor = new EnterpriseRichTextEditorControl { Dock = DockStyle.Fill };
        var document = new RichTextDocument();
        var heading = new ParagraphBlock { Alignment = "left" };
        heading.Runs.Add(new TextRun { Text = "Quarterly report", Bold = true, FontSize = 24 });
        document.Paragraphs.Add(heading);
        var body = new ParagraphBlock();
        body.Runs.Add(new TextRun { Text = "Revenue grew ", FontSize = 14 });
        body.Runs.Add(new TextRun { Text = "18.4%", Bold = true, Color = "#107C10", FontSize = 14 });
        body.Runs.Add(new TextRun { Text = " compared with the previous quarter. Press F7 to check the spelling of this text, which contains a mispeled word.", FontSize = 14 });
        document.Paragraphs.Add(body);
        editor.LoadDocument(document);
        page.Controls.Add(editor);
    }

    private static void BuildSpreadsheet(Control page)
    {
        var sheet = new EnterpriseSpreadsheetViewControl { Dock = DockStyle.Fill };
        sheet.SetCellText("A1", "Product");
        sheet.SetCellText("B1", "Units");
        sheet.SetCellText("C1", "Price");
        sheet.SetCellText("D1", "Total");
        var products = new (string Name, int Units, double Price)[] { ("Chairs", 120, 49.9), ("Tables", 35, 219), ("Lamps", 210, 18.5), ("Desks", 18, 340) };
        for (var i = 0; i < products.Length; i++)
        {
            var row = i + 2;
            sheet.SetCellText($"A{row}", products[i].Name);
            sheet.SetCellText($"B{row}", products[i].Units.ToString(System.Globalization.CultureInfo.InvariantCulture));
            sheet.SetCellText($"C{row}", products[i].Price.ToString(System.Globalization.CultureInfo.InvariantCulture));
            sheet.SetCellText($"D{row}", $"=B{row}*C{row}");
        }

        sheet.SetCellText("A7", "Grand total");
        sheet.SetCellText("D7", "=SUM(D2:D5)");
        sheet.SetCellText("A8", "Average price");
        sheet.SetCellText("D8", "=AVERAGE(C2:C5)");
        sheet.SetCellText("A9", "Best seller");
        sheet.SetCellText("D9", "=IF(D7>20000,\"Above target\",\"Below target\")");
        sheet.SetFormat("C2:D9", "N2");
        page.Controls.Add(sheet);
    }

    private static void BuildImage(Control page)
    {
        var editor = new EnterpriseImageEditorControl { Dock = DockStyle.Fill };
        using var bitmap = new Bitmap(640, 400);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var back = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 640, 400), Color.FromArgb(0, 120, 212), Color.FromArgb(135, 100, 184), 35f);
            g.FillRectangle(back, 0, 0, 640, 400);
            using var sun = new SolidBrush(Color.FromArgb(255, 200, 60));
            g.FillEllipse(sun, 420, 50, 120, 120);
            using var hill = new SolidBrush(Color.FromArgb(40, 120, 70));
            g.FillEllipse(hill, -120, 260, 520, 320);
            g.FillEllipse(hill, 240, 300, 520, 300);
            using var font = new Font("Segoe UI", 26f, FontStyle.Bold);
            g.DrawString("EnterpriseUI", font, Brushes.White, 30, 24);
        }

        editor.Image = bitmap;
        page.Controls.Add(editor);
    }

    private static void BuildWebCam(Control page)
    {
        var cam = new EnterpriseWebCamControl { Dock = DockStyle.Fill };
        page.Controls.Add(cam);
        page.Disposed += (_, _) => cam.Stop();
    }
}
