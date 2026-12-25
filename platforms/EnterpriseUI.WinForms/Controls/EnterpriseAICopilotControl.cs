using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.AI;
using EnterpriseUI.Data;
using EnterpriseUI.Theming;
using EnterpriseUI.WinForms;

namespace EnterpriseUI.WinForms;

public class EnterpriseAICopilotControl : UserControl, IThemeableControl
{
    private readonly EnterpriseAIAssistant _assistant = new();
    private readonly RichTextBox _chatHistory=new RichTextBox();
    private readonly TextBox _inputBox=new TextBox();
    private readonly Button _btnSend=new Button();
    private readonly Button _btnQueryGen=new Button();
    private readonly Button _btnSummarize=new Button();
    private readonly Label _statusLabel=new Label();
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private readonly OfflineProvider _offline = new();
    private readonly List<Font> _fonts = new();
    private readonly Font _bold, _regular;
    private CancellationTokenSource? _cts;
    private Panel? _bottom;

    private const string OfflineStatus = "Provider: Offline Mock AI Engine (Zero network latency, 100% deterministic)";

    public string? ThemeOverride { get; set; }

    /// <summary>Messages of the conversation shown in the control.</summary>
    public List<AIChatMessage> History => _assistant.History;

    /// <summary>Custom completion service; null uses the built-in offline mock.</summary>
    public IAIServiceProvider? ServiceProvider
    {
        get => ReferenceEquals(_assistant.ServiceProvider, _offline) ? null : _assistant.ServiceProvider;
        set
        {
            _assistant.ServiceProvider = value ?? _offline;
            if (!_assistant.IsGenerating) _statusLabel.Text = ReadyStatus;
        }
    }

    public string CurrentPrompt
    {
        get => _assistant.CurrentPrompt;
        set => _assistant.CurrentPrompt = value;
    }

    public bool IsGenerating => _assistant.IsGenerating;

    public EnterpriseAICopilotControl()
    {
        Dock = DockStyle.Fill;
        _bold = NewFont(9.5f, FontStyle.Bold);
        _regular = NewFont(9.5f);
        Font = _regular;
        _assistant.ServiceProvider = _offline;

        var topPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 44,
            Padding = new Padding(8)
        };

        var lblHeader = new Label
        {
            Text = "EnterpriseUI AI Copilot & Natural Language Query Assistant",
            Font = NewFont(10.5f, FontStyle.Bold),
            AutoSize = false,
            AutoEllipsis = true,
            UseMnemonic = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        topPanel.Controls.Add(lblHeader);

        _chatHistory.            Dock = DockStyle.Fill;

        _chatHistory.            ReadOnly = true;

        _chatHistory.            BackColor = Color.White;

        _chatHistory.            BorderStyle = BorderStyle.FixedSingle;

        _chatHistory.            Font = _regular
;

        var bottomContainer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 110,
            Padding = new Padding(8)
        };

        _inputBox.            Location = new Point(8, 8);

        _inputBox.            Width = 460;

        _inputBox.            Font = NewFont(10f);

        _inputBox.            PlaceholderText = "Ask AI to query data, filter grid records, generate charts, or summarize..."
;
        _inputBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.SuppressKeyPress = true;
                _ = SendPromptAsync(_inputBox.Text);
            }
            else if (e.KeyCode == Keys.Escape && _assistant.IsGenerating)
            {
                e.SuppressKeyPress = true;
                CancelPrompt();
            }
        };

        _btnSend.            Text = "Send Prompt";

        _btnSend.            Location = new Point(480, 6);

        _btnSend.            Size = new Size(110, 30);

        _btnSend.            FlatStyle = FlatStyle.Flat
;
        _btnSend.Click += (_, _) =>
        {
            if (_assistant.IsGenerating) CancelPrompt();
            else _ = SendPromptAsync(_inputBox.Text);
        };

        _btnQueryGen.            Text = "Filter High-Risk Orders";

        _btnQueryGen.            Location = new Point(8, 44);

        _btnQueryGen.            Size = new Size(160, 28);

        _btnQueryGen.            FlatStyle = FlatStyle.Flat
;
        _btnQueryGen.Click += (_, _) => _ = SendPromptAsync("Show me pending orders above $2,500 with high shipment priority");

        _btnSummarize.            Text = "Generate BI Summary";

        _btnSummarize.            Location = new Point(176, 44);

        _btnSummarize.            Size = new Size(160, 28);

        _btnSummarize.            FlatStyle = FlatStyle.Flat
;
        _btnSummarize.Click += (_, _) => _ = SendPromptAsync("Summarize quarterly revenue variance across top three regions");

        _statusLabel.            Text = OfflineStatus;

        _statusLabel.            Location = new Point(8, 80);

        _statusLabel.            AutoSize = false;

        _statusLabel.            AutoEllipsis = true;

        _statusLabel.            Height = 20;

        _statusLabel.            ForeColor = Color.Gray
;

        bottomContainer.Controls.AddRange(new Control[]
        {
            _inputBox,
            _btnSend,
            _btnQueryGen,
            _btnSummarize,
            _statusLabel
        });

        Controls.Add(_chatHistory);
        Controls.Add(bottomContainer);
        Controls.Add(topPanel);

        // Initial Greeting
        AppendMessage("Enterprise Copilot", "Welcome to the EnterpriseUI Copilot Demonstration. You can interact with simulated intelligent completions, query parsing, and automated BI summarization offline without external API keys.", Color.FromArgb(0, 120, 215));

        ThemeManager.Instance.ThemeChanged += OnThemeManagerChanged;
        bottomContainer.Resize += (_, _) => LayoutBottom(bottomContainer);
        _bottom = bottomContainer;
        LayoutBottom(bottomContainer);
    }

    private void OnThemeManagerChanged(object? sender, ITheme newTheme) => OnThemeChanged(newTheme);

    private Font NewFont(float size, FontStyle style = FontStyle.Regular)
    {
        var font = new Font("Segoe UI", size, style);
        _fonts.Add(font);
        return font;
    }

    // Fits the composer to the current width so a narrow control does not overlap or clip its children.
    private void LayoutBottom(Control container)
    {
        const int gap = 8;
        var left = container.Padding.Left;
        var width = Math.Max(120, container.ClientSize.Width - container.Padding.Horizontal);
        var send = Math.Min(110, Math.Max(70, width / 4));
        var rtl = RightToLeft == RightToLeft.Yes;
        var total = container.ClientSize.Width;
        void Place(Control control, int x, int y, int w, int h) => control.SetBounds(rtl ? total - x - w : x, y, w, h);
        Place(_btnSend, left + width - send, 6, send, 30);
        Place(_inputBox, left, 8, Math.Max(40, width - send - gap), _inputBox.Height);
        var quick = Math.Clamp((width - gap) / 2, 60, 160);
        Place(_btnQueryGen, left, 44, quick, 28);
        Place(_btnSummarize, left + quick + gap, 44, quick, 28);
        Place(_statusLabel, left, 80, width, 20);
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        if (_bottom != null) LayoutBottom(_bottom);
    }

    private string ReadyStatus => ServiceProvider is { } provider ? "Provider: " + provider.GetType().Name : OfflineStatus;

    private void SetBusy(bool busy)
    {
        _btnSend.Text = busy ? "Stop" : "Send Prompt";
        _btnQueryGen.Enabled = _btnSummarize.Enabled = !busy;
        _statusLabel.Text = busy ? "AI Engine is synthesizing response..." : ReadyStatus;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ThemeManager.Instance.ThemeChanged -= OnThemeManagerChanged;
            _cts?.Cancel();
        }

        base.Dispose(disposing);
        if (!disposing) return;
        foreach (var font in _fonts) font.Dispose();
        _fonts.Clear();
    }

    public void OnThemeChanged(ITheme newTheme)
    {
        _theme = newTheme;
        EnterpriseThemeEngine.ApplyToControl(this, newTheme);
    }

    /// <summary>Cancels the request in flight, if any.</summary>
    public void CancelPrompt() => _cts?.Cancel();

    /// <summary>Sends a prompt and appends the reply; ignored while another request is running.</summary>
    public async Task SendPromptAsync(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt) || _assistant.IsGenerating) return;

        using var cts = new CancellationTokenSource();
        _cts = cts;
        AppendMessage("You", prompt, Color.FromArgb(40, 40, 40));
        _inputBox.Text = string.Empty;
        SetBusy(true);
        try
        {
            await _assistant.SendPromptAsync(prompt, cts.Token);
            if (!IsDisposed && !cts.IsCancellationRequested && _assistant.History.Count > 0 && _assistant.History[^1].Role == "Assistant")
                AppendMessage("Enterprise Copilot", _assistant.History[^1].Content, Color.FromArgb(0, 120, 215));
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed) AppendMessage("Enterprise Copilot", "Request cancelled.", Color.Gray);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!IsDisposed) AppendMessage("Enterprise Copilot", $"Request failed: {ex.Message}", Color.Firebrick);
        }
        finally
        {
            _cts = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private sealed class OfflineProvider : IAIServiceProvider
    {
        public async Task<string> GenerateCompletionAsync(string prompt, CancellationToken cancellationToken = default)
        {
            await Task.Delay(350, cancellationToken); // Simulate local AI processing
            return Reply(prompt);
        }

        public Task<DataSourceRequest> TranslateNaturalLanguageToQueryAsync(string userPrompt, Type entityType, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The offline mock engine does not translate queries.");

        private static string Reply(string prompt)
        {
            string reply;
            if (prompt.Contains("order", StringComparison.OrdinalIgnoreCase) || prompt.Contains("filter", StringComparison.OrdinalIgnoreCase))
            {
                reply = "Translated Natural Language to QueryEngine AST:\n" +
                        "• DataSourceRequest.Filters: [Status == 'Pending' AND Total > 2500]\n" +
                        "• SortDescriptors: [Total DESC]\n" +
                        "• Aggregates: [Sum(Total), Count()]\n" +
                        "Execution Result: 14 matches identified. DataGrid view updated automatically.";
            }
            else if (prompt.Contains("summarize", StringComparison.OrdinalIgnoreCase) || prompt.Contains("revenue", StringComparison.OrdinalIgnoreCase))
            {
                reply = "Executive BI Summary:\n" +
                        "• Total quarterly revenue attained $5.28M (+14.2% YoY).\n" +
                        "• Top performing region: Asia-Pacific ($2.10M), driven by cloud infrastructure adoptions.\n" +
                        "• Risk factor: Supply chain lead times extended by 3.4 days in European logistics centers.";
            }
            else
            {
                reply = $"Simulated AI Copilot completed intent for: \"{prompt}\".\nOptimal control recommendation: EnterpriseDataGrid with virtual scrolling and conditional formatting rules.";
            }

            return reply;
        }
    }

    private void AppendMessage(string sender, string text, Color headerColor)
    {
        _chatHistory.SelectionStart = _chatHistory.TextLength;
        _chatHistory.SelectionLength = 0;

        _chatHistory.SelectionColor = headerColor;
        _chatHistory.SelectionFont = _bold;
        _chatHistory.AppendText($"[{DateTime.Now:HH:mm:ss}] {sender}:\n");

        _chatHistory.SelectionColor = Color.FromArgb(30, 30, 30);
        _chatHistory.SelectionFont = _regular;
        _chatHistory.AppendText($"{text}\n\n");
        _chatHistory.ScrollToCaret();
    }
}

