using System;
using System.Collections.Generic;
using System.Text;

namespace EnterpriseUI.WinForms;

/// <summary>QR Code error-correction levels (ISO/IEC 18004).</summary>
internal enum QrErrorCorrection
{
    Low = 0,
    Medium = 1,
    Quartile = 2,
    High = 3
}

/// <summary>
/// ISO/IEC 18004 QR Code Model 2 encoder, versions 1-40. Numeric, alphanumeric and byte (UTF-8) modes are
/// selected automatically for the whole payload; the lowest mask penalty among the 8 masks wins.
/// </summary>
internal static class QrCodeEncoder
{
    /// <summary>Quiet zone required on each side, in modules.</summary>
    public const int QuietZoneModules = 4;

    private const int MinVersion = 1, MaxVersion = 40;
    private const string AlphanumericCharset = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";

    // Index = version (0 unused); rows are L, M, Q, H.
    private static readonly int[][] EccCodewordsPerBlock =
    {
        new[] { -1, 7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
        new[] { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28 },
        new[] { -1, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
        new[] { -1, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 }
    };

    private static readonly int[][] ErrorCorrectionBlocks =
    {
        new[] { -1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8, 8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25 },
        new[] { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49 },
        new[] { -1, 1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68 },
        new[] { -1, 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81 }
    };

    // Format-information level indicators for L, M, Q, H.
    private static readonly int[] FormatLevelBits = { 1, 0, 3, 2 };

    /// <summary>Encodes <paramref name="text"/> at error-correction level M; the matrix excludes the quiet zone (true = dark).</summary>
    public static bool TryEncode(string text, out bool[,]? matrix, out string? error) =>
        TryEncode(text, QrErrorCorrection.Medium, out matrix, out error);

    /// <summary>Encodes <paramref name="text"/> at the given error-correction level; the matrix excludes the quiet zone (true = dark).</summary>
    public static bool TryEncode(string text, QrErrorCorrection level, out bool[,]? matrix, out string? error)
    {
        matrix = null;
        if (string.IsNullOrEmpty(text))
        {
            error = "QR Code needs a non-empty payload.";
            return false;
        }

        if (!TryBuildDataCodewords(text, level, out var version, out var data, out error)) return false;
        var codewords = AddEccAndInterleave(data, version, level);
        matrix = BuildMatrix(codewords, version, level);
        return true;
    }

    /// <summary>Builds the padded data codewords (mode, count, payload, terminator, pad bytes 0xEC/0x11) for the smallest fitting version.</summary>
    internal static bool TryBuildDataCodewords(string text, QrErrorCorrection level, out int version, out byte[] data, out string? error)
    {
        version = 0;
        data = Array.Empty<byte>();

        int mode;
        int count;
        var payload = new List<bool>();
        if (IsNumeric(text))
        {
            mode = 1;
            count = text.Length;
            for (var i = 0; i < text.Length; i += 3)
            {
                var n = Math.Min(3, text.Length - i);
                var value = int.Parse(text.Substring(i, n), System.Globalization.CultureInfo.InvariantCulture);
                Append(payload, value, n * 3 + 1);
            }
        }
        else if (IsAlphanumeric(text))
        {
            mode = 2;
            count = text.Length;
            for (var i = 0; i + 1 < text.Length; i += 2)
            {
                Append(payload, AlphanumericCharset.IndexOf(text[i]) * 45 + AlphanumericCharset.IndexOf(text[i + 1]), 11);
            }

            if ((text.Length & 1) == 1) Append(payload, AlphanumericCharset.IndexOf(text[text.Length - 1]), 6);
        }
        else
        {
            mode = 4;
            var bytes = Encoding.UTF8.GetBytes(text);
            count = bytes.Length;
            foreach (var b in bytes) Append(payload, b, 8);
        }

        var modeIndicator = mode;
        for (var v = MinVersion; v <= MaxVersion; v++)
        {
            var capacityBits = NumDataCodewords(v, level) * 8;
            var countBits = CountBits(mode, v);
            if (count >= 1 << countBits || 4 + countBits + payload.Count > capacityBits) continue;

            var bits = new List<bool>(capacityBits);
            Append(bits, modeIndicator, 4);
            Append(bits, count, countBits);
            bits.AddRange(payload);
            Append(bits, 0, Math.Min(4, capacityBits - bits.Count));
            while ((bits.Count & 7) != 0) bits.Add(false);

            data = new byte[capacityBits / 8];
            for (var i = 0; i < bits.Count; i++)
            {
                if (bits[i]) data[i >> 3] |= (byte)(0x80 >> (i & 7));
            }

            var pad = 0xEC;
            for (var i = bits.Count / 8; i < data.Length; i++)
            {
                data[i] = (byte)pad;
                pad ^= 0xEC ^ 0x11;
            }

            version = v;
            error = null;
            return true;
        }

        error = $"Payload is too long for a QR Code at error-correction level {level} (maximum is version {MaxVersion}).";
        return false;
    }

    /// <summary>Splits data into blocks, appends Reed-Solomon codewords per block and interleaves them.</summary>
    internal static byte[] AddEccAndInterleave(byte[] data, int version, QrErrorCorrection level)
    {
        var ordinal = (int)level;
        var numBlocks = ErrorCorrectionBlocks[ordinal][version];
        var eccLen = EccCodewordsPerBlock[ordinal][version];
        var rawCodewords = NumRawDataModules(version) / 8;
        var numShortBlocks = numBlocks - rawCodewords % numBlocks;
        var shortBlockLen = rawCodewords / numBlocks;

        var dataBlocks = new byte[numBlocks][];
        var eccBlocks = new byte[numBlocks][];
        var k = 0;
        for (var i = 0; i < numBlocks; i++)
        {
            var len = shortBlockLen - eccLen + (i < numShortBlocks ? 0 : 1);
            var block = new byte[len];
            Array.Copy(data, k, block, 0, len);
            k += len;
            dataBlocks[i] = block;
            eccBlocks[i] = ReedSolomonRemainder(block, eccLen);
        }

        var result = new byte[rawCodewords];
        var pos = 0;
        for (var i = 0; i <= shortBlockLen - eccLen; i++)
        {
            for (var j = 0; j < numBlocks; j++)
            {
                if (i < dataBlocks[j].Length) result[pos++] = dataBlocks[j][i];
            }
        }

        for (var i = 0; i < eccLen; i++)
        {
            for (var j = 0; j < numBlocks; j++) result[pos++] = eccBlocks[j][i];
        }

        return result;
    }

    /// <summary>Remainder of data(x)·x^degree divided by the generator with roots α^0..α^(degree-1) over GF(256)/0x11D.</summary>
    internal static byte[] ReedSolomonRemainder(byte[] data, int degree)
    {
        var divisor = new byte[degree];
        divisor[degree - 1] = 1;
        var root = 1;
        for (var i = 0; i < degree; i++)
        {
            for (var j = 0; j < degree; j++)
            {
                divisor[j] = (byte)Multiply(divisor[j], root);
                if (j + 1 < degree) divisor[j] ^= divisor[j + 1];
            }

            root = Multiply(root, 0x02);
        }

        var result = new byte[degree];
        foreach (var b in data)
        {
            var factor = b ^ result[0];
            Array.Copy(result, 1, result, 0, degree - 1);
            result[degree - 1] = 0;
            for (var i = 0; i < degree; i++) result[i] ^= (byte)Multiply(divisor[i], factor);
        }

        return result;
    }

    private static int Multiply(int x, int y)
    {
        var z = 0;
        for (var i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }

        return z;
    }

    internal static void GetBlockStructure(int version, QrErrorCorrection level, out int blocks, out int eccPerBlock)
    {
        blocks = ErrorCorrectionBlocks[(int)level][version];
        eccPerBlock = EccCodewordsPerBlock[(int)level][version];
    }

    internal static int NumDataCodewords(int version, QrErrorCorrection level) =>
        NumRawDataModules(version) / 8 - EccCodewordsPerBlock[(int)level][version] * ErrorCorrectionBlocks[(int)level][version];

    internal static int NumRawDataModules(int version)
    {
        var size = version * 4 + 17;
        var result = size * size - 192 - 31 - (size - 16) * 2;
        if (version >= 2)
        {
            var numAlign = version / 7 + 2;
            result -= (numAlign - 1) * (numAlign - 1) * 25;
            result -= (numAlign - 2) * 2 * 20;
        }

        if (version >= 7) result -= 36;
        return result;
    }

    private static int CountBits(int mode, int version)
    {
        var band = version <= 9 ? 0 : version <= 26 ? 1 : 2;
        return mode switch
        {
            1 => 10 + band * 2,
            2 => 9 + band * 2,
            _ => band == 0 ? 8 : 16
        };
    }

    private static bool IsNumeric(string text)
    {
        foreach (var ch in text)
        {
            if (ch < '0' || ch > '9') return false;
        }

        return true;
    }

    private static bool IsAlphanumeric(string text)
    {
        foreach (var ch in text)
        {
            if (AlphanumericCharset.IndexOf(ch) < 0) return false;
        }

        return true;
    }

    private static void Append(List<bool> bits, int value, int length)
    {
        for (var i = length - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0);
    }

    // ---- Matrix construction ----

    private static bool[,] BuildMatrix(byte[] codewords, int version, QrErrorCorrection level)
    {
        var size = version * 4 + 17;
        var modules = new bool[size, size];
        var isFunction = new bool[size, size];
        DrawFunctionPatterns(modules, isFunction, version, size);
        DrawCodewords(modules, isFunction, codewords, size);

        var bestMask = 0;
        var bestPenalty = int.MaxValue;
        for (var mask = 0; mask < 8; mask++)
        {
            ApplyMask(modules, isFunction, mask, size);
            DrawFormatBits(modules, isFunction, level, mask, size);
            var penalty = Penalty(modules, size);
            if (penalty < bestPenalty)
            {
                bestPenalty = penalty;
                bestMask = mask;
            }

            ApplyMask(modules, isFunction, mask, size);
        }

        ApplyMask(modules, isFunction, bestMask, size);
        DrawFormatBits(modules, isFunction, level, bestMask, size);
        return modules;
    }

    private static void SetFunction(bool[,] modules, bool[,] isFunction, int x, int y, bool dark)
    {
        modules[y, x] = dark;
        isFunction[y, x] = true;
    }

    private static void DrawFunctionPatterns(bool[,] modules, bool[,] isFunction, int version, int size)
    {
        for (var i = 0; i < size; i++)
        {
            SetFunction(modules, isFunction, 6, i, i % 2 == 0);
            SetFunction(modules, isFunction, i, 6, i % 2 == 0);
        }

        DrawFinder(modules, isFunction, 3, 3, size);
        DrawFinder(modules, isFunction, size - 4, 3, size);
        DrawFinder(modules, isFunction, 3, size - 4, size);

        var positions = AlignmentPatternPositions(version, size);
        var numAlign = positions.Length;
        for (var i = 0; i < numAlign; i++)
        {
            for (var j = 0; j < numAlign; j++)
            {
                if ((i == 0 && j == 0) || (i == 0 && j == numAlign - 1) || (i == numAlign - 1 && j == 0)) continue;
                for (var dy = -2; dy <= 2; dy++)
                {
                    for (var dx = -2; dx <= 2; dx++)
                    {
                        SetFunction(modules, isFunction, positions[i] + dx, positions[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                    }
                }
            }
        }

        DrawFormatBits(modules, isFunction, QrErrorCorrection.Low, 0, size);
        DrawVersion(modules, isFunction, version, size);
    }

    private static void DrawFinder(bool[,] modules, bool[,] isFunction, int cx, int cy, int size)
    {
        for (var dy = -4; dy <= 4; dy++)
        {
            for (var dx = -4; dx <= 4; dx++)
            {
                var x = cx + dx;
                var y = cy + dy;
                if (x < 0 || x >= size || y < 0 || y >= size) continue;
                var dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                SetFunction(modules, isFunction, x, y, dist != 2 && dist != 4);
            }
        }
    }

    internal static int[] AlignmentPatternPositions(int version, int size)
    {
        if (version == 1) return Array.Empty<int>();
        var numAlign = version / 7 + 2;
        var step = version == 32 ? 26 : (version * 4 + numAlign * 2 + 1) / (numAlign * 2 - 2) * 2;
        var result = new int[numAlign];
        result[0] = 6;
        var pos = size - 7;
        for (var i = numAlign - 1; i >= 1; i--)
        {
            result[i] = pos;
            pos -= step;
        }

        return result;
    }

    /// <summary>The 15-bit format information: 5 data bits (level, mask) + BCH(15,5) remainder, XOR 0x5412.</summary>
    internal static int FormatInformation(QrErrorCorrection level, int mask)
    {
        var data = FormatLevelBits[(int)level] << 3 | mask;
        var rem = data;
        for (var i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        return (data << 10 | rem) ^ 0x5412;
    }

    /// <summary>The 18-bit version information: 6 version bits + BCH(18,6) remainder.</summary>
    internal static int VersionInformation(int version)
    {
        var rem = version;
        for (var i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
        return version << 12 | rem;
    }

    private static void DrawFormatBits(bool[,] modules, bool[,] isFunction, QrErrorCorrection level, int mask, int size)
    {
        var bits = FormatInformation(level, mask);
        for (var i = 0; i <= 5; i++) SetFunction(modules, isFunction, 8, i, GetBit(bits, i));
        SetFunction(modules, isFunction, 8, 7, GetBit(bits, 6));
        SetFunction(modules, isFunction, 8, 8, GetBit(bits, 7));
        SetFunction(modules, isFunction, 7, 8, GetBit(bits, 8));
        for (var i = 9; i < 15; i++) SetFunction(modules, isFunction, 14 - i, 8, GetBit(bits, i));

        for (var i = 0; i < 8; i++) SetFunction(modules, isFunction, size - 1 - i, 8, GetBit(bits, i));
        for (var i = 8; i < 15; i++) SetFunction(modules, isFunction, 8, size - 15 + i, GetBit(bits, i));
        SetFunction(modules, isFunction, 8, size - 8, true);
    }

    private static void DrawVersion(bool[,] modules, bool[,] isFunction, int version, int size)
    {
        if (version < 7) return;
        var bits = VersionInformation(version);
        for (var i = 0; i < 18; i++)
        {
            var bit = GetBit(bits, i);
            var a = size - 11 + i % 3;
            var b = i / 3;
            SetFunction(modules, isFunction, a, b, bit);
            SetFunction(modules, isFunction, b, a, bit);
        }
    }

    private static bool GetBit(int value, int index) => ((value >> index) & 1) != 0;

    private static void DrawCodewords(bool[,] modules, bool[,] isFunction, byte[] data, int size)
    {
        var i = 0;
        var totalBits = data.Length * 8;
        for (var right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (var vert = 0; vert < size; vert++)
            {
                for (var j = 0; j < 2; j++)
                {
                    var x = right - j;
                    var upward = ((right + 1) & 2) == 0;
                    var y = upward ? size - 1 - vert : vert;
                    if (!isFunction[y, x] && i < totalBits)
                    {
                        modules[y, x] = GetBit(data[i >> 3], 7 - (i & 7));
                        i++;
                    }
                }
            }
        }
    }

    private static void ApplyMask(bool[,] modules, bool[,] isFunction, int mask, int size)
    {
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (isFunction[y, x]) continue;
                bool invert = mask switch
                {
                    0 => (x + y) % 2 == 0,
                    1 => y % 2 == 0,
                    2 => x % 3 == 0,
                    3 => (x + y) % 3 == 0,
                    4 => (x / 3 + y / 2) % 2 == 0,
                    5 => x * y % 2 + x * y % 3 == 0,
                    6 => (x * y % 2 + x * y % 3) % 2 == 0,
                    _ => ((x + y) % 2 + x * y % 3) % 2 == 0
                };
                if (invert) modules[y, x] = !modules[y, x];
            }
        }
    }

    // ---- Mask penalty (ISO/IEC 18004 section 7.8.3) ----

    private static int Penalty(bool[,] modules, int size)
    {
        var result = 0;
        var line = new bool[size];
        for (var i = 0; i < size; i++)
        {
            for (var k = 0; k < size; k++) line[k] = modules[i, k];
            result += ScoreLine(line);
            for (var k = 0; k < size; k++) line[k] = modules[k, i];
            result += ScoreLine(line);
        }

        for (var y = 0; y < size - 1; y++)
        {
            for (var x = 0; x < size - 1; x++)
            {
                var c = modules[y, x];
                if (c == modules[y, x + 1] && c == modules[y + 1, x] && c == modules[y + 1, x + 1]) result += 3;
            }
        }

        var dark = 0;
        foreach (var m in modules)
        {
            if (m) dark++;
        }

        var total = size * size;
        var percent = dark * 100.0 / total;
        var previous = (int)(Math.Floor(percent / 5) * 5);
        var deviation = Math.Min(Math.Abs(previous - 50), Math.Abs(previous + 5 - 50));
        result += deviation / 5 * 10;
        return result;
    }

    private static readonly bool[] FinderLikeA = ToBits("10111010000");
    private static readonly bool[] FinderLikeB = ToBits("00001011101");

    private static bool[] ToBits(string s)
    {
        var result = new bool[s.Length];
        for (var i = 0; i < s.Length; i++) result[i] = s[i] == '1';
        return result;
    }

    private static int ScoreLine(bool[] line)
    {
        var score = 0;
        var run = 1;
        for (var i = 1; i <= line.Length; i++)
        {
            if (i < line.Length && line[i] == line[i - 1])
            {
                run++;
                continue;
            }

            if (run >= 5) score += 3 + (run - 5);
            run = 1;
        }

        for (var i = 0; i + 11 <= line.Length; i++)
        {
            if (Matches(line, i, FinderLikeA)) score += 40;
            if (Matches(line, i, FinderLikeB)) score += 40;
        }

        return score;
    }

    private static bool Matches(bool[] line, int start, bool[] pattern)
    {
        for (var i = 0; i < pattern.Length; i++)
        {
            if (line[start + i] != pattern[i]) return false;
        }

        return true;
    }
}
