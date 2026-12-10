using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using EnterpriseUI.Office;

namespace EnterpriseUI.WinForms;

/// <summary>An error value of a spreadsheet formula such as #DIV/0! or #REF!.</summary>
public readonly struct SpreadsheetError : IEquatable<SpreadsheetError>
{
    public SpreadsheetError(string code) => Code = code;
    public string Code { get; }
    public bool Equals(SpreadsheetError other) => string.Equals(Code, other.Code, StringComparison.Ordinal);
    public override bool Equals(object? obj) => obj is SpreadsheetError other && Equals(other);
    public override int GetHashCode() => Code?.GetHashCode() ?? 0;
    public override string ToString() => Code;
    public static bool operator ==(SpreadsheetError left, SpreadsheetError right) => left.Equals(right);
    public static bool operator !=(SpreadsheetError left, SpreadsheetError right) => !left.Equals(right);

    public static SpreadsheetError DivideByZero => new("#DIV/0!");
    public static SpreadsheetError Value => new("#VALUE!");
    public static SpreadsheetError Name => new("#NAME?");
    public static SpreadsheetError Reference => new("#REF!");
    public static SpreadsheetError Cycle => new("#CYCLE!");
    public static SpreadsheetError Syntax => new("#ERROR!");
}

/// <summary>Cell addresses: "A1", "AA10", and conversion to zero-based column and row numbers.</summary>
public static class SpreadsheetAddress
{
    public static string ColumnName(int column)
    {
        var name = new StringBuilder();
        for (var n = column + 1; n > 0; n = (n - 1) / 26) name.Insert(0, (char)('A' + (n - 1) % 26));
        return name.ToString();
    }

    public static string Format(int column, int row) => ColumnName(column) + (row + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>Parses "B7" to column 1, row 6.</summary>
    public static bool TryParse(string? address, out int column, out int row)
    {
        column = row = -1;
        if (string.IsNullOrEmpty(address)) return false;
        var i = 0;
        var value = 0;
        while (i < address!.Length && char.IsLetter(address[i]) && address[i] < 128)
        {
            value = value * 26 + (char.ToUpperInvariant(address[i]) - 'A' + 1);
            i++;
            if (i > 3) return false;
        }

        if (i == 0 || i == address.Length || !int.TryParse(address.Substring(i), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 1) return false;
        column = value - 1;
        row = number - 1;
        return true;
    }
}

/// <summary>
/// Evaluates the formulas of a worksheet: numbers, text, cell references and ranges, + - * / ^ &amp; and comparisons,
/// and the functions SUM, AVERAGE, MIN, MAX, COUNT, COUNTA, IF, AND, OR, NOT, ABS, ROUND, INT, SQRT, POWER, MOD, LEN, UPPER, LOWER, TRIM, CONCAT and TODAY.
/// </summary>
public sealed class SpreadsheetFormulaEngine
{
    private readonly SpreadsheetWorksheet _sheet;
    private readonly Dictionary<string, object?> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _active = new(StringComparer.OrdinalIgnoreCase);

    public SpreadsheetFormulaEngine(SpreadsheetWorksheet sheet) => _sheet = sheet ?? throw new ArgumentNullException(nameof(sheet));

    /// <summary>Forgets calculated values; call after any cell changed.</summary>
    public void Invalidate() => _cache.Clear();

    /// <summary>The calculated value of a cell: a double, string, bool, <see cref="SpreadsheetError"/> or null when empty.</summary>
    public object? Evaluate(string address)
    {
        address = address.ToUpperInvariant();
        if (_cache.TryGetValue(address, out var cached)) return cached;
        if (!_sheet.Cells.TryGetValue(address, out var cell)) return null;
        if (string.IsNullOrEmpty(cell.Formula)) return cell.Value;
        if (!_active.Add(address)) return SpreadsheetError.Cycle;
        try
        {
            var value = Evaluate(cell.Formula!, address);
            _cache[address] = value;
            return value;
        }
        finally { _active.Remove(address); }
    }

    /// <summary>Evaluates a formula text (without the leading "=").</summary>
    public object? Evaluate(string formula, string? owner = null)
    {
        _ = owner;
        try
        {
            var parser = new Parser(this, formula);
            var result = parser.ParseAll();
            return result is List<object?> range ? (range.Count > 0 ? range[0] : null) : result;
        }
        catch (FormatException) { return SpreadsheetError.Syntax; }
        catch (InvalidOperationException) { return SpreadsheetError.Value; }
    }

    private static double? Number(object? value, out SpreadsheetError? error)
    {
        error = null;
        switch (value)
        {
            case null: return 0;
            case double d: return d;
            case int i: return i;
            case decimal m: return (double)m;
            case bool b: return b ? 1 : 0;
            case SpreadsheetError e: error = e; return null;
            case string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed): return parsed;
            case string s when s.Length == 0: return 0;
            default: error = SpreadsheetError.Value; return null;
        }
    }

    private static string Text(object? value) => value switch
    {
        null => string.Empty,
        bool b => b ? "TRUE" : "FALSE",
        double d => d.ToString("G15", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
    };

    private static bool Truth(object? value) => value switch
    {
        bool b => b,
        double d => d != 0,
        string s => s.Length > 0 && !string.Equals(s, "FALSE", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    private sealed class Parser
    {
        private readonly SpreadsheetFormulaEngine _engine;
        private readonly string _text;
        private int _pos;

        public Parser(SpreadsheetFormulaEngine engine, string text) { _engine = engine; _text = text; }

        public object? ParseAll()
        {
            var value = Comparison();
            SkipSpace();
            if (_pos < _text.Length) throw new FormatException("Unexpected character.");
            return value;
        }

        private void SkipSpace() { while (_pos < _text.Length && char.IsWhiteSpace(_text[_pos])) _pos++; }
        private char Peek() { SkipSpace(); return _pos < _text.Length ? _text[_pos] : '\0'; }
        private bool Match(string token)
        {
            SkipSpace();
            if (string.CompareOrdinal(_text, _pos, token, 0, token.Length) != 0) return false;
            _pos += token.Length;
            return true;
        }

        private object? Comparison()
        {
            var left = Concat();
            while (true)
            {
                string? op = null;
                foreach (var candidate in new[] { "<=", ">=", "<>", "=", "<", ">" })
                    if (Match(candidate)) { op = candidate; break; }
                if (op is null) return left;
                var right = Concat();
                left = Compare(left, right, op);
            }
        }

        private static object Compare(object? a, object? b, string op)
        {
            if (a is SpreadsheetError ea) return ea;
            if (b is SpreadsheetError eb) return eb;
            int cmp;
            if (a is string || b is string) cmp = string.Compare(Text(a), Text(b), StringComparison.OrdinalIgnoreCase);
            else cmp = (Number(a, out _) ?? 0).CompareTo(Number(b, out _) ?? 0);
            return op switch { "=" => cmp == 0, "<>" => cmp != 0, "<" => cmp < 0, ">" => cmp > 0, "<=" => cmp <= 0, _ => cmp >= 0 };
        }

        private object? Concat()
        {
            var left = Additive();
            while (Peek() == '&')
            {
                _pos++;
                var right = Additive();
                if (left is SpreadsheetError ea) return ea;
                if (right is SpreadsheetError eb) return eb;
                left = Text(left) + Text(right);
            }

            return left;
        }

        private object? Additive()
        {
            var left = Multiplicative();
            while (Peek() is '+' or '-')
            {
                var op = _text[_pos++];
                var right = Multiplicative();
                left = Arithmetic(left, right, op);
            }

            return left;
        }

        private object? Multiplicative()
        {
            var left = Power();
            while (Peek() is '*' or '/')
            {
                var op = _text[_pos++];
                var right = Power();
                left = Arithmetic(left, right, op);
            }

            return left;
        }

        private object? Power()
        {
            var left = Unary();
            while (Peek() == '^')
            {
                _pos++;
                left = Arithmetic(left, Unary(), '^');
            }

            return left;
        }

        private static object? Arithmetic(object? a, object? b, char op)
        {
            var x = Number(a, out var ea);
            var y = Number(b, out var eb);
            if (ea is { } e1) return e1;
            if (eb is { } e2) return e2;
            return op switch
            {
                '+' => x + y,
                '-' => x - y,
                '*' => x * y,
                '/' => y == 0 ? SpreadsheetError.DivideByZero : x / y,
                _ => Math.Pow(x!.Value, y!.Value)
            };
        }

        private object? Unary()
        {
            switch (Peek())
            {
                case '-':
                    _pos++;
                    var value = Unary();
                    var number = Number(value, out var error);
                    return error is { } e ? e : -number;
                case '+':
                    _pos++;
                    return Unary();
            }

            var primary = Primary();
            if (Peek() == '%')
            {
                _pos++;
                var n = Number(primary, out var err);
                return err is { } pe ? pe : n / 100;
            }

            return primary;
        }

        private object? Primary()
        {
            var c = Peek();
            if (c == '(')
            {
                _pos++;
                var inner = Comparison();
                if (Peek() != ')') throw new FormatException("Missing )");
                _pos++;
                return inner;
            }

            if (c == '"')
            {
                _pos++;
                var text = new StringBuilder();
                while (_pos < _text.Length)
                {
                    if (_text[_pos] == '"')
                    {
                        if (_pos + 1 < _text.Length && _text[_pos + 1] == '"') { text.Append('"'); _pos += 2; continue; }
                        _pos++;
                        return text.ToString();
                    }

                    text.Append(_text[_pos++]);
                }

                throw new FormatException("Unterminated string.");
            }

            if (char.IsDigit(c) || c == '.')
            {
                var start = _pos;
                while (_pos < _text.Length && (char.IsDigit(_text[_pos]) || _text[_pos] == '.')) _pos++;
                if (_pos < _text.Length && (_text[_pos] is 'e' or 'E') && _pos + 1 < _text.Length && (char.IsDigit(_text[_pos + 1]) || _text[_pos + 1] is '+' or '-'))
                {
                    _pos += 2;
                    while (_pos < _text.Length && char.IsDigit(_text[_pos])) _pos++;
                }

                return double.TryParse(_text.AsSpan(start, _pos - start).ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : throw new FormatException("Bad number.");
            }

            if (char.IsLetter(c) || c == '_' || c == '$')
            {
                var start = _pos;
                while (_pos < _text.Length && (char.IsLetterOrDigit(_text[_pos]) || _text[_pos] is '_' or '.' or '$')) _pos++;
                var name = _text.Substring(start, _pos - start).Replace("$", string.Empty, StringComparison.Ordinal);
                if (Peek() == '(')
                {
                    _pos++;
                    var args = new List<object?>();
                    if (Peek() != ')')
                    {
                        do { args.Add(Comparison()); }
                        while (Match(",") || Match(";"));
                    }

                    if (Peek() != ')') throw new FormatException("Missing )");
                    _pos++;
                    return Call(name.ToUpperInvariant(), args);
                }

                if (name.Equals("TRUE", StringComparison.OrdinalIgnoreCase)) return true;
                if (name.Equals("FALSE", StringComparison.OrdinalIgnoreCase)) return false;
                if (!SpreadsheetAddress.TryParse(name, out var column, out var row)) return SpreadsheetError.Name;
                if (Peek() == ':')
                {
                    _pos++;
                    SkipSpace();
                    var second = _pos;
                    while (_pos < _text.Length && (char.IsLetterOrDigit(_text[_pos]) || _text[_pos] == '$')) _pos++;
                    var other = _text.Substring(second, _pos - second).Replace("$", string.Empty, StringComparison.Ordinal);
                    if (!SpreadsheetAddress.TryParse(other, out var column2, out var row2)) return SpreadsheetError.Reference;
                    return ExpandRange(Math.Min(column, column2), Math.Min(row, row2), Math.Max(column, column2), Math.Max(row, row2));
                }

                return _engine.Evaluate(SpreadsheetAddress.Format(column, row));
            }

            throw new FormatException("Unexpected token.");
        }

        private List<object?> ExpandRange(int c1, int r1, int c2, int r2)
        {
            var values = new List<object?>();
            if ((long)(c2 - c1 + 1) * (r2 - r1 + 1) > 100000) return new List<object?> { SpreadsheetError.Reference };
            for (var r = r1; r <= r2; r++)
                for (var c = c1; c <= c2; c++) values.Add(_engine.Evaluate(SpreadsheetAddress.Format(c, r)));
            return values;
        }

        private static IEnumerable<object?> Flatten(IEnumerable<object?> args) => args.SelectMany(a => a is List<object?> list ? list : new List<object?> { a });

        private static object? Call(string function, List<object?> args)
        {
            var flat = Flatten(args).ToList();
            if (flat.OfType<SpreadsheetError>().FirstOrDefault() is { Code: not null } firstError && function is not ("IF" or "AND" or "OR" or "COUNTA")) return firstError;
            var numbers = flat.Where(v => v is double or int or decimal).Select(v => Convert.ToDouble(v, CultureInfo.InvariantCulture)).ToList();
            switch (function)
            {
                case "SUM": return numbers.Sum();
                case "AVERAGE": return numbers.Count == 0 ? SpreadsheetError.DivideByZero : numbers.Average();
                case "MIN": return numbers.Count == 0 ? 0d : numbers.Min();
                case "MAX": return numbers.Count == 0 ? 0d : numbers.Max();
                case "COUNT": return (double)numbers.Count;
                case "COUNTA": return (double)flat.Count(v => v is not null && !(v is string s && s.Length == 0));
                case "IF":
                    if (args.Count < 2) return SpreadsheetError.Value;
                    if (args[0] is SpreadsheetError ce) return ce;
                    return Truth(args[0]) ? args[1] : args.Count > 2 ? args[2] : false;
                case "AND": return flat.Count > 0 && flat.All(Truth);
                case "OR": return flat.Any(Truth);
                case "NOT": return args.Count == 1 ? !Truth(args[0]) : SpreadsheetError.Value;
                case "ABS": return Unary(args, Math.Abs);
                case "INT": return Unary(args, Math.Floor);
                case "SQRT": return Unary(args, d => d < 0 ? double.NaN : Math.Sqrt(d)) is double r && double.IsNaN(r) ? SpreadsheetError.Value : Unary(args, Math.Sqrt);
                case "ROUND":
                {
                    if (args.Count is < 1 or > 2) return SpreadsheetError.Value;
                    var value = Number(args[0], out var e1);
                    var digits = args.Count == 2 ? Number(args[1], out var e2) : 0;
                    if (e1 is { } x) return x;
                    return Math.Round(value!.Value, (int)Math.Max(0, Math.Min(15, digits ?? 0)), MidpointRounding.AwayFromZero);
                }
                case "POWER":
                    if (args.Count != 2) return SpreadsheetError.Value;
                    return Arithmetic(args[0], args[1], '^');
                case "MOD":
                {
                    if (args.Count != 2) return SpreadsheetError.Value;
                    var a = Number(args[0], out var e1);
                    var b = Number(args[1], out var e2);
                    if (e1 is { } x) return x;
                    if (e2 is { } y) return y;
                    return b == 0 ? SpreadsheetError.DivideByZero : a - b * Math.Floor(a!.Value / b!.Value);
                }
                case "LEN": return args.Count == 1 ? Text(args[0]).Length : SpreadsheetError.Value;
                case "UPPER": return args.Count == 1 ? Text(args[0]).ToUpperInvariant() : SpreadsheetError.Value;
                case "LOWER": return args.Count == 1 ? Text(args[0]).ToLowerInvariant() : SpreadsheetError.Value;
                case "TRIM": return args.Count == 1 ? Text(args[0]).Trim() : SpreadsheetError.Value;
                case "CONCAT": return string.Concat(flat.Select(Text));
                case "TODAY": return DateTime.Today.ToOADate();
                default: return SpreadsheetError.Name;
            }
        }

        private static object? Unary(List<object?> args, Func<double, double> function)
        {
            if (args.Count != 1) return SpreadsheetError.Value;
            var value = Number(args[0], out var error);
            return error is { } e ? e : function(value!.Value);
        }
    }
}
