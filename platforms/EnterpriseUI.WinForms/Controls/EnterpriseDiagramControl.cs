using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Diagrams;
using EnterpriseUI.Theming;
using EnterpriseUI.WinForms;

namespace EnterpriseUI.WinForms;

/// <summary>
/// Diagram view. Drag nodes with the mouse or select them with Page Up/Page Down/Home/End and move them with the arrow keys.
/// </summary>
public class EnterpriseDiagramControl : Control, IThemeableControl
{
    private const int GridSize = 25;
    private const int GridOrigin = 20;
    private const int KeyboardStep = 10;

    private readonly EnterpriseDiagram _diagram = new();
    private readonly EventHandler<ITheme> _themeHandler;
    private ITheme _theme = ThemeManager.Instance.CurrentTheme;
    private DiagramNode? _selectedNode;
    private PointF _dragOffset;
    private bool _isDragging;

    public string? ThemeOverride { get; set; }

    public List<DiagramNode> Nodes => _diagram.Nodes;
    public List<DiagramConnector> Connectors => _diagram.Connectors;

    public double ZoomLevel
    {
        get => _diagram.ZoomLevel;
        set { _diagram.ZoomLevel = value; Invalidate(); }
    }

    public bool SnapToGrid
    {
        get => _diagram.SnapToGrid;
        set => _diagram.SnapToGrid = value;
    }

    public DiagramNode? SelectedNode
    {
        get => _selectedNode;
        set => SelectNode(value);
    }

    public event EventHandler? SelectedNodeChanged;

    public void AutoLayoutHierarchical()
    {
        _diagram.AutoLayoutHierarchical();
        Invalidate();
    }

    public EnterpriseDiagramControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);

        DoubleBuffered = true;
        TabStop = true;
        Size = new Size(600, 420);
        Font = new Font("Segoe UI", 10f);
        AccessibleRole = AccessibleRole.Diagram;
        AccessibleName = "Diagram";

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

    // World units are 96-DPI pixels; ZoomLevel and the monitor DPI both scale them to the screen.
    private float ViewScale
    {
        get
        {
            var zoom = _diagram.ZoomLevel;
            if (double.IsNaN(zoom) || zoom <= 0) zoom = 1;
            return (float)Math.Clamp(zoom, 0.1, 8.0) * DeviceDpi / 96f;
        }
    }

    private RectangleF NodeRect(DiagramNode node) => new((float)node.X, (float)node.Y, (float)node.Width, (float)node.Height);

    private Rectangle NodeBounds(DiagramNode node)
    {
        var scale = ViewScale;
        return new Rectangle((int)(node.X * scale), (int)(node.Y * scale), (int)(node.Width * scale), (int)(node.Height * scale));
    }

    private static double Snap(double value) => GridOrigin + Math.Round((value - GridOrigin) / GridSize) * GridSize;

    private void MoveNodeTo(DiagramNode node, double x, double y)
    {
        x = Math.Max(10, x);
        y = Math.Max(10, y);
        if (_diagram.SnapToGrid)
        {
            x = Snap(x);
            y = Snap(y);
        }

        node.X = x;
        node.Y = y;
        Invalidate();
    }

    private void SelectNode(DiagramNode? node)
    {
        if (node != null && !_diagram.Nodes.Contains(node)) node = null;
        if (ReferenceEquals(node, _selectedNode)) return;
        _selectedNode = node;
        if (node != null && IsHandleCreated)
        {
            var index = _diagram.Nodes.IndexOf(node);
            AccessibilityNotifyClients(AccessibleEvents.Focus, index);
            AccessibilityNotifyClients(AccessibleEvents.Selection, index);
        }

        SelectedNodeChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) switch
    {
        Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown => true,
        _ => base.IsInputKey(keyData)
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var nodes = _diagram.Nodes;
        if (nodes.Count == 0) return;

        var current = _selectedNode == null ? -1 : nodes.IndexOf(_selectedNode);
        var step = _diagram.SnapToGrid ? GridSize : KeyboardStep;
        switch (e.KeyCode)
        {
            case Keys.PageDown: SelectNode(nodes[Math.Min(nodes.Count - 1, current + 1)]); break;
            case Keys.PageUp: SelectNode(nodes[current < 0 ? nodes.Count - 1 : Math.Max(0, current - 1)]); break;
            case Keys.Home: SelectNode(nodes[0]); break;
            case Keys.End: SelectNode(nodes[nodes.Count - 1]); break;
            case Keys.Left:
            case Keys.Right:
            case Keys.Up:
            case Keys.Down:
                if (current < 0)
                {
                    SelectNode(nodes[0]);
                    break;
                }

                var node = nodes[current];
                var dx = e.KeyCode == Keys.Left ? -step : e.KeyCode == Keys.Right ? step : 0;
                var dy = e.KeyCode == Keys.Up ? -step : e.KeyCode == Keys.Down ? step : 0;
                MoveNodeTo(node, node.X + dx, node.Y + dy);
                if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.LocationChange, current);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;

        var scale = ViewScale;
        var world = new PointF(e.X / scale, e.Y / scale);
        var hit = _diagram.Nodes.LastOrDefault(n => NodeRect(n).Contains(world));
        SelectNode(hit);
        if (hit != null)
        {
            _isDragging = true;
            _dragOffset = new PointF(world.X - (float)hit.X, world.Y - (float)hit.Y);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_isDragging && _selectedNode != null)
        {
            var scale = ViewScale;
            MoveNodeTo(_selectedNode, e.X / scale - _dragOffset.X, e.Y / scale - _dragOffset.Y);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _isDragging = false;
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

    protected override AccessibleObject CreateAccessibilityInstance() => new SpecializedAccessibleObject(
        this, AccessibleRole.Diagram,
        count: () => _diagram.Nodes.Count,
        child: CreateNodeAccessible,
        selected: () => _selectedNode == null ? -1 : _diagram.Nodes.IndexOf(_selectedNode),
        description: () => "Page Up and Page Down select nodes, arrow keys move the selected node.");

    private AccessibleObject? CreateNodeAccessible(SpecializedAccessibleObject parent, int index)
    {
        var node = _diagram.Nodes[index];
        return new SpecializedItemAccessibleObject(
            this, parent, index, AccessibleRole.Graphic,
            () => node.Text,
            () => NodeBounds(node),
            value: () => $"Position {node.X:F0}, {node.Y:F0}",
            description: () =>
            {
                var targets = _diagram.Connectors
                    .Where(c => c.SourceNodeId == node.Id)
                    .Select(c => _diagram.Nodes.FirstOrDefault(n => n.Id == c.TargetNodeId)?.Text)
                    .Where(text => !string.IsNullOrEmpty(text));
                var list = string.Join(", ", targets);
                return list.Length == 0 ? null : $"Connects to {list}";
            },
            selected: () => ReferenceEquals(_selectedNode, node),
            onSelect: () => SelectNode(node),
            defaultAction: "Select");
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

        var scale = ViewScale;
        g.ScaleTransform(scale, scale);
        var worldW = Width / scale;
        var worldH = Height / scale;

        // Draw Subtle Grid Dots
        using (var dotBrush = new SolidBrush(Color.FromArgb(40, border)))
        {
            var stride = Math.Max(1, (int)Math.Ceiling(6 / (GridSize * scale)));
            for (var x = GridOrigin; x < worldW; x += GridSize * stride)
            {
                for (var y = GridOrigin; y < worldH; y += GridSize * stride)
                {
                    g.FillRectangle(dotBrush, x, y, 2, 2);
                }
            }
        }

        var nodesById = new Dictionary<string, DiagramNode>();
        foreach (var n in _diagram.Nodes)
        {
            if (!nodesById.ContainsKey(n.Id)) nodesById[n.Id] = n;
        }

        // Draw Connectors
        using (var arrow = new AdjustableArrowCap(4, 5))
        using (var connPen = new Pen(primary, 2f) { CustomEndCap = arrow })
        using (var lblBrush = new SolidBrush(fg))
        using (var lblFont = new Font(Font, FontStyle.Italic))
        {
            foreach (var c in _diagram.Connectors)
            {
                if (!nodesById.TryGetValue(c.SourceNodeId, out var src) || !nodesById.TryGetValue(c.TargetNodeId, out var tgt)) continue;

                var p1 = new PointF((float)(src.X + src.Width), (float)(src.Y + src.Height / 2));
                var p2 = new PointF((float)tgt.X, (float)(tgt.Y + tgt.Height / 2));

                if (c.IsOrthogonal)
                {
                    var midX = (p1.X + p2.X) / 2;
                    g.DrawLines(connPen, new[] { p1, new PointF(midX, p1.Y), new PointF(midX, p2.Y), p2 });
                }
                else
                {
                    g.DrawLine(connPen, p1, p2);
                }

                if (!string.IsNullOrEmpty(c.Label))
                {
                    var mid = new PointF((p1.X + p2.X) / 2, (p1.Y + p2.Y) / 2 - 14);
                    g.DrawString(c.Label, lblFont, lblBrush, mid);
                }
            }
        }

        // Draw Nodes
        using (var nodeBrush = new SolidBrush(Color.FromArgb(245, 248, 252)))
        using (var shadowBrush = new SolidBrush(Color.FromArgb(20, 0, 0, 0)))
        using (var normalPen = new Pen(Color.FromArgb(0, 100, 180), 1.5f))
        using (var selectedPen = new Pen(primary, 2.5f))
        using (var textBrush = new SolidBrush(Color.FromArgb(20, 20, 20)))
        using (var textFont = new Font(Font, FontStyle.Bold))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            foreach (var node in _diagram.Nodes)
            {
                var r = NodeRect(node);
                var isSel = ReferenceEquals(node, _selectedNode);

                // Shadow
                g.FillRoundedRectangle(shadowBrush, new RectangleF(r.X + 3, r.Y + 3, r.Width, r.Height), 8);

                // Shape
                g.FillRoundedRectangle(nodeBrush, r, 8);
                g.DrawRoundedRectangle(isSel ? selectedPen : normalPen, r, 8);

                // Text
                g.DrawString(node.Text, textFont, textBrush, r, sf);
            }
        }

        g.ResetTransform();
        if (Focused)
        {
            using var focusPen = new Pen(primary, Chrome.FocusWidthFor(g));
            g.DrawRectangle(focusPen, 1, 1, Width - 3, Height - 3);
        }
    }
}

internal static class GraphicsExtensions
{
    public static void FillRoundedRectangle(this Graphics g, Brush brush, RectangleF rect, float radius)
    {
        using var path = CreateRoundedRectanglePath(rect, radius);
        g.FillPath(brush, path);
    }

    public static void DrawRoundedRectangle(this Graphics g, Pen pen, RectangleF rect, float radius)
    {
        using var path = CreateRoundedRectanglePath(rect, radius);
        g.DrawPath(pen, path);
    }

    private static GraphicsPath CreateRoundedRectanglePath(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
