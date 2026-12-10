using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using EnterpriseUI.Data;

namespace EnterpriseUI.Grids;

/// <summary>Compares selection keys: value equality for strings and value types, reference identity for row objects.</summary>
internal sealed class SelectionKeyComparer : IEqualityComparer<object>
{
    public static SelectionKeyComparer Instance { get; } = new();

    public new bool Equals(object? x, object? y) =>
        x != null && y != null && ((x is string || x.GetType().IsValueType) ? x.Equals(y) : ReferenceEquals(x, y));

    public int GetHashCode(object obj) =>
        obj is string || obj.GetType().IsValueType ? obj.GetHashCode() : RuntimeHelpers.GetHashCode(obj);
}

public partial class DataGrid<TItem>
{
    // Selection is kept by item identity so that it survives paging, sorting, filtering, grouping and reloads;
    // GridSelectionModel only holds the display rows of the current view and is rebuilt from this set after every load.
    private readonly Dictionary<object, TItem> _picked = new(SelectionKeyComparer.Instance);
    private int _selectionSync;
    private (object Key, int Column)? _pendingFocus;
    private (int Row, int Column)? _pendingClick;
    private int _lastSourceCount = -1;

    /// <summary>Keeps selected rows (and the focused row) across paging, sorting, filtering, grouping and refreshes. Applies to the row selection modes.</summary>
    public bool PersistSelection { get; set; } = true;

    /// <summary>Property path that identifies a row (for example "Id"). Needed when the data source returns new objects on every read, such as server paging; otherwise rows are matched by reference.</summary>
    public string? SelectionKeyField { get; set; }

    private bool IsRowSelectionMode => Selection.Mode is GridSelectionMode.SingleRow or GridSelectionMode.MultipleRows or GridSelectionMode.CheckboxRow;

    private bool Persists => PersistSelection && IsRowSelectionMode;

    private object PickKey(TItem item)
    {
        var field = SelectionKeyField;
        if (!string.IsNullOrEmpty(field))
        {
            var value = PropertyPath.GetValue(item, field);
            if (value != null) return value;
        }

        return item!;
    }

    private IEnumerable<(int Index, TItem Item)> LoadedDataRows()
    {
        if (IsMaterialized)
        {
            var offset = PageOffset;
            var count = TotalItemsCount;
            for (var i = 0; i < count; i++)
            {
                var row = _rows[offset + i];
                if (row.Kind == GridRowKind.Data) yield return (i, _materialized[row.A]);
            }

            yield break;
        }

        for (var i = 0; i < _window.Count; i++)
        {
            var item = _window[i];
            if (item != null) yield return (_windowStart + i, item);
        }
    }

    private (int Start, int End) LoadedRange() => IsMaterialized ? (0, TotalItemsCount) : (_windowStart, _windowStart + _window.Count);

    private void OnModelSelectionChanged()
    {
        if (_selectionSync == 0)
        {
            if (Persists) SyncPickedFromModel();
            else _picked.Clear();
        }

        NotifySelectionChanged();
    }

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedItem));
        OnPropertyChanged(nameof(SelectedItems));
        OnPropertyChanged(nameof(SelectedCount));
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SyncPickedFromModel()
    {
        if (Selection.LastChangeReplacedSelection) _picked.Clear();
        foreach (var (index, item) in LoadedDataRows())
        {
            var key = PickKey(item);
            if (Selection.IsRowSelected(index)) _picked[key] = item;
            else _picked.Remove(key);
        }
    }

    /// <summary>Rebuilds the selected display rows from the picked items; rows that are not loaded yet keep the model's own selection.</summary>
    private void ProjectPickedToModel()
    {
        if (!Persists || (_picked.Count == 0 && Selection.SelectedRows.Count == 0)) return;

        var (start, end) = LoadedRange();
        var rows = new List<int>();
        if (_picked.Count > 0)
        {
            foreach (var (index, item) in LoadedDataRows())
            {
                if (_picked.ContainsKey(PickKey(item))) rows.Add(index);
            }
        }

        foreach (var row in Selection.SelectedRows)
        {
            if (row < start || row >= end) rows.Add(row);
        }

        _selectionSync++;
        try { Selection.SetRows(rows, silent: true); }
        finally { _selectionSync--; }
    }

    /// <summary>Called when row indexes stop being valid (sort, filter, page, grouping, new source).</summary>
    private void ResetSelectionForViewChange(bool clearAll, bool keepFocus = true)
    {
        if (keepFocus) CaptureFocusKey();
        else _pendingFocus = null;
        if (clearAll || !Persists)
        {
            var hadPicked = _picked.Count > 0;
            var modelHadSelection = Selection.HasSelection;
            _picked.Clear();
            if (clearAll) _pendingFocus = null;
            Selection.Clear();
            if (hadPicked && !modelHadSelection) NotifySelectionChanged();
            return;
        }

        _selectionSync++;
        try { Selection.SetRows(Array.Empty<int>(), silent: true); }
        finally { _selectionSync--; }
    }

    private void CaptureFocusKey()
    {
        var row = Selection.FocusedRow;
        if (row < 0 || !TryGetItemAt(row, out var item)) return;
        _pendingFocus = (PickKey(item), Math.Max(0, Selection.FocusedColumn));
    }

    private void RestorePendingFocus()
    {
        if (_pendingFocus is not { } pending) return;
        _pendingFocus = null;
        foreach (var (index, item) in LoadedDataRows())
        {
            if (!SelectionKeyComparer.Instance.Equals(PickKey(item), pending.Key)) continue;
            Selection.SetFocus(index, pending.Column);
            return;
        }
    }

    /// <summary>Drops removed rows from the selection; the display rows are rebuilt when the reload completes.</summary>
    private void ForgetRemovedPicks(IEnumerable<TItem> removed)
    {
        if (!Persists)
        {
            Selection.Clear();
            return;
        }

        foreach (var item in removed)
        {
            if (item != null) _picked.Remove(PickKey(item));
        }

        _selectionSync++;
        try { Selection.SetRows(Array.Empty<int>(), silent: true); }
        finally { _selectionSync--; }
        NotifySelectionChanged();
    }

    /// <summary>After a reload from an in-memory list, forgets selected items that were removed from it.</summary>
    private void PruneRemovedPicks()
    {
        var current = (_dataSource as ICollection<TItem>)?.Count ?? -1;
        var changed = current != _lastSourceCount;
        _lastSourceCount = current;
        if (!changed || current < 0 || _picked.Count == 0) return;

        var live = new HashSet<object>(SelectionKeyComparer.Instance);
        foreach (var item in _dataSource!)
        {
            if (item != null) live.Add(PickKey(item));
        }

        var removed = false;
        foreach (var key in _picked.Keys.ToList())
        {
            if (live.Contains(key)) continue;
            _picked.Remove(key);
            removed = true;
        }

        if (!removed) return;
        ProjectPickedToModel();
        NotifySelectionChanged();
    }

    /// <summary>Number of selected rows across all pages.</summary>
    public int SelectedCount
    {
        get
        {
            if (!Persists) return Selection.SelectedRows.Count;
            var (start, end) = LoadedRange();
            var unresolved = Selection.SelectedRows.Count(r => r < start || r >= end);
            return _picked.Count + unresolved;
        }
    }

    /// <summary>True when rows are selected that are not part of the loaded page or window.</summary>
    public bool HasSelectionOffPage
    {
        get
        {
            if (!Persists || _picked.Count == 0) return false;
            var visible = 0;
            foreach (var (_, item) in LoadedDataRows())
            {
                if (_picked.ContainsKey(PickKey(item))) visible++;
            }

            return _picked.Count > visible;
        }
    }

    /// <summary>True when the item is selected, on any page.</summary>
    public bool IsSelected(TItem item)
    {
        if (item == null) return false;
        if (Persists) return _picked.ContainsKey(PickKey(item));
        var index = IndexOfItem(item);
        return index >= 0 && Selection.IsRowSelected(index);
    }

    /// <summary>Selects the given items wherever they are (also on pages that are not shown); <paramref name="append"/> keeps the current selection.</summary>
    public void SelectItems(IEnumerable<TItem> items, bool append = false)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (!Persists)
        {
            var first = !append;
            foreach (var item in items)
            {
                var index = IndexOfItem(item);
                if (index < 0) continue;
                Selection.Click(index, Math.Max(0, Selection.FocusedColumn), ctrl: !first);
                first = false;
            }

            return;
        }

        if (!append)
        {
            _picked.Clear();
            _selectionSync++;
            try { Selection.SetRows(Array.Empty<int>(), silent: true); }
            finally { _selectionSync--; }
        }

        foreach (var item in items)
        {
            if (item == null) continue;
            if (Selection.Mode == GridSelectionMode.SingleRow) _picked.Clear();
            _picked[PickKey(item)] = item;
        }

        ProjectPickedToModel();
        NotifySelectionChanged();
    }

    /// <summary>Clears the selection on every page.</summary>
    public void ClearSelectedItems()
    {
        var hadPicked = _picked.Count > 0;
        var modelHadSelection = Selection.HasSelection;
        _picked.Clear();
        Selection.Clear();
        if (hadPicked && !modelHadSelection) NotifySelectionChanged();
    }

    /// <summary>Selects every row of the current page (all loaded rows when paging is off), keeping rows selected on other pages.</summary>
    public void SelectPage()
    {
        if (Selection.Mode is GridSelectionMode.None or GridSelectionMode.SingleRow) return;
        Selection.SelectAll();
    }

    /// <summary>Deselects the rows of the current page, keeping rows selected on other pages; without paging it clears the whole selection.</summary>
    public void DeselectPage()
    {
        if (!Persists || !IsPaged)
        {
            ClearSelectedItems();
            return;
        }

        Selection.SetRows(Array.Empty<int>());
    }

    /// <summary>Select All as users expect it: the rows of the current page when paging is on, every record otherwise.</summary>
    public Task SelectAllAsync(CancellationToken cancellationToken = default)
    {
        if (Persists && !IsPaged && Selection.Mode != GridSelectionMode.SingleRow) return SelectAllRecordsAsync(cancellationToken);
        SelectPage();
        return Task.CompletedTask;
    }

    /// <summary>Selects every record that matches the current filters, across all pages.</summary>
    public async Task SelectAllRecordsAsync(CancellationToken cancellationToken = default)
    {
        if (!Persists || Selection.Mode == GridSelectionMode.SingleRow) return;

        var all = await ReadAllAsync(null, cancellationToken).ConfigureAwait(true);
        foreach (var item in all)
        {
            if (item != null) _picked[PickKey(item)] = item;
        }

        ProjectPickedToModel();
        NotifySelectionChanged();
    }

    /// <summary>Header checkbox state: true when every row of the page is selected, null when some are, false when none.</summary>
    public bool? PageSelectionState
    {
        get
        {
            if (!Persists)
            {
                var count = Selection.SelectedRows.Count;
                return count == 0 ? false : count >= TotalItemsCount ? true : null;
            }

            if (!IsPaged)
            {
                var count = SelectedCount;
                return count == 0 ? false : count >= TotalRecordCount ? true : null;
            }

            var rows = 0;
            var selected = 0;
            foreach (var (_, item) in LoadedDataRows())
            {
                rows++;
                if (_picked.ContainsKey(PickKey(item))) selected++;
            }

            return selected == 0 ? false : selected >= rows ? true : null;
        }
    }

    private List<TItem> ResolveSelectedItems()
    {
        var items = new List<TItem>(_picked.Count);
        var seen = new HashSet<object>(SelectionKeyComparer.Instance);
        foreach (var (index, item) in LoadedDataRows())
        {
            if (!Selection.IsRowSelected(index)) continue;
            if (seen.Add(PickKey(item))) items.Add(item);
        }

        foreach (var pair in _picked)
        {
            if (seen.Add(pair.Key)) items.Add(pair.Value);
        }

        return items;
    }
}
