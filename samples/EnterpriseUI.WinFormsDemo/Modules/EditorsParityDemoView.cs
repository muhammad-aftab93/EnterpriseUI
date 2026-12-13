using EnterpriseUI.Editors;
using EnterpriseUI.WinForms;
using EnterpriseUI.WinFormsDemo.Infrastructure;

namespace EnterpriseUI.WinFormsDemo.Modules;

/// <summary>Demonstrates the masked, numeric, duration, color, calculator, auto-complete, checked, multi-column, calendar, wizard and validation controls.</summary>
public sealed class EditorsParityDemoView : UserControl
{
    private readonly BaseDemoView _baseView = new();
    private readonly TabControl _pages = new() { Dock = DockStyle.Fill };

    public sealed record Country(string Code, string Name, string Capital, double Population);

    public EditorsParityDemoView(DemoItem metadata)
    {
        Dock = DockStyle.Fill;
        Font = new Font("Segoe UI", 10f);
        _baseView.Dock = DockStyle.Fill;
        _baseView.BindDemoMetadata(metadata);
        Controls.Add(_baseView);

        _baseView.DemoContainer.Controls.Add(_pages);
        BuildInputPage(AddTab("Masked and numeric"));
        BuildPickersPage(AddTab("Pickers"));
        BuildListsPage(AddTab("Lists and suggestions"));
        BuildCalendarPage(AddTab("Calendar"));
        BuildWizardPage(AddTab("Wizard"));
        BuildValidationPage(AddTab("Validation"));
    }

    private static Label Caption(string text, int x, int y) => new() { Text = text, AutoSize = true, Location = new Point(x, y) };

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
            await Task.Delay(120);
            Application.DoEvents();
            using var image = new Bitmap(_baseView.DemoContainer.Width, _baseView.DemoContainer.Height);
            _baseView.DemoContainer.DrawToBitmap(image, _baseView.DemoContainer.ClientRectangle);
            image.Save(Path.Combine(directory, $"{prefix}-{i}-{_pages.TabPages[i].Text.Replace(' ', '-')}.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    private static void Place(Control page, Control control, int x, int y, int width, string? caption = null)
    {
        if (caption is not null) page.Controls.Add(Caption(caption, x, y));
        control.Location = new Point(x, y + (caption is null ? 0 : 22));
        control.Width = width;
        page.Controls.Add(control);
    }

    private static void BuildInputPage(Control page)
    {
        var phone = new EnterpriseMaskedEditBoxControl { Mask = "(000) 000-0000" };
        var plate = new EnterpriseMaskedEditBoxControl { Mask = ">LLL-0000", PromptChar = '_' };
        var price = new EnterpriseSpinEditorControl { Minimum = 0, Maximum = 10000, DecimalPlaces = 2, Increment = 0.25m, Prefix = "$", ThousandsSeparator = true, Value = 1250.5m };
        var percent = new EnterpriseSpinEditorControl { Minimum = 0, Maximum = 100, Suffix = " %", Increment = 5, Value = 35 };
        var status = new Label { AutoSize = true, Location = new Point(20, 250), Text = "Type into the masks; use the arrow keys, buttons or mouse wheel on the numeric editors." };
        phone.ValueChanged += (_, _) => status.Text = $"Phone: {phone.Value} (complete: {phone.MaskCompleted})";
        price.ValueChanged += (_, _) => status.Text = $"Price: {price.Value:C2}";
        Place(page, phone, 20, 20, 260, "Phone (mask 000-000-0000)");
        Place(page, plate, 20, 90, 260, "License plate (mask LLL-0000)");
        Place(page, price, 320, 20, 220, "Price (decimal, step 0.25)");
        Place(page, percent, 320, 90, 220, "Percent (step 5)");
        page.Controls.Add(status);
    }

    private static void BuildPickersPage(Control page)
    {
        var duration = new EnterpriseTimeSpanPickerControl { Value = new TimeSpan(1, 2, 30, 0), Step = TimeSpan.FromMinutes(15) };
        var color = new EnterpriseColorBoxControl { Value = Color.FromArgb(0, 120, 212) };
        var calculator = new EnterpriseCalculatorDropDownControl { Value = 12 };
        var echo = new Label { AutoSize = true, Location = new Point(20, 250), Text = "Pick a duration, a color or evaluate an expression such as 12*(3+4)." };
        duration.ValueChanged += (_, _) => echo.Text = "Duration: " + EnterpriseTimeSpanPickerControl.Format(duration.Value);
        color.ValueChanged += (_, _) => echo.Text = "Color: " + (color.Value.IsEmpty ? "none" : EnterpriseColorBoxControl.ToHex(color.Value));
        calculator.ValueChanged += (_, _) => echo.Text = "Result: " + calculator.Value.ToString(System.Globalization.CultureInfo.CurrentCulture);
        Place(page, duration, 20, 20, 260, "Duration (days, hours, minutes, seconds)");
        Place(page, color, 20, 90, 260, "Color box (palette, recent, more colors)");
        Place(page, calculator, 20, 160, 260, "Calculator drop-down (type an expression)");
        page.Controls.Add(echo);
    }

    private static void BuildListsPage(Control page)
    {
        var countries = new[]
        {
            new Country("DE", "Germany", "Berlin", 83.2), new Country("FR", "France", "Paris", 67.8), new Country("IT", "Italy", "Rome", 59.0),
            new Country("ES", "Spain", "Madrid", 47.4), new Country("PL", "Poland", "Warsaw", 37.7), new Country("NL", "Netherlands", "Amsterdam", 17.5),
            new Country("SE", "Sweden", "Stockholm", 10.5), new Country("PT", "Portugal", "Lisbon", 10.3), new Country("AT", "Austria", "Vienna", 9.0)
        };

        var tags = new EnterpriseAutoCompleteBoxControl { TokenizedMode = true, PlaceholderText = "Add recipients..." };
        foreach (var name in new[] { "alice@contoso.com", "bob@contoso.com", "carol@fabrikam.com", "dave@fabrikam.com", "erin@northwind.com" }) tags.Suggestions.Add(name);
        tags.AddToken("alice@contoso.com");

        var city = new EnterpriseAutoCompleteBoxControl { PlaceholderText = "Start typing a country..." };
        foreach (var country in countries) city.Suggestions.Add(country.Name);

        var checkedList = new EnterpriseCheckedDropDownListControl { DisplayMember = nameof(Country.Name), PlaceholderText = "Select countries..." };
        checkedList.SetItems(countries.Cast<object>());
        checkedList.SetItemChecked(countries[0], true);
        checkedList.SetItemChecked(countries[1], true);

        var multi = new EnterpriseMultiColumnComboBoxControl { DataSource = countries, DisplayMember = nameof(Country.Name), PlaceholderText = "Pick a country..." };
        multi.AddColumn(nameof(Country.Code), "Code", 60);
        multi.AddColumn(nameof(Country.Name), "Country", 150);
        multi.AddColumn(nameof(Country.Capital), "Capital", 130);
        multi.AddColumn(nameof(Country.Population), "Population (M)", 110);

        var echo = new Label { AutoSize = true, Location = new Point(20, 300), Text = "Tokens, suggestions, check boxes and multi-column rows." };
        tags.TokensChanged += (_, _) => echo.Text = "Recipients: " + string.Join("; ", tags.Tokens);
        checkedList.CheckedItemsChanged += (_, _) => echo.Text = $"{checkedList.CheckedItems.Count} countries checked";
        multi.SelectionChanged += (_, _) => echo.Text = "Selected: " + (multi.SelectedItem as Country)?.Capital;
        Place(page, tags, 20, 20, 440, "Auto-complete box, tokenized (type, press Enter or ;)");
        Place(page, city, 20, 100, 300, "Auto-complete box, single value");
        Place(page, checkedList, 20, 170, 300, "Checked drop-down list");
        Place(page, multi, 20, 240, 300, "Multi-column combo box (type to filter)");
        page.Controls.Add(echo);
    }

    private static void BuildCalendarPage(Control page)
    {
        var calendar = new EnterpriseCalendarControl { Location = new Point(20, 20), ShowWeekNumbers = true };
        calendar.SelectedDate = DateTime.Today;
        var echo = new Label { AutoSize = true, Location = new Point(calendar.Right + 30, 30), Text = "Select a date." };
        calendar.SelectionChanged += (_, _) => echo.Text = "Selected: " + calendar.SelectedDate?.ToString("D", System.Globalization.CultureInfo.CurrentCulture);
        page.Controls.Add(calendar);
        page.Controls.Add(echo);
    }

    private static void BuildWizardPage(Control page)
    {
        var wizard = new EnterpriseWizardViewControl { Dock = DockStyle.Fill };
        var welcome = wizard.AddPage("Welcome", "This wizard collects the details of a new customer.", WizardPageType.Welcome);
        var account = wizard.AddPage("Account", "Enter the customer name.");
        var name = new EnterpriseTextBoxControl { Location = new Point(24, 28), Width = 320 };
        account.Controls.Add(Caption("Customer name", 24, 6));
        account.Controls.Add(name);
        account.ValidateStep = () =>
        {
            if (name.Text.Trim().Length > 0) return true;
            name.HasValidationError = true;
            return false;
        };
        name.TextChanged += (_, _) => name.HasValidationError = false;
        var plan = wizard.AddPage("Plan", "Choose a plan.");
        var choice = new EnterpriseDropDownControl { Location = new Point(24, 28), Width = 240 };
        choice.SetItems(new[] { "Starter", "Professional", "Enterprise" });
        choice.SelectedIndex = 1;
        plan.Controls.Add(Caption("Plan", 24, 6));
        plan.Controls.Add(choice);
        var done = wizard.AddPage("Completed", "The customer was created.", WizardPageType.Completion);
        _ = welcome;
        _ = done;
        wizard.Finished += (_, _) => EnterpriseMessageBox.ShowMessage($"Customer '{name.Text}' on the {choice.SelectedItem} plan was created.", "Wizard");
        page.Controls.Add(wizard);
    }

    private static void BuildValidationPage(Control page)
    {
        var provider = new EnterpriseValidationProvider();
        var email = new EnterpriseTextBoxControl { Location = new Point(20, 42), Width = 300 };
        var age = new EnterpriseSpinEditorControl { Location = new Point(20, 112), Width = 140, Minimum = 0, Maximum = 150, Value = 17 };
        var terms = new EnterpriseCheckControl { Text = "I accept the terms", Location = new Point(20, 160), Width = 220 };
        var button = new EnterpriseButtonControl { Text = "Validate", Location = new Point(20, 208), Width = 120, Height = 34 };
        var result = new Label { AutoSize = true, Location = new Point(160, 216), Text = "Press Validate." };
        provider.Required(email, "E-mail is required.");
        provider.Pattern(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$", "Enter a valid e-mail address.");
        provider.Range(age, 18, 120, "You must be at least 18 years old.");
        provider.MustBeChecked(terms, "Accept the terms to continue.");
        button.Click += (_, _) => result.Text = provider.ValidateAll() ? "All fields are valid." : $"{provider.Errors.Count} field(s) need attention.";
        page.Controls.Add(Caption("E-mail (required, pattern)", 20, 20));
        page.Controls.Add(email);
        page.Controls.Add(Caption("Age (18 to 120)", 20, 90));
        page.Controls.Add(age);
        page.Controls.Add(terms);
        page.Controls.Add(button);
        page.Controls.Add(result);
        page.Disposed += (_, _) => provider.Dispose();
    }
}
