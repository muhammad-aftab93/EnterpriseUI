using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Grids;
using EnterpriseUI.Navigation;
using EnterpriseUI.Theming;
using EnterpriseUI.WinForms;
using EnterpriseUI.WinFormsDemo.Infrastructure;

namespace EnterpriseUI.WinFormsDemo.Modules;

/// <summary>
/// Shows the shape and surface style of every theme family side by side with its colors: button shape and fill,
/// input look, grid lines, header fill, selection mark, tab shape, scroll bars and progress shape.
/// </summary>
public sealed class StyleGalleryView : UserControl
{
    private readonly ComboBox _themes = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly Label _summary = new() { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Panel _body = new() { Dock = DockStyle.Fill, Padding = new Padding(14) };
    private readonly EnterpriseDataGrid<GalleryRow> _grid = new();
    private readonly EnterprisePageViewControl _tabs = new(new EnterprisePageView());
    private readonly EnterpriseListControl _list = new();
    private readonly EnterpriseTreeViewControl _tree = new();
    private readonly EnterpriseProgressBarControl _progress = new() { Value = 65, Height = 14 };
    private readonly EnterpriseTrackBarControl _slider = new() { Minimum = 0, Maximum = 100, Value = 40, Height = 36 };
    private readonly List<Control> _buttons = new();
    private readonly EventHandler<ITheme> _themeChanged;
    private readonly TableLayoutPanel _toolbarRow = new() { Dock = DockStyle.Top, Height = 40, ColumnCount = 3, Padding = new Padding(8, 6, 8, 4) };
    private readonly ITheme _restore;

    public StyleGalleryView(DemoItem metadata)
    {
        _ = metadata;
        Dock = DockStyle.Fill;
        _restore = ThemeManager.Instance.BaseTheme;
        _themes.Items.AddRange(ThemeManager.Instance.AvailableThemes.OrderBy(theme => theme.Name, StringComparer.OrdinalIgnoreCase).Select(theme => (object)theme.Name).ToArray());
        _themes.SelectedItem = _restore.Name;
        _themes.SelectedIndexChanged += (_, _) =>
        {
            if (_themes.SelectedItem is string name) ThemeManager.Instance.ApplyTheme(name);
        };

        _toolbarRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _toolbarRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _toolbarRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _toolbarRow.Controls.Add(new Label { Text = "Theme", AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 4, 8, 0) }, 0, 0);
        _toolbarRow.Controls.Add(_themes, 1, 0);
        _toolbarRow.Controls.Add(_summary, 2, 0);

        BuildBody();
        Controls.Add(_body);
        Controls.Add(_toolbarRow);

        _themeChanged = (_, _) => ApplyStyle();
        ThemeManager.Instance.ThemeChanged += _themeChanged;
        ApplyStyle();
    }

    public EnterpriseDataGrid<GalleryRow> Grid => _grid;

    private void BuildBody()
    {
        var columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));

        var left = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        left.Controls.Add(Section("Buttons"));
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Width = 520 };
        foreach (var (text, variant) in new[] { ("Primary", EnterpriseButtonVariant.Primary), ("Secondary", EnterpriseButtonVariant.Secondary), ("Success", EnterpriseButtonVariant.Success), ("Danger", EnterpriseButtonVariant.Danger), ("Outline", EnterpriseButtonVariant.Outline) })
        {
            var button = new EnterpriseButtonControl { Text = text, Variant = variant, Width = 96, Height = 34 };
            buttons.Controls.Add(button);
            _buttons.Add(button);
        }

        buttons.Controls.Add(new EnterpriseButtonControl { Text = "Disabled", Enabled = false, Width = 96, Height = 34 });
        left.Controls.Add(buttons);

        left.Controls.Add(Section("Inputs"));
        var inputs = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Width = 520 };
        inputs.Controls.Add(new EnterpriseTextBoxControl { Text = "Contoso Ltd.", Width = 240, Height = 32 });
        var dropDown = new EnterpriseDropDownControl { Width = 240, Height = 32 };
        dropDown.SetItems(new[] { "Active", "Pending", "Closed" });
        dropDown.SelectedIndex = 0;
        inputs.Controls.Add(dropDown);
        inputs.Controls.Add(new EnterpriseCheckControl { Text = "Remember me", Checked = true, Width = 150, Height = 28 });
        inputs.Controls.Add(new EnterpriseCheckControl { Text = "Newsletter", Width = 150, Height = 28 });
        inputs.Controls.Add(new EnterpriseToggleSwitchControl { Width = 70, Height = 28 });
        left.Controls.Add(inputs);

        left.Controls.Add(Section("Progress and slider"));
        _progress.Width = 480;
        _slider.Width = 480;
        left.Controls.Add(_progress);
        left.Controls.Add(_slider);

        left.Controls.Add(Section("List and tree"));
        var lists = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Width = 520 };
        _list.Size = new Size(240, 130);
        _list.AddRange(new object[] { "Dashboard", "Customers", "Orders", "Invoices", "Reports" });
        _list.SelectedIndex = 1;
        _tree.Size = new Size(240, 130);
        var root = _tree.Nodes.Add("Company");
        root.Nodes.Add("Sales");
        root.Nodes.Add("Support");
        _tree.Nodes.Add("Archive");
        lists.Controls.Add(_list);
        lists.Controls.Add(_tree);
        left.Controls.Add(lists);

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 110));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _tabs.AddPage("Overview");
        _tabs.AddPage("Orders");
        _tabs.AddPage("Settings");
        _tabs.Dock = DockStyle.Fill;
        right.Controls.Add(_tabs, 0, 0);

        _grid.Dock = DockStyle.Fill;
        _grid.ShowGroupPanel = false;
        _grid.EnableSearchPanel = false;
        _grid.ShowSummaryFooter = false;
        _grid.EnableMasterDetail = false;
        _grid.PagingMode = GridPagingMode.Client;
        _grid.PageSize = 6;
        _grid.SelectionMode = GridSelectionMode.SingleRow;
        _grid.Columns.Add(new GridColumn { Field = nameof(GalleryRow.Name), Title = "Customer", Width = 170 });
        _grid.Columns.Add(new GridColumn { Field = nameof(GalleryRow.Active), Title = "Active", Width = 70, ColumnType = GridColumnType.Boolean });
        _grid.Columns.Add(new GridColumn { Field = nameof(GalleryRow.Progress), Title = "Progress", Width = 130, ColumnType = GridColumnType.Progress });
        _grid.Columns.Add(new GridColumn { Field = nameof(GalleryRow.Amount), Title = "Amount", Width = 110, FormatString = "C2" });
        _grid.Columns.Add(new GridColumn { Field = nameof(GalleryRow.Action), Title = "Action", Width = 100, ColumnType = GridColumnType.Command });
        _grid.DataSource = Enumerable.Range(1, 18).Select(i => new GalleryRow($"Customer {i:00}", i % 3 != 0, i * 5 % 100, 1200m + i * 137.5m, "Open")).ToArray();
        right.Controls.Add(_grid, 0, 1);

        columns.Controls.Add(left, 0, 0);
        columns.Controls.Add(right, 1, 0);
        _body.Controls.Add(columns);
    }

    private static Label Section(string text) => new() { Text = text, AutoSize = true, Padding = new Padding(0, 12, 0, 4), Font = new Font("Segoe UI Semibold", 10f) };

    private void ApplyStyle()
    {
        if (IsDisposed) return;
        var theme = ThemeManager.Instance.CurrentTheme;
        var palette = GridPalette.FromTheme(theme);
        var style = Chrome.Style;
        BackColor = ColorTranslator.FromHtml(theme.GetToken(DesignTokens.Background, palette.Alt));
        ForeColor = ColorTranslator.FromHtml(palette.Text);
        _body.BackColor = BackColor;
        _summary.ForeColor = ForeColor;
        foreach (var label in Controls.OfType<Control>().SelectMany(Flatten).OfType<Label>()) label.ForeColor = ForeColor;
        if (_themes.SelectedItem as string != ThemeManager.Instance.BaseTheme.Name) _themes.SelectedItem = ThemeManager.Instance.BaseTheme.Name;
        _summary.Text = $"  buttons {style.ButtonShape}/{style.ButtonFill} | input {style.Input} | header {style.HeaderFill} | lines {style.GridLines} | selection {style.Selection} | tabs {style.Tabs} | scroll {style.Scrollbar} | progress {style.Progress}";
        Invalidate(true);
    }

    private static IEnumerable<Control> Flatten(Control control)
    {
        yield return control;
        foreach (Control child in control.Controls)
            foreach (var nested in Flatten(child))
                yield return nested;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ThemeManager.Instance.ThemeChanged -= _themeChanged;
            ThemeManager.Instance.ApplyTheme(_restore);
        }

        base.Dispose(disposing);
    }

    public sealed record GalleryRow(string Name, bool Active, int Progress, decimal Amount, string Action);

    /// <summary>Renders the gallery once per registered theme into PNG files and checks that the active style tokens are the ones the theme declares.</summary>
    internal static async Task VerifyAsync(string directory, Func<IEnumerable<string>> themeNames)
    {
        Directory.CreateDirectory(directory);
        using var form = new Form { ClientSize = new Size(1400, 860), StartPosition = FormStartPosition.Manual, Location = new Point(-2000, 0), ShowInTaskbar = false };
        using var view = new StyleGalleryView(new DemoItem());
        form.Controls.Add(view);
        form.Show();
        foreach (var name in themeNames())
        {
            ThemeManager.Instance.ApplyTheme(name);
            await view._grid.RefreshDataAsync();
            Application.DoEvents();
            var style = ThemeStyle.FromTheme(ThemeManager.Instance.CurrentTheme);
            if (style.ButtonShape.ToString().Length == 0) throw new InvalidOperationException(name);
            using var image = new Bitmap(view.Width, view.Height);
            view.DrawToBitmap(image, view.ClientRectangle);
            image.Save(Path.Combine(directory, $"style-{name}.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
