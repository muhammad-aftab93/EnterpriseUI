using System.Globalization;

namespace EnterpriseUI.Editors.Industrial;

/// <summary>Why an edit of a <see cref="ValueFieldModel"/> was accepted or turned down.</summary>
public enum ValueFieldResult { Accepted, Clamped, Rejected, Unchanged }

/// <summary>
/// Numeric entry with a range, precision, undo and a reference value that marks the field as modified.
/// Text is parsed with the current culture; values outside the range are clamped or rejected.
/// </summary>
public sealed class ValueFieldModel
{
    private double _value;
    private double? _reference;
    private double _undo;
    private double _min;
    private double _max;

    public double Minimum
    {
        get => _min;
        set { _min = value; if (_max < _min) _max = _min; }
    }

    public double Maximum
    {
        get => _max;
        set { _max = value; if (_min > _max) _min = _max; }
    }

    /// <summary>Digits after the decimal point; 0 gives integers.</summary>
    public int Precision { get; set; }

    /// <summary>Arrow-key step; 0 uses one unit of the last digit (10^-precision).</summary>
    public double Step { get; set; }

    /// <summary>Out-of-range input snaps to the limit; when false it is rejected and the old value stays.</summary>
    public bool ClampToRange { get; set; } = true;

    /// <summary>The range limits are only enforced when the maximum is greater than the minimum.</summary>
    public bool HasRange => Maximum > Minimum;

    public double Value => _value;

    /// <summary>Value the field returns to on Escape (the value at the start of the current edit).</summary>
    public double UndoValue => _undo;

    /// <summary>Value that counts as unmodified; <see langword="null"/> means no reference, so the field is never modified.</summary>
    public double? Reference
    {
        get => _reference;
        set => _reference = value;
    }

    public bool IsModified => _reference is { } r && Math.Abs(_value - r) > Tolerance;

    private double Tolerance => Math.Pow(10, -Precision) / 2;

    public double EffectiveStep => Step > 0 ? Step : Math.Pow(10, -Precision);

    /// <summary>Sets the value in code (no undo checkpoint, no clamping messages).</summary>
    public void SetValue(double value, bool asReference = false)
    {
        _value = Normalize(value);
        _undo = _value;
        if (asReference) _reference = _value;
    }

    public string Format(double value) => Normalize(value).ToString("F" + Math.Max(0, Precision), CultureInfo.CurrentCulture);

    public string Text => Format(_value);

    /// <summary>Starts an edit: the current value becomes the undo value.</summary>
    public void BeginEdit() => _undo = _value;

    /// <summary>Restores the value from before the edit.</summary>
    public double Undo()
    {
        _value = _undo;
        return _value;
    }

    /// <summary>Parses and applies text. Accepts decimal commas and points of the current culture and the invariant culture.</summary>
    public ValueFieldResult TryCommit(string? text, out double value)
    {
        value = _value;
        if (!TryParse(text, out var parsed)) return ValueFieldResult.Rejected;
        var clamped = false;
        if (HasRange && (parsed < Minimum || parsed > Maximum))
        {
            if (!ClampToRange) return ValueFieldResult.Rejected;
            parsed = Math.Clamp(parsed, Minimum, Maximum);
            clamped = true;
        }

        parsed = Normalize(parsed);
        if (Math.Abs(parsed - _value) < 1e-12)
        {
            value = _value;
            return clamped ? ValueFieldResult.Clamped : ValueFieldResult.Unchanged;
        }

        _undo = _value;
        _value = parsed;
        value = parsed;
        return clamped ? ValueFieldResult.Clamped : ValueFieldResult.Accepted;
    }

    /// <summary>Adds steps (arrow keys, wheel, trackball) and returns the new value.</summary>
    public double Nudge(int steps, bool fast = false)
    {
        var delta = steps * EffectiveStep * (fast ? 10 : 1);
        var next = _value + delta;
        if (HasRange) next = Math.Clamp(next, Minimum, Maximum);
        _undo = _value;
        _value = Normalize(next);
        return _value;
    }

    /// <summary>Converts a vertical drag distance in pixels (positive = upward) into steps: one step per 10 px, ten times as many beyond 25 px.</summary>
    public static int GrabSteps(double pixels, out bool fast)
    {
        fast = Math.Abs(pixels) >= 25;
        return (int)Math.Truncate(pixels / 10);
    }

    public static bool TryParse(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var trimmed = text!.Trim();
        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
            || double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private double Normalize(double value) => Math.Round(value, Math.Max(0, Math.Min(Precision, 12)), MidpointRounding.AwayFromZero);
}

/// <summary>Remaining-time bar: a countdown number above a column of blocks that turns to the alarm colour near the end.</summary>
public sealed class CountdownBarModel
{
    private int _seconds = 66;

    public int BlockCount { get; set; } = 30;
    public int SecondsPerBlock { get; set; } = 2;
    public int AlarmSeconds { get; set; } = 20;

    public int Seconds
    {
        get => _seconds;
        set => _seconds = Math.Max(0, value);
    }

    public bool IsAlarm => _seconds <= AlarmSeconds;

    /// <summary>Blocks that are lit: one per <see cref="SecondsPerBlock"/> remaining, limited to <see cref="BlockCount"/>.</summary>
    public int LitBlocks => Math.Clamp((int)Math.Ceiling(_seconds / (double)Math.Max(1, SecondsPerBlock)), 0, Math.Max(0, BlockCount));
}

/// <summary>Maps values to positions on a vertical colour scale between the limits that are shown.</summary>
public static class PaletteScaleMath
{
    /// <summary>Fraction from the bottom (0) to the top (1) of the scale; values outside the shown range are clamped.</summary>
    public static double Fraction(double value, double shownMinimum, double shownMaximum)
    {
        var range = shownMaximum - shownMinimum;
        return range <= 0 ? 0 : Math.Clamp((value - shownMinimum) / range, 0, 1);
    }

    /// <summary>Evenly spaced label values from minimum to maximum, including both ends.</summary>
    public static IReadOnlyList<double> Labels(double minimum, double maximum, int count)
    {
        count = Math.Max(2, count);
        var list = new List<double>(count);
        for (var i = 0; i < count; i++) list.Add(Math.Round(minimum + (maximum - minimum) * i / (count - 1), 2));
        return list;
    }
}

/// <summary>Layout of rollers (evenly spaced bars) along an axis, in the range 0..1.</summary>
public static class RollerLayout
{
    /// <summary>Start and size of each roller along the axis. <paramref name="gap"/> of zero derives the gap from the width (0.66 times the roller width).</summary>
    public static IReadOnlyList<(double Start, double Size)> Rollers(double rollerWidth, double gap)
    {
        rollerWidth = Math.Clamp(rollerWidth, 0.005, 0.5);
        if (gap <= 0) gap = rollerWidth * 0.66;
        var list = new List<(double, double)>();
        for (var position = gap / 2; position + rollerWidth <= 1 + 1e-9; position += rollerWidth + gap) list.Add((position, rollerWidth));
        return list;
    }
}

public enum TimeFilterSpan { Day, Week, Month, Year, Custom }

/// <summary>How finely a time range should be broken down for display.</summary>
public enum TimeGranularity { Hours, Days, Months }

public enum TimeFilterUnit { Hours, Days, Months }

/// <summary>Navigates a time window by day, week (Monday start), month, year or a custom span; never into the future.</summary>
public sealed class TimeFilterModel
{
    private DateTime _now;
    private DateTime _start;
    private DateTime _end;

    public TimeFilterModel(DateTime now, TimeFilterSpan span = TimeFilterSpan.Day)
    {
        _now = now;
        Span = span;
        Reset(now);
    }

    public TimeFilterSpan Span { get; private set; }
    public DateTime RangeStart => _start;

    /// <summary>End of the window: the end of the interval minus two milliseconds.</summary>
    public DateTime RangeEnd => _end;

    /// <summary>Length of a custom window.</summary>
    public TimeSpan CustomLength { get; private set; } = TimeSpan.FromDays(1);

    /// <summary>Earliest start that can be navigated to; <see langword="null"/> means unlimited.</summary>
    public DateTime? StartLimit { get; set; }

    public bool CanGoBack => StartLimit is null || _start > StartLimit.Value;
    public bool CanGoForward => NextStart() <= _now;

    public event EventHandler? Changed;

    public void SetCurrentTime(DateTime now)
    {
        _now = now;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetSpan(TimeFilterSpan span)
    {
        Span = span;
        Reset(_now);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Selects a custom window starting at <paramref name="start"/>.</summary>
    public void SetCustom(DateTime start, TimeSpan length)
    {
        if (length <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(length));
        Span = TimeFilterSpan.Custom;
        CustomLength = length;
        _start = start;
        _end = start + length - TimeSpan.FromMilliseconds(2);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool Back()
    {
        if (!CanGoBack) return false;
        Move(-1);
        return true;
    }

    public bool Forward()
    {
        if (!CanGoForward) return false;
        Move(1);
        return true;
    }

    public TimeGranularity Granularity => (_end - _start).TotalDays switch
    {
        > 59 => TimeGranularity.Months,
        > 2 => TimeGranularity.Days,
        _ => TimeGranularity.Hours
    };

    public static DateTime StartOfWeek(DateTime date)
    {
        var diff = ((int)date.DayOfWeek + 6) % 7;
        return date.Date.AddDays(-diff);
    }

    /// <summary>Length of a custom window of <paramref name="amount"/> units from <paramref name="start"/>. Whole months follow the calendar; a fractional month adds the fraction times 28 days.</summary>
    public static TimeSpan LengthFor(DateTime start, double amount, TimeFilterUnit unit)
    {
        amount = Math.Max(0, amount);
        switch (unit)
        {
            case TimeFilterUnit.Hours:
                return TimeSpan.FromHours(amount);
            case TimeFilterUnit.Days:
                return TimeSpan.FromDays(amount);
            default:
                var whole = (int)Math.Floor(amount);
                var end = start.AddMonths(whole);
                return end - start + TimeSpan.FromDays((amount - whole) * 28);
        }
    }

    private void Reset(DateTime reference)
    {
        _start = StartOf(reference, Span);
        _end = EndOf(_start);
    }

    private DateTime StartOf(DateTime date, TimeFilterSpan span) => span switch
    {
        TimeFilterSpan.Week => StartOfWeek(date),
        TimeFilterSpan.Month => new DateTime(date.Year, date.Month, 1),
        TimeFilterSpan.Year => new DateTime(date.Year, 1, 1),
        TimeFilterSpan.Custom => date - CustomLength + TimeSpan.FromMilliseconds(2),
        _ => date.Date
    };

    private DateTime IntervalEnd(DateTime start) => Span switch
    {
        TimeFilterSpan.Week => start.AddDays(7),
        TimeFilterSpan.Month => start.AddMonths(1),
        TimeFilterSpan.Year => start.AddYears(1),
        TimeFilterSpan.Custom => start + CustomLength,
        _ => start.AddDays(1)
    };

    private DateTime EndOf(DateTime start) => IntervalEnd(start) - TimeSpan.FromMilliseconds(2);

    private DateTime NextStart() => IntervalEnd(_start);

    private void Move(int direction)
    {
        _start = direction > 0 ? NextStart() : Span switch
        {
            TimeFilterSpan.Week => _start.AddDays(-7),
            TimeFilterSpan.Month => _start.AddMonths(-1),
            TimeFilterSpan.Year => _start.AddYears(-1),
            TimeFilterSpan.Custom => _start - CustomLength,
            _ => _start.AddDays(-1)
        };
        _end = EndOf(_start);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>A list of choices with one selected item, keyboard navigation, first-letter search and a cancelable selection change.</summary>
public sealed class ItemSelectorModel
{
    private readonly List<string> _items = new();
    private int _selected = -1;

    public IReadOnlyList<string> Items => _items;

    public int SelectedIndex => _selected;
    public string? SelectedItem => _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

    /// <summary>Raised before the selection changes; set <see cref="ItemSelectingEventArgs.Cancel"/> to keep the old item.</summary>
    public event EventHandler<ItemSelectingEventArgs>? Selecting;

    public event EventHandler? Changed;

    public void SetItems(IEnumerable<string> items, int selected = 0)
    {
        _items.Clear();
        _items.AddRange(items);
        _selected = _items.Count == 0 ? -1 : Math.Clamp(selected, 0, _items.Count - 1);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool Select(int index)
    {
        if (index < 0 || index >= _items.Count || index == _selected) return false;
        var args = new ItemSelectingEventArgs(_selected, index);
        Selecting?.Invoke(this, args);
        if (args.Cancel) return false;
        _selected = index;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Move(int delta, bool wrap = false)
    {
        if (_items.Count == 0) return false;
        var target = _selected + delta;
        if (wrap) target = ((target % _items.Count) + _items.Count) % _items.Count;
        return Select(Math.Clamp(target, 0, _items.Count - 1));
    }

    /// <summary>Selects the next item that starts with the typed character, searching from the item after the current one.</summary>
    public bool SelectByPrefix(char c)
    {
        for (var offset = 1; offset <= _items.Count; offset++)
        {
            var i = (Math.Max(0, _selected) + offset) % _items.Count;
            if (_items[i].Length > 0 && char.ToUpperInvariant(_items[i][0]) == char.ToUpperInvariant(c)) return Select(i);
        }

        return false;
    }
}

public sealed class ItemSelectingEventArgs : EventArgs
{
    public ItemSelectingEventArgs(int oldIndex, int newIndex)
    {
        OldIndex = oldIndex;
        NewIndex = newIndex;
    }

    public int OldIndex { get; }
    public int NewIndex { get; }
    public bool Cancel { get; set; }
}

/// <summary>A ruler of numbers from the highest to the lowest value; the current value is centred and a target can be marked.</summary>
public sealed class ValueStripModel
{
    public double Minimum { get; set; } = -10;
    public double Maximum { get; set; } = 10;
    public double Step { get; set; } = 1;
    public bool ShowSign { get; set; } = true;

    public double Current { get; set; }
    public double? Target { get; set; }

    public int Count => Step <= 0 || Maximum < Minimum ? 0 : (int)Math.Floor((Maximum - Minimum) / Step + 1e-9) + 1;

    /// <summary>Value of the item at an index; index 0 is the highest value.</summary>
    public double ValueAt(int index) => Math.Round(Maximum - index * Step, 6);

    public int IndexOf(double value) => Count == 0 ? -1 : Math.Clamp((int)Math.Round((Maximum - value) / Step), 0, Count - 1);

    public double Snap(double value) => Count == 0 ? value : ValueAt(IndexOf(value));

    public string Format(double value)
    {
        var text = value.ToString("0.##", CultureInfo.CurrentCulture);
        return ShowSign && value > 0 ? "+" + text : text;
    }
}

public enum AlarmSeverity { Notification, Warning, Alarm }

/// <summary>One entry of an alarm queue.</summary>
public sealed record AlarmMessage(string Title, string Message, AlarmSeverity Severity, DateTime Timestamp, string Code = "");

/// <summary>A queue of messages that the operator steps through and acknowledges one by one.</summary>
public sealed class AlarmQueue
{
    private readonly List<AlarmMessage> _messages = new();
    private int _index;

    public IReadOnlyList<AlarmMessage> Messages => _messages;
    public int Count => _messages.Count;

    /// <summary>One-based position of the shown message; 0 when the queue is empty.</summary>
    public int Position => _messages.Count == 0 ? 0 : _index + 1;

    public AlarmMessage? Current => _index >= 0 && _index < _messages.Count ? _messages[_index] : null;

    public event EventHandler? Changed;
    public event EventHandler<AlarmMessage>? Acknowledged;

    public void Add(AlarmMessage message)
    {
        _messages.Add(message);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool MoveNext()
    {
        if (_index >= _messages.Count - 1) return false;
        _index++;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool MovePrevious()
    {
        if (_index <= 0) return false;
        _index--;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Removes the shown message and moves on to the next one.</summary>
    public AlarmMessage? Acknowledge()
    {
        var message = Current;
        if (message == null) return null;
        _messages.RemoveAt(_index);
        if (_index >= _messages.Count) _index = Math.Max(0, _messages.Count - 1);
        Acknowledged?.Invoke(this, message);
        Changed?.Invoke(this, EventArgs.Empty);
        return message;
    }

    /// <summary>The most severe message in the queue.</summary>
    public AlarmSeverity? HighestSeverity => _messages.Count == 0 ? null : _messages.Max(m => m.Severity);
}

/// <summary>Arranges a number of views in a grid: one to three sit in a single row, more fill a near-square grid.</summary>
public static class VisualizationLayout
{
    public static (int Rows, int Columns) For(int count)
    {
        if (count <= 0) return (0, 0);
        if (count <= 3) return (1, count);
        var columns = (int)Math.Ceiling(Math.Sqrt(count));
        return ((int)Math.Ceiling(count / (double)columns), columns);
    }
}
