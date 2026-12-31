using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace EnterpriseUI.WinForms;

public sealed class CardField
{
    public CardField(string field, string? caption = null, string? format = null)
    {
        Field = field;
        Caption = caption ?? field;
        Format = format;
    }

    public string Field { get; }
    public string Caption { get; set; }
    public string? Format { get; set; }
}

public sealed class CardFormattingEventArgs : EventArgs
{
    public CardFormattingEventArgs(object item, string title, string subtitle, string badge)
    {
        Item = item;
        Title = title;
        Subtitle = subtitle;
        Badge = badge;
    }

    public object Item { get; }
    public string Title { get; set; }
    public string Subtitle { get; set; }
    public string Badge { get; set; }
    public Color? Accent { get; set; }
    public Image? Image { get; set; }
}

/// <summary>Wrapping, virtualized cards with title, subtitle, badge and detail lines; supports grouping, sorting, filtering, selection and check boxes.</summary>
public class EnterpriseCardViewControl : EnterpriseScrollableControl
{
    private sealed class Entry
    {
        public object? Item;
        public string? Group;
        public int GroupCount;
        public bool Collapsed;
        public Rectangle Bounds;
    }

    // One group of filtered+sorted items; card positions are computed from index math, never stored per card.
    private sealed class GroupBlock
    {
        public string? Name;
        public List<object> Items = new();
        public bool Collapsed;
        public int VisibleCount;
        public int OrderStart;
        public int EntryStart;
        public int HeaderTop;
        public int CardsTop;
    }

    private readonly List<object> _source = new();
    private readonly List<GroupBlock> _groups = new();
    private readonly List<GroupBlock> _expanded = new();
    private readonly List<object> _order = new();
    private Dictionary<object, int>? _orderIndex;
    private readonly HashSet<object> _selected = new(ObjectReferenceComparer.Instance);
    private readonly HashSet<object> _checked = new(ObjectReferenceComparer.Instance);
    private readonly HashSet<string> _collapsed = new();
    private readonly List<CardField> _fields = new();
    private object? _dataSource;
    private bool _sourceDirty = true;
    private bool _updatePending;
    private bool _flushPosted;
    private bool _dataDirty = true;
    private bool _viewDirty = true;
    private bool _geometryDirty = true;
    private int _entryCount;
    private int _pad;
    private int _gap;
    private int _cardW;
    private int _cardH;
    private int _headerH;
    private int _layoutWidth = -1;
    private int _contentHeight;
    private int _columns = 1;
    private int _cardWidth = 260;
    private int _cardHeight = 150;
    private string _titleField = string.Empty;
    private string _subtitleField = string.Empty;
    private string _badgeField = string.Empty;
    private string _groupField = string.Empty;
    private string _sortField = string.Empty;
    private bool _sortDescending;
    private string _filterText = string.Empty;
    private bool _checkBoxes;
    private bool _stretchCards = true;
    private ListSelectionMode _selectionMode = ListSelectionMode.One;
    private object? _current;
    private string? _currentGroup;
    private object? _anchor;
    private object? _hot;
    private readonly Dictionary<object, CardFormattingEventArgs> _formatCache = new(ObjectReferenceComparer.Instance);

    public EnterpriseCardViewControl()
    {
        Size = new Size(720, 420);
        AccessibleRole = AccessibleRole.List;
        AccessibleName = "Cards";
    }

    public event EventHandler? SelectionChanged;
    public event EventHandler<object>? CardActivate;
    public event EventHandler<object>? CardChecked;
    /// <summary>Raised to let handlers customize a card; the result is cached until <see cref="Relayout"/> is called, so call it after item values change.</summary>
    public event EventHandler<CardFormattingEventArgs>? CardFormatting;

    public string EmptyText { get; set; } = "No cards";

    public object? DataSource
    {
        get => _dataSource;
        set
        {
            if (_dataSource is INotifyCollectionChanged old) old.CollectionChanged -= OnSourceChanged;
            _dataSource = value;
            if (value is INotifyCollectionChanged notify) notify.CollectionChanged += OnSourceChanged;
            Reload();
        }
    }

    public IList<CardField> Fields => _fields;

    public string TitleField { get => _titleField; set { _titleField = value; Relayout(); } }
    public string SubtitleField { get => _subtitleField; set { _subtitleField = value; Relayout(); } }
    public string BadgeField { get => _badgeField; set { _badgeField = value; Relayout(); } }
    public string GroupField { get => _groupField; set { _groupField = value; Relayout(); } }
    public string SortField { get => _sortField; set { _sortField = value; Relayout(); } }
    public bool SortDescending { get => _sortDescending; set { _sortDescending = value; Relayout(); } }
    public string FilterText { get => _filterText; set { _filterText = value ?? string.Empty; Relayout(); } }
    public int CardWidth { get => _cardWidth; set { _cardWidth = Math.Max(160, value); InvalidateGeometry(); } }
    public int CardHeight { get => _cardHeight; set { _cardHeight = Math.Max(90, value); InvalidateGeometry(); } }
    public bool CheckBoxes { get => _checkBoxes; set { _checkBoxes = value; Invalidate(); } }
    public bool StretchCards { get => _stretchCards; set { _stretchCards = value; InvalidateGeometry(); } }

    public ListSelectionMode SelectionMode
    {
        get => _selectionMode;
        set { _selectionMode = value; ClearSelection(); }
    }

    public int Count { get { SyncSource(); return _source.Count; } }
    public int VisibleCount { get { EnsureCurrent(); return _order.Count; } }
    public IReadOnlyList<object> SelectedItems { get { SyncSource(); return _source.Where(_selected.Contains).ToList(); } }
    public object? SelectedItem => SelectedItems.FirstOrDefault();
    public IReadOnlyList<object> CheckedItems { get { SyncSource(); return _source.Where(_checked.Contains).ToList(); } }
    public int Columns { get { EnsureCurrent(); return _columns; } }

    /// <summary>Vertical scroll offset; applies any pending relayout first.</summary>
    public new int ScrollY { get { FlushPending(); return base.ScrollY; } }

    /// <summary>Horizontal scroll offset; applies any pending relayout first.</summary>
    public new int ScrollX { get { FlushPending(); return base.ScrollX; } }

    public new void ScrollTo(int x, int y)
    {
        FlushPending();
        base.ScrollTo(x, y);
    }

    protected override int LineHeight => S(_cardHeight) / 2;

    protected override Size ContentSize
    {
        get
        {
            var inner = InnerBounds;
            EnsureLayout(inner.Width);
            if (_contentHeight > inner.Height) EnsureLayout(inner.Width - ScrollBarSize);
            return new Size(0, _contentHeight);
        }
    }

    private void OnSourceChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (IsDisposed || Disposing) return;
        if (IsHandleCreated && InvokeRequired)
        {
            try { BeginInvoke(new Action(Reload)); } catch (InvalidOperationException) { }
        }
        else
        {
            Reload();
        }
    }

    // Marks the source stale; it is re-read (on the UI thread) by the next query or the coalesced flush.
    private void Reload()
    {
        if (IsDisposed || Disposing) return;
        _sourceDirty = true;
        Relayout();
    }

    private void SyncSource()
    {
        if (!_sourceDirty) return;
        _sourceDirty = false;
        _source.Clear();
        if (_dataSource is IEnumerable enumerable)
        {
            foreach (var item in enumerable)
            {
                if (item is not null) _source.Add(item);
            }
        }

        var present = new HashSet<object>(_source, ObjectReferenceComparer.Instance);
        _selected.RemoveWhere(i => !present.Contains(i));
        _checked.RemoveWhere(i => !present.Contains(i));
        if (_current is not null && !present.Contains(_current)) _current = _anchor = null;
        _dataDirty = true;
    }

    /// <summary>Marks the filter/sort/group stage stale; the recompute and scroll-range update run once per message-loop turn, or earlier when a query needs them.</summary>
    public void Relayout()
    {
        _dataDirty = true;
        _formatCache.Clear();
        if (IsDisposed || Disposing) return;
        _updatePending = true;
        Invalidate();
        if (_flushPosted || !IsHandleCreated) return;
        _flushPosted = true;
        try { BeginInvoke(new Action(PostedFlush)); }
        catch (InvalidOperationException) { _flushPosted = false; }
    }

    private void PostedFlush()
    {
        _flushPosted = false;
        if (IsDisposed || Disposing) return;
        FlushPending();
    }

    private void FlushPending()
    {
        if (!_updatePending) return;
        _updatePending = false;
        if (IsDisposed || Disposing) return;
        UpdateScrollBars();
    }

    // Applies pending work, then builds the layout for the current view port.
    private void EnsureCurrent()
    {
        FlushPending();
        EnsureLayout(ViewPort.Width);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_updatePending && !_flushPosted)
        {
            _flushPosted = true;
            BeginInvoke(new Action(PostedFlush));
        }
    }

    private void InvalidateGeometry()
    {
        _geometryDirty = true;
        if (!IsDisposed) UpdateScrollBars();
    }

    // ---- layout -------------------------------------------------------------------------

    private string TextOf(object item, string field) => MemberAccess.Text(item, field);

    private string FieldText(object item, CardField field)
    {
        var value = MemberAccess.Read(item, field.Field);
        if (value is null) return string.Empty;
        if (!string.IsNullOrEmpty(field.Format) && value is IFormattable formattable) return formattable.ToString(field.Format, CultureInfo.CurrentCulture);
        return Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty;
    }

    private bool Matches(object item)
    {
        if (_filterText.Length == 0) return true;
        bool Has(string text) => text.Contains(_filterText, StringComparison.CurrentCultureIgnoreCase);
        if (_titleField.Length > 0 && Has(TextOf(item, _titleField))) return true;
        if (_subtitleField.Length > 0 && Has(TextOf(item, _subtitleField))) return true;
        if (_badgeField.Length > 0 && Has(TextOf(item, _badgeField))) return true;
        return _fields.Any(f => Has(FieldText(item, f)));
    }

    // Three cached stages: data (filter, sort, group), view (collapsed groups -> visible order) and geometry (width -> group offsets).
    private void EnsureLayout(int width)
    {
        SyncSource();
        if (_dataDirty)
        {
            _dataDirty = false;
            BuildData();
        }

        if (_viewDirty)
        {
            _viewDirty = false;
            BuildView();
        }

        if (_geometryDirty || _layoutWidth != width) BuildGeometry(width);
    }

    private bool Grouped => _groupField.Length > 0;

    private void BuildData()
    {
        _groups.Clear();
        var items = _source.Where(Matches).ToList();
        if (_sortField.Length > 0)
        {
            var sign = _sortDescending ? -1 : 1;
            var keys = new Dictionary<object, object?>(ObjectReferenceComparer.Instance);
            foreach (var item in items) keys[item] = MemberAccess.Read(item, _sortField);
            items = items.OrderBy(i => i, Comparer<object>.Create((a, b) => sign * CompareValues(keys[a], keys[b]))).ToList();
        }

        if (_groupField.Length == 0)
        {
            _groups.Add(new GroupBlock { Items = items });
        }
        else
        {
            foreach (var group in items.GroupBy(i => TextOf(i, _groupField)).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                _groups.Add(new GroupBlock { Name = group.Key, Items = group.ToList() });
            }
        }

        _viewDirty = true;
    }

    private void BuildView()
    {
        _order.Clear();
        _expanded.Clear();
        _orderIndex = null;
        var grouped = Grouped;
        var entry = 0;
        foreach (var group in _groups)
        {
            group.Collapsed = grouped && group.Name is not null && _collapsed.Contains(group.Name);
            group.VisibleCount = group.Collapsed ? 0 : group.Items.Count;
            group.EntryStart = entry;
            group.OrderStart = _order.Count;
            entry += (grouped ? 1 : 0) + group.VisibleCount;
            if (group.VisibleCount > 0)
            {
                _order.AddRange(group.Items);
                _expanded.Add(group);
            }
        }

        _entryCount = entry;
        _geometryDirty = true;
    }

    private void BuildGeometry(int width)
    {
        _geometryDirty = false;
        _layoutWidth = width;
        _pad = S(14);
        _gap = S(12);
        _headerH = S(34);
        _cardW = S(_cardWidth);
        _cardH = S(_cardHeight);
        _columns = Math.Max(1, (width - _pad * 2 + _gap) / (_cardW + _gap));
        if (_stretchCards) _cardW = (width - _pad * 2 - _gap * (_columns - 1)) / _columns;

        var grouped = Grouped;
        var y = _pad;
        foreach (var group in _groups)
        {
            group.HeaderTop = y;
            if (grouped) y += _headerH + _gap / 2;
            group.CardsTop = y;
            if (group.VisibleCount > 0) y += ((group.VisibleCount + _columns - 1) / _columns) * (_cardH + _gap);
        }

        _contentHeight = y + _pad - _gap;
    }

    private static int LastIndexAtMost(int count, Func<int, int> key, int value)
    {
        int lo = 0, hi = count - 1, found = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) >> 1;
            if (key(mid) <= value) { found = mid; lo = mid + 1; }
            else hi = mid - 1;
        }

        return found;
    }

    private int GroupIndexByEntry(int entry) => LastIndexAtMost(_groups.Count, i => _groups[i].EntryStart, entry);
    private int GroupIndexByTop(int y) => LastIndexAtMost(_groups.Count, i => _groups[i].HeaderTop, y);

    private int OrderIndexOf(object item)
    {
        if (_orderIndex is null)
        {
            _orderIndex = new Dictionary<object, int>(_order.Count, ObjectReferenceComparer.Instance);
            for (var i = 0; i < _order.Count; i++) _orderIndex.TryAdd(_order[i], i);
        }

        return _orderIndex.TryGetValue(item, out var index) ? index : -1;
    }

    private Rectangle HeaderBounds(GroupBlock group) => new(_pad, group.HeaderTop, _layoutWidth - _pad * 2, _headerH);

    private Rectangle CardBounds(GroupBlock group, int index) =>
        new(_pad + index % _columns * (_cardW + _gap), group.CardsTop + index / _columns * (_cardH + _gap), _cardW, _cardH);

    private Entry HeaderEntry(GroupBlock group) => new() { Group = group.Name ?? string.Empty, GroupCount = group.Items.Count, Collapsed = group.Collapsed, Bounds = HeaderBounds(group) };

    private Entry CardEntry(GroupBlock group, int index) => new() { Item = _order[group.OrderStart + index], Bounds = CardBounds(group, index) };

    private Entry EntryAt(int index)
    {
        var group = _groups[GroupIndexByEntry(index)];
        if (Grouped && index == group.EntryStart) return HeaderEntry(group);
        return CardEntry(group, index - group.EntryStart - (Grouped ? 1 : 0));
    }

    private Rectangle? BoundsOf(object item)
    {
        EnsureCurrent();
        var order = OrderIndexOf(item);
        if (order < 0) return null;
        var group = _expanded[LastIndexAtMost(_expanded.Count, i => _expanded[i].OrderStart, order)];
        return CardBounds(group, order - group.OrderStart);
    }

    private int EntryIndexOfOrder(int order)
    {
        var group = _expanded[LastIndexAtMost(_expanded.Count, i => _expanded[i].OrderStart, order)];
        return group.EntryStart + (Grouped ? 1 : 0) + order - group.OrderStart;
    }

    private IEnumerable<Entry> EntriesIn(int top, int bottom)
    {
        if (_groups.Count == 0) yield break;
        var grouped = Grouped;
        var stride = Math.Max(1, _cardH + _gap);
        for (var g = Math.Max(0, GroupIndexByTop(top)); g < _groups.Count; g++)
        {
            var group = _groups[g];
            if (group.HeaderTop > bottom) yield break;
            if (grouped && group.HeaderTop + _headerH >= top) yield return HeaderEntry(group);
            if (group.VisibleCount == 0) continue;
            var rows = (group.VisibleCount + _columns - 1) / _columns;
            var first = Math.Max(0, (top - group.CardsTop) / stride);
            var last = Math.Min(rows - 1, (bottom - group.CardsTop) / stride);
            for (var row = first; row <= last; row++)
            {
                for (var col = 0; col < _columns; col++)
                {
                    var index = row * _columns + col;
                    if (index >= group.VisibleCount) break;
                    var entry = CardEntry(group, index);
                    if (entry.Bounds.Bottom >= top && entry.Bounds.Top <= bottom) yield return entry;
                }
            }
        }
    }

    private Entry? HitTest(Point location)
    {
        EnsureCurrent();
        var view = ViewPort;
        location = Logical(location);
        var x = location.X - view.X;
        var y = location.Y - view.Y + ScrollY;
        if (_groups.Count == 0 || x < _pad) return null;
        var g = GroupIndexByTop(y);
        if (g < 0) return null;
        var group = _groups[g];
        if (Grouped && y < group.HeaderTop + _headerH) return x < _layoutWidth - _pad ? HeaderEntry(group) : null;
        if (group.VisibleCount == 0 || y < group.CardsTop) return null;
        var rowStride = Math.Max(1, _cardH + _gap);
        var colStride = Math.Max(1, _cardW + _gap);
        if ((y - group.CardsTop) % rowStride >= _cardH || (x - _pad) % colStride >= _cardW) return null;
        var row = (y - group.CardsTop) / rowStride;
        var col = (x - _pad) / colStride;
        var index = row * _columns + col;
        return col < _columns && index < group.VisibleCount ? CardEntry(group, index) : null;
    }

    private static int CompareValues(object? a, object? b)
    {
        if (a is IComparable ca && b is not null && a.GetType() == b.GetType()) return ca.CompareTo(b);
        return string.Compare(Convert.ToString(a, CultureInfo.CurrentCulture), Convert.ToString(b, CultureInfo.CurrentCulture), StringComparison.CurrentCultureIgnoreCase);
    }

    public void ToggleGroup(string group)
    {
        if (!_collapsed.Remove(group)) _collapsed.Add(group);
        _viewDirty = true;
        if (IsDisposed) return;
        UpdateScrollBars();
        Invalidate();
    }

    private Rectangle ToControl(Rectangle content)
    {
        var view = ViewPort;
        return new Rectangle(view.X + content.X, view.Y + content.Y - ScrollY, content.Width, content.Height);
    }

    // Cards are laid out left to right; painting mirrors across the view port and the mouse is mapped back.
    private Point Logical(Point p) => IsRtl ? new Point(MirrorXInView(p.X) - 1, p.Y) : p;

    private Rectangle ScreenRect(Rectangle logicalControlRect) => RectangleToScreen(MirrorInView(logicalControlRect));

    private void DrawText(Graphics g, string text, Font font, Rectangle logicalBounds, Color color, ContentAlignment alignment = ContentAlignment.MiddleLeft) =>
        Chrome.DrawText(g, text, font, MirrorInView(logicalBounds), color, alignment, rightToLeft: IsRtl ? RightToLeft.Yes : RightToLeft.No);

    public void EnsureCardVisible(object item)
    {
        if (BoundsOf(item) is { } bounds) EnsureVisible(new Rectangle(bounds.X, bounds.Y - S(4), 1, bounds.Height + S(8)));
    }

    public object? CardAt(Point location) => HitTest(location)?.Item;

    protected override AccessibleObject CreateAccessibilityInstance() => new CardViewAccessibleObject(this);

    private Rectangle? EntryBounds(object item) => BoundsOf(item);

    private sealed class CardViewAccessibleObject : ControlAccessibleObject
    {
        private readonly EnterpriseCardViewControl _owner;

        public CardViewAccessibleObject(EnterpriseCardViewControl owner) : base(owner) => _owner = owner;

        public override AccessibleRole Role => AccessibleRole.List;
        public override int GetChildCount()
        {
            _owner.EnsureCurrent();
            return _owner._entryCount;
        }
        public override AccessibleObject? GetChild(int index)
        {
            if (index < 0 || index >= GetChildCount()) return null;
            var entry = _owner.EntryAt(index);
            return entry.Item is null
                ? new CardGroupAccessibleObject(_owner, this, entry.Group ?? string.Empty)
                : new CardAccessibleObject(_owner, this, entry.Item);
        }
        public override AccessibleObject? GetFocused()
        {
            if (!_owner.Focused) return null;
            if (_owner._currentGroup is { } group) return new CardGroupAccessibleObject(_owner, this, group);
            return _owner._current is { } item ? new CardAccessibleObject(_owner, this, item) : null;
        }
    }

    private sealed class CardGroupAccessibleObject : AccessibleObject
    {
        private readonly EnterpriseCardViewControl _owner;
        private readonly AccessibleObject _parent;
        private readonly string _group;

        public CardGroupAccessibleObject(EnterpriseCardViewControl owner, AccessibleObject parent, string group)
        {
            _owner = owner;
            _parent = parent;
            _group = group;
        }

        private Entry? Entry
        {
            get
            {
                _owner.EnsureCurrent();
                var group = _owner._groups.FirstOrDefault(g => g.Name == _group);
                return group is null ? null : _owner.HeaderEntry(group);
            }
        }

        public override AccessibleObject? Parent => _parent;
        public override AccessibleRole Role => AccessibleRole.Grouping;
        public override string? Name => Entry is { } entry ? $"{_group}, {entry.GroupCount} cards" : _group;
        public override string? DefaultAction => _owner._collapsed.Contains(_group) ? "Expand" : "Collapse";
        public override Rectangle Bounds => Entry is { } entry && _owner.IsHandleCreated ? _owner.ScreenRect(_owner.ToControl(entry.Bounds)) : Rectangle.Empty;
        public override AccessibleStates State
        {
            get
            {
                var state = AccessibleStates.Focusable | (_owner._collapsed.Contains(_group) ? AccessibleStates.Collapsed : AccessibleStates.Expanded);
                if (_owner.Focused && _owner._currentGroup == _group) state |= AccessibleStates.Focused;
                return state;
            }
        }

        public override void DoDefaultAction()
        {
            if (_owner.Enabled) _owner.ToggleGroup(_group);
        }

        public override void Select(AccessibleSelection flags)
        {
            if (!flags.HasFlag(AccessibleSelection.TakeFocus)) return;
            _owner.Focus();
            _owner._currentGroup = _group;
            _owner._current = null;
            _owner.Invalidate();
        }
    }

    private sealed class CardAccessibleObject : AccessibleObject
    {
        private readonly EnterpriseCardViewControl _owner;
        private readonly AccessibleObject _parent;
        private readonly object _item;

        public CardAccessibleObject(EnterpriseCardViewControl owner, AccessibleObject parent, object item)
        {
            _owner = owner;
            _parent = parent;
            _item = item;
        }

        private CardFormattingEventArgs Content => _owner.Format(_item);

        public override AccessibleObject? Parent => _parent;
        public override AccessibleRole Role => AccessibleRole.ListItem;
        public override string? Name => Content.Title;
        public override string? Value
        {
            get
            {
                var content = Content;
                var details = _owner._fields.Select(f => $"{f.Caption}: {_owner.FieldText(_item, f)}");
                return string.Join("; ", new[] { content.Subtitle, content.Badge }.Concat(details).Where(value => !string.IsNullOrWhiteSpace(value)));
            }
#if NETFRAMEWORK
            set { }
#endif
        }
        public override Rectangle Bounds
        {
            get
            {
                var bounds = _owner.EntryBounds(_item);
                return bounds is null || !_owner.IsHandleCreated ? Rectangle.Empty : _owner.ScreenRect(_owner.ToControl(bounds.Value));
            }
        }
        public override AccessibleStates State
        {
            get
            {
                var state = AccessibleStates.Focusable | AccessibleStates.Selectable;
                if (!_owner.Enabled) state |= AccessibleStates.Unavailable;
                if (_owner._selected.Contains(_item)) state |= AccessibleStates.Selected;
                if (_owner._checked.Contains(_item)) state |= AccessibleStates.Checked;
                if (_owner.Focused && ReferenceEquals(_owner._current, _item)) state |= AccessibleStates.Focused;
                return state;
            }
        }
        public override string? DefaultAction => _owner.CheckBoxes ? (_owner.IsChecked(_item) ? "Uncheck" : "Check") : "Select";

        public override void DoDefaultAction()
        {
            if (!_owner.Enabled) return;
            if (_owner.CheckBoxes) _owner.SetChecked(_item, !_owner.IsChecked(_item));
            _owner.SelectCard(_item);
        }

        public override void Select(AccessibleSelection flags)
        {
            if (flags.HasFlag(AccessibleSelection.TakeFocus)) _owner.Focus();
            if (flags.HasFlag(AccessibleSelection.TakeSelection) || flags.HasFlag(AccessibleSelection.AddSelection)) _owner.SelectCard(_item);
        }
    }

    // ---- selection ----------------------------------------------------------------------

    public void ClearSelection()
    {
        if (_selected.Count == 0) return;
        _selected.Clear();
        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SelectCard(object item)
    {
        if (_selectionMode == ListSelectionMode.None) return;
        _selected.Clear();
        _selected.Add(item);
        _current = _anchor = item;
        _currentGroup = null;
        EnsureCardVisible(item);
        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SelectAll()
    {
        if (_selectionMode is not (ListSelectionMode.MultiSimple or ListSelectionMode.MultiExtended)) return;
        EnsureCurrent();
        foreach (var item in _order) _selected.Add(item);
        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool IsChecked(object item) => _checked.Contains(item);

    public void SetChecked(object item, bool value)
    {
        if (value ? !_checked.Add(item) : !_checked.Remove(item)) return;
        Invalidate();
        CardChecked?.Invoke(this, item);
    }

    private void Apply(object item, bool extend, bool toggle)
    {
        if (_selectionMode == ListSelectionMode.None) return;
        var before = _selected.ToArray();
        if (_selectionMode == ListSelectionMode.One || (!extend && !toggle && _selectionMode != ListSelectionMode.MultiSimple))
        {
            _selected.Clear();
            _selected.Add(item);
            _anchor = item;
        }
        else if (_selectionMode == ListSelectionMode.MultiSimple || toggle)
        {
            if (!_selected.Remove(item)) _selected.Add(item);
            _anchor = item;
        }
        else if (extend && _anchor is not null)
        {
            var a = OrderIndexOf(_anchor);
            var b = OrderIndexOf(item);
            if (a < 0) a = b;
            _selected.Clear();
            for (var i = Math.Min(a, b); i <= Math.Max(a, b); i++) _selected.Add(_order[i]);
        }

        _current = item;
        _currentGroup = null;
        EnsureCardVisible(item);
        Invalidate();
        if (before.Length != _selected.Count || !before.All(_selected.Contains)) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---- painting -----------------------------------------------------------------------

    private CardFormattingEventArgs Format(object item)
    {
        if (_formatCache.TryGetValue(item, out var cached)) return cached;
        return _formatCache[item] = RaiseFormatting(new CardFormattingEventArgs(
            item,
            _titleField.Length > 0 ? TextOf(item, _titleField) : Convert.ToString(item, CultureInfo.CurrentCulture) ?? string.Empty,
            _subtitleField.Length > 0 ? TextOf(item, _subtitleField) : string.Empty,
            _badgeField.Length > 0 ? TextOf(item, _badgeField) : string.Empty));
    }

    private CardFormattingEventArgs RaiseFormatting(CardFormattingEventArgs args)
    {
        CardFormatting?.Invoke(this, args);
        return args;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        FlushPending();
        var g = e.Graphics;
        PaintFrame(g);
        var view = ViewPort;
        if (view.Width <= 0 || view.Height <= 0) return;
        EnsureLayout(view.Width);
        g.SetClip(view);
        g.Clear(Chrome.Blend(Colors.Surface, Colors.Header, 0.4));
        Chrome.DrawRoundedBorder(g, new Rectangle(0, 0, Width, Height), Focused ? Colors.FocusRing : Colors.Border, Chrome.Radius, Focused ? Chrome.FocusWidthFor(g) : 1f);
        g.SetClip(view);

        if (_entryCount == 0) Chrome.DrawText(g, EmptyText, Font, view, Colors.Muted, ContentAlignment.MiddleCenter);

        foreach (var entry in EntriesIn(ScrollY, ScrollY + view.Height))
        {
            var bounds = ToControl(entry.Bounds);
            if (bounds.Bottom < view.Top || bounds.Top > view.Bottom) continue;
            if (entry.Item is null) PaintGroup(g, entry, bounds);
            else PaintCard(g, entry.Item, bounds);
        }
    }

    private void PaintGroup(Graphics g, Entry entry, Rectangle b)
    {
        if (Focused && _currentGroup is not null && entry.Group == _currentGroup)
        {
            using var focusPen = new Pen(Colors.FocusRing) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
            g.DrawRectangle(focusPen, MirrorInView(b).X, b.Y + 1, b.Width - 1, b.Height - 3);
        }

        var collapsedDirection = IsRtl ? ChevronDirection.Left : ChevronDirection.Right;
        Chrome.DrawChevron(g, MirrorInView(new Rectangle(b.X, b.Y, S(22), b.Height)), entry.Collapsed ? collapsedDirection : ChevronDirection.Down, Colors.Muted);
        DrawText(g, entry.Group ?? string.Empty, BoldFont, new Rectangle(b.X + S(24), b.Y, Math.Max(0, b.Width - S(24)), b.Height), Colors.Text);
        var x = b.X + S(24) + Chrome.MeasureText(entry.Group ?? string.Empty, BoldFont) + S(8);
        DrawText(g, $"({entry.GroupCount})", Font, new Rectangle(x, b.Y, S(60), b.Height), Colors.Muted);
        using var pen = new Pen(Colors.Border);
        var line = MirrorInView(b);
        g.DrawLine(pen, line.X, b.Bottom - 1, line.Right, b.Bottom - 1);
    }

    private void PaintCard(Graphics g, object item, Rectangle b)
    {
        var selected = _selected.Contains(item);
        var hovered = ReferenceEquals(item, _hot) && Enabled;
        var format = Format(item);
        var radius = S(6);
        var drawBounds = MirrorInView(b);

        if (!Colors.HighContrast)
        {
            var shadow = new Rectangle(drawBounds.X, drawBounds.Y + S(hovered ? 3 : 2), drawBounds.Width, drawBounds.Height);
            Chrome.FillRounded(g, shadow, Color.FromArgb(hovered ? 34 : 20, 0, 0, 0), radius);
        }

        Chrome.FillRounded(g, drawBounds, selected ? Chrome.Blend(Colors.Surface, Colors.SelectionBack, Colors.HighContrast ? 1 : 0.55) : Colors.Surface, radius);
        var border = selected ? Colors.Primary : hovered ? Chrome.Blend(Colors.Border, Colors.Primary, 0.6) : Colors.Border;
        Chrome.DrawRoundedBorder(g, drawBounds, border, radius, selected ? 2f : 1f);

        if (ReferenceEquals(item, _current) && Focused)
        {
            using var path = Chrome.RoundedRect(Rectangle.Inflate(drawBounds, -S(3), -S(3)), radius);
            using var pen = new Pen(Colors.FocusRing) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
            g.DrawPath(pen, path);
        }

        var pad = S(14);
        var accent = format.Accent ?? Colors.Primary;
        var avatar = new Rectangle(b.X + pad, b.Y + pad, S(38), S(38));
        var drawAvatar = MirrorInView(avatar);
        if (format.Image is { } image) g.DrawImage(image, drawAvatar);
        else
        {
            Chrome.FillRounded(g, drawAvatar, Colors.HighContrast ? Colors.Header : Chrome.Blend(Colors.Surface, accent, 0.2), avatar.Width / 2);
            var initial = format.Title.Length > 0 ? format.Title[..1].ToUpper(CultureInfo.CurrentCulture) : "?";
            Chrome.DrawText(g, initial, BoldFont, drawAvatar, Colors.HighContrast ? Colors.Text : accent, ContentAlignment.MiddleCenter);
        }

        var textX = avatar.Right + S(10);
        var rightEdge = b.Right - pad - (_checkBoxes ? S(26) : 0);
        var badgeWidth = 0;
        if (format.Badge.Length > 0)
        {
            badgeWidth = Math.Min(S(110), Chrome.MeasureText(format.Badge, Font) + S(18));
            var badge = new Rectangle(rightEdge - badgeWidth, b.Y + pad + S(2), badgeWidth, S(22));
            var drawBadge = MirrorInView(badge);
            Chrome.FillRounded(g, drawBadge, Colors.HighContrast ? Colors.Header : Chrome.Blend(Colors.Surface, accent, 0.18), badge.Height / 2);
            Chrome.DrawText(g, format.Badge, Font, drawBadge, Colors.HighContrast ? Colors.Text : accent, ContentAlignment.MiddleCenter);
            badgeWidth += S(8);
        }

        var titleBounds = new Rectangle(textX, avatar.Y - S(1), Math.Max(0, rightEdge - textX - badgeWidth), S(20));
        DrawText(g, format.Title, BoldFont, titleBounds, Colors.Text);
        DrawText(g, format.Subtitle, Font, new Rectangle(textX, titleBounds.Bottom, Math.Max(0, rightEdge - textX), S(18)), Colors.Muted);

        if (_checkBoxes)
        {
            var box = new Rectangle(b.Right - pad - S(16), b.Y + pad + S(3), S(16), S(16));
            Chrome.DrawCheckBox(g, Colors, MirrorInView(box), _checked.Contains(item) ? CheckState.Checked : CheckState.Unchecked, Enabled, hovered);
        }

        var y = avatar.Bottom + S(10);
        var rule = MirrorInView(new Rectangle(b.X + pad, y, b.Width - pad * 2, 0));
        using (var pen = new Pen(Chrome.Blend(Colors.Surface, Colors.Border, 0.7))) g.DrawLine(pen, rule.X, y, rule.Right, y);
        y += S(8);
        var lineHeight = S(22);
        foreach (var field in _fields)
        {
            if (y + lineHeight > b.Bottom - S(6)) break;
            var captionWidth = Math.Min((b.Width - pad * 2) * 2 / 5, S(110));
            DrawText(g, field.Caption, Font, new Rectangle(b.X + pad, y, captionWidth, lineHeight), Colors.Muted);
            DrawText(g, FieldText(item, field), Font, new Rectangle(b.X + pad + captionWidth, y, Math.Max(0, b.Width - pad * 2 - captionWidth), lineHeight), Colors.Text);
            y += lineHeight;
        }
    }

    // ---- mouse and keyboard ---------------------------------------------------------------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var item = CardAt(e.Location);
        if (!ReferenceEquals(item, _hot))
        {
            _hot = item;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hot is not null)
        {
            _hot = null;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (!Enabled) return;
        EnsureCurrent();
        var entry = HitTest(e.Location);
        if (entry is null) return;
        if (entry.Item is null)
        {
            _currentGroup = entry.Group ?? string.Empty;
            _current = null;
            ToggleGroup(_currentGroup);
            return;
        }

        var b = ToControl(entry.Bounds);
        if (_checkBoxes && e.Button == MouseButtons.Left && Rectangle.Inflate(new Rectangle(b.Right - S(14) - S(16), b.Y + S(17), S(16), S(16)), S(5), S(5)).Contains(Logical(e.Location)))
        {
            SetChecked(entry.Item, !_checked.Contains(entry.Item));
            _current = entry.Item;
            return;
        }

        if (e.Button == MouseButtons.Right && _selected.Contains(entry.Item)) return;
        Apply(entry.Item, (ModifierKeys & Keys.Shift) == Keys.Shift, (ModifierKeys & Keys.Control) == Keys.Control);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left && CardAt(e.Location) is { } item) CardActivate?.Invoke(this, item);
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End or Keys.Enter or Keys.Space
        || base.IsInputKey(keyData);

    private int CurrentEntryIndex()
    {
        if (_currentGroup is not null)
        {
            var group = _groups.FirstOrDefault(g => g.Name == _currentGroup);
            return group is null ? -1 : group.EntryStart;
        }

        var order = _current is null ? -1 : OrderIndexOf(_current);
        return order < 0 ? -1 : EntryIndexOfOrder(order);
    }

    private void FocusEntry(int index)
    {
        var entry = EntryAt(index);
        if (entry.Item is not null)
        {
            Apply(entry.Item, false, false);
            return;
        }

        _currentGroup = entry.Group ?? string.Empty;
        _current = null;
        EnsureVisible(new Rectangle(entry.Bounds.X, entry.Bounds.Y - S(4), 1, entry.Bounds.Height + S(8)));
        Invalidate();
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Focus, index);
    }

    private bool HandleGroupNavigation(KeyEventArgs e)
    {
        if (_groupField.Length == 0 || _entryCount == 0) return false;
        var key = Rtl.FlipArrow(e.KeyCode, IsRtl);
        var index = CurrentEntryIndex();
        if (index < 0)
        {
            if (key != Keys.Down) return false;
            FocusEntry(0);
            return true;
        }

        var entry = EntryAt(index);
        if (entry.Item is null)
        {
            var group = entry.Group ?? string.Empty;
            switch (key)
            {
                case Keys.Down when index + 1 < _entryCount: FocusEntry(index + 1); return true;
                case Keys.Up when index > 0: FocusEntry(index - 1); return true;
                case Keys.Left when !entry.Collapsed: ToggleGroup(group); return true;
                case Keys.Right when entry.Collapsed: ToggleGroup(group); return true;
                case Keys.Right when index + 1 < _entryCount && EntryAt(index + 1).Item is not null: FocusEntry(index + 1); return true;
                case Keys.Enter or Keys.Space: ToggleGroup(group); return true;
                case Keys.Home: FocusEntry(0); return true;
                case Keys.End: FocusEntry(_entryCount - 1); return true;
                case Keys.Down or Keys.Up or Keys.Left or Keys.Right: return true;
                default: return false;
            }
        }

        if (key is not (Keys.Up or Keys.Down)) return false;
        var block = _groups[GroupIndexByEntry(index)];
        var header = block.EntryStart;
        var end = header + 1 + block.VisibleCount;

        var down = key == Keys.Down;
        var target = index + (down ? _columns : -_columns);
        if (down ? target < end : target > header)
        {
            Apply(_order[block.OrderStart + target - header - 1], e.Shift, false);
            return true;
        }

        if (down && end < _entryCount) FocusEntry(end);
        else if (!down) FocusEntry(header);
        else return false;
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        EnsureCurrent();
        if (HandleGroupNavigation(e))
        {
            e.Handled = true;
            return;
        }

        if (_order.Count == 0) return;
        var index = _current is null ? -1 : OrderIndexOf(_current);
        var perPage = Math.Max(1, ViewPort.Height / Math.Max(1, S(_cardHeight) + S(12))) * _columns;
        var target = Rtl.FlipArrow(e.KeyCode, IsRtl) switch
        {
            Keys.Right => index + 1,
            Keys.Left => index - 1,
            Keys.Down => index < 0 ? 0 : index + _columns,
            Keys.Up => index < 0 ? 0 : index - _columns,
            Keys.PageDown => Math.Max(0, index) + perPage,
            Keys.PageUp => Math.Max(0, index) - perPage,
            Keys.Home => 0,
            Keys.End => _order.Count - 1,
            _ => int.MinValue
        };

        if (target != int.MinValue)
        {
            Apply(_order[Math.Clamp(target, 0, _order.Count - 1)], e.Shift, false);
            e.Handled = true;
            return;
        }

        switch (e.KeyCode)
        {
            case Keys.Space when _current is not null:
                if (_checkBoxes) SetChecked(_current, !_checked.Contains(_current));
                else Apply(_current, false, true);
                e.Handled = true;
                break;
            case Keys.Enter when _current is not null:
                CardActivate?.Invoke(this, _current);
                e.Handled = true;
                break;
            case Keys.A when e.Control:
                SelectAll();
                e.Handled = true;
                break;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _dataSource is INotifyCollectionChanged notify) notify.CollectionChanged -= OnSourceChanged;
        base.Dispose(disposing);
    }
}
