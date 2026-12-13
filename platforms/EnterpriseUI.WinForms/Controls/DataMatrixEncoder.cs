using System;
using System.Collections.Generic;
using System.Text;

namespace EnterpriseUI.WinForms;

/// <summary>
/// ISO/IEC 16022 Data Matrix ECC200 encoder using ASCII encodation (with digit-pair compression) and
/// every square symbol from 10x10 to 144x144, including multi-region symbols and interleaved Reed-Solomon blocks.
/// </summary>
internal static class DataMatrixEncoder
{
    /// <summary>Quiet zone required on each side, in modules.</summary>
    public const int QuietZoneModules = 2;

    private const int PadCodeword = 129, UpperShift = 235, EciCodeword = 241, Utf8Eci = 26;

    /// <summary>Square ECC200 symbols: symbol size, data codewords, error-correction codewords, RS blocks, data-region side.</summary>
    internal static readonly int[][] Symbols =
    {
        new[] { 10, 3, 5, 1, 8 },
        new[] { 12, 5, 7, 1, 10 },
        new[] { 14, 8, 10, 1, 12 },
        new[] { 16, 12, 12, 1, 14 },
        new[] { 18, 18, 14, 1, 16 },
        new[] { 20, 22, 18, 1, 18 },
        new[] { 22, 30, 20, 1, 20 },
        new[] { 24, 36, 24, 1, 22 },
        new[] { 26, 44, 28, 1, 24 },
        new[] { 32, 62, 36, 1, 14 },
        new[] { 36, 86, 42, 1, 16 },
        new[] { 40, 114, 48, 1, 18 },
        new[] { 44, 144, 56, 1, 20 },
        new[] { 48, 174, 68, 1, 22 },
        new[] { 52, 204, 84, 2, 24 },
        new[] { 64, 280, 112, 2, 14 },
        new[] { 72, 368, 144, 4, 16 },
        new[] { 80, 456, 192, 4, 18 },
        new[] { 88, 576, 224, 4, 20 },
        new[] { 96, 696, 272, 4, 22 },
        new[] { 104, 816, 336, 6, 24 },
        new[] { 120, 1050, 408, 6, 18 },
        new[] { 132, 1304, 496, 8, 20 },
        new[] { 144, 1558, 620, 10, 22 }
    };

    private static readonly int[] Exp = new int[512];
    private static readonly int[] Log = new int[256];

    static DataMatrixEncoder()
    {
        var x = 1;
        for (var i = 0; i < 255; i++)
        {
            Exp[i] = x;
            Log[x] = i;
            x <<= 1;
            if (x >= 256) x ^= 0x12D;
        }

        for (var i = 255; i < 512; i++) Exp[i] = Exp[i - 255];
    }

    /// <summary>Encodes <paramref name="text"/>; the matrix excludes the quiet zone (true = dark).</summary>
    public static bool TryEncode(string text, out bool[,]? matrix, out string? error)
    {
        matrix = null;
        if (string.IsNullOrEmpty(text))
        {
            error = "Data Matrix needs a non-empty payload.";
            return false;
        }

        if (!TryBuildDataCodewords(text, out var data, out var symbol, out error)) return false;

        var codewords = AddEccAndInterleave(data, symbol);
        matrix = BuildMatrix(codewords, symbol);
        return true;
    }

    /// <summary>ASCII-encodes <paramref name="text"/> and pads it to the capacity of the smallest square symbol that fits.</summary>
    internal static bool TryBuildDataCodewords(string text, out byte[] data, out int[] symbol, out string? error)
    {
        data = Array.Empty<byte>();
        symbol = Symbols[0];

        var values = new List<int>(text.Length);
        var useUtf8 = false;
        foreach (var ch in text)
        {
            if (ch > 255) useUtf8 = true;
        }

        var codewords = new List<int>(text.Length + 2);
        if (useUtf8)
        {
            codewords.Add(EciCodeword);
            codewords.Add(Utf8Eci + 1);
            foreach (var b in Encoding.UTF8.GetBytes(text)) values.Add(b);
        }
        else
        {
            foreach (var ch in text) values.Add(ch);
        }

        for (var i = 0; i < values.Count; i++)
        {
            var v = values[i];
            if (IsDigit(v) && i + 1 < values.Count && IsDigit(values[i + 1]))
            {
                codewords.Add(130 + (v - '0') * 10 + (values[i + 1] - '0'));
                i++;
            }
            else if (v < 128)
            {
                codewords.Add(v + 1);
            }
            else
            {
                codewords.Add(UpperShift);
                codewords.Add(v - 127);
            }
        }

        foreach (var candidate in Symbols)
        {
            if (candidate[1] < codewords.Count) continue;

            data = new byte[candidate[1]];
            for (var i = 0; i < codewords.Count; i++) data[i] = (byte)codewords[i];
            for (var i = codewords.Count; i < data.Length; i++)
            {
                if (i == codewords.Count)
                {
                    data[i] = PadCodeword;
                }
                else
                {
                    var pseudoRandom = 149 * (i + 1) % 253 + 1;
                    var padded = PadCodeword + pseudoRandom;
                    data[i] = (byte)(padded <= 254 ? padded : padded - 254);
                }
            }

            symbol = candidate;
            error = null;
            return true;
        }

        var largest = Symbols[Symbols.Length - 1];
        error = $"Payload is too long for Data Matrix (maximum {largest[1]} codewords in a {largest[0]}x{largest[0]} symbol).";
        return false;
    }

    private static bool IsDigit(int value) => value >= '0' && value <= '9';

    private static int Multiply(int a, int b) => a == 0 || b == 0 ? 0 : Exp[Log[a] + Log[b]];

    /// <summary>Remainder of data(x)·x^degree divided by the generator with roots α^1..α^degree over GF(256)/0x12D.</summary>
    internal static byte[] ReedSolomonRemainder(byte[] data, int degree)
    {
        // generator[0] is the leading (monic) coefficient.
        var generator = new int[degree + 1];
        generator[0] = 1;
        for (var i = 1; i <= degree; i++)
        {
            var root = Exp[i];
            for (var j = i; j >= 1; j--) generator[j] = generator[j] ^ Multiply(generator[j - 1], root);
        }

        var ecc = new int[degree];
        foreach (var d in data)
        {
            var factor = d ^ ecc[0];
            for (var j = 0; j < degree - 1; j++) ecc[j] = ecc[j + 1] ^ Multiply(generator[j + 1], factor);
            ecc[degree - 1] = Multiply(generator[degree], factor);
        }

        var result = new byte[degree];
        for (var i = 0; i < degree; i++) result[i] = (byte)ecc[i];
        return result;
    }

    /// <summary>Adds Reed-Solomon codewords per block; block b owns codewords b, b+blocks, b+2*blocks, ... of both parts.</summary>
    internal static byte[] AddEccAndInterleave(byte[] data, int[] symbol)
    {
        var blocks = symbol[3];
        var eccPerBlock = symbol[2] / blocks;
        var result = new byte[data.Length + symbol[2]];
        Array.Copy(data, result, data.Length);

        for (var b = 0; b < blocks; b++)
        {
            var length = 0;
            for (var k = b; k < data.Length; k += blocks) length++;

            var block = new byte[length];
            for (var k = 0; k < length; k++) block[k] = data[b + k * blocks];

            var ecc = ReedSolomonRemainder(block, eccPerBlock);
            for (var k = 0; k < eccPerBlock; k++) result[data.Length + b + k * blocks] = ecc[k];
        }

        return result;
    }

    private static bool[,] BuildMatrix(byte[] codewords, int[] symbol)
    {
        var size = symbol[0];
        var regionSize = symbol[4];
        var regions = size / (regionSize + 2);
        var mappingSize = regions * regionSize;
        var mapping = Place(codewords, mappingSize, mappingSize, out _);

        var matrix = new bool[size, size];
        var span = regionSize + 2;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var r = y % span;
                var c = x % span;
                bool dark;
                if (c == 0 || r == span - 1) dark = true;
                else if (r == 0) dark = c % 2 == 0;
                else if (c == span - 1) dark = r % 2 == 1;
                else dark = mapping[y / span * regionSize + r - 1, x / span * regionSize + c - 1];
                matrix[y, x] = dark;
            }
        }

        return matrix;
    }

    /// <summary>ISO/IEC 16022 Annex F module placement ("utah" shape plus four corner patterns) on the data-region mapping matrix.</summary>
    internal static bool[,] Place(byte[] codewords, int nrow, int ncol, out int placedCodewords)
    {
        var placed = new bool[nrow, ncol];
        var bits = new bool[nrow, ncol];
        var chr = 0;
        var row = 4;
        var col = 0;

        void Module(int r, int c, int bit)
        {
            if (r < 0)
            {
                r += nrow;
                c += 4 - (nrow + 4) % 8;
            }

            if (c < 0)
            {
                c += ncol;
                r += 4 - (ncol + 4) % 8;
            }

            var word = chr < codewords.Length ? codewords[chr] : 0;
            bits[r, c] = ((word >> (8 - bit)) & 1) != 0;
            placed[r, c] = true;
        }

        void Utah(int r, int c)
        {
            Module(r - 2, c - 2, 1);
            Module(r - 2, c - 1, 2);
            Module(r - 1, c - 2, 3);
            Module(r - 1, c - 1, 4);
            Module(r - 1, c, 5);
            Module(r, c - 2, 6);
            Module(r, c - 1, 7);
            Module(r, c, 8);
        }

        void Corner1()
        {
            Module(nrow - 1, 0, 1);
            Module(nrow - 1, 1, 2);
            Module(nrow - 1, 2, 3);
            Module(0, ncol - 2, 4);
            Module(0, ncol - 1, 5);
            Module(1, ncol - 1, 6);
            Module(2, ncol - 1, 7);
            Module(3, ncol - 1, 8);
        }

        void Corner2()
        {
            Module(nrow - 3, 0, 1);
            Module(nrow - 2, 0, 2);
            Module(nrow - 1, 0, 3);
            Module(0, ncol - 4, 4);
            Module(0, ncol - 3, 5);
            Module(0, ncol - 2, 6);
            Module(0, ncol - 1, 7);
            Module(1, ncol - 1, 8);
        }

        void Corner3()
        {
            Module(nrow - 3, 0, 1);
            Module(nrow - 2, 0, 2);
            Module(nrow - 1, 0, 3);
            Module(0, ncol - 2, 4);
            Module(0, ncol - 1, 5);
            Module(1, ncol - 1, 6);
            Module(2, ncol - 1, 7);
            Module(3, ncol - 1, 8);
        }

        void Corner4()
        {
            Module(nrow - 1, 0, 1);
            Module(nrow - 1, ncol - 1, 2);
            Module(0, ncol - 3, 3);
            Module(0, ncol - 2, 4);
            Module(0, ncol - 1, 5);
            Module(1, ncol - 3, 6);
            Module(1, ncol - 2, 7);
            Module(1, ncol - 1, 8);
        }

        do
        {
            if (row == nrow && col == 0) { Corner1(); chr++; }
            if (row == nrow - 2 && col == 0 && ncol % 4 != 0) { Corner2(); chr++; }
            if (row == nrow - 2 && col == 0 && ncol % 8 == 4) { Corner3(); chr++; }
            if (row == nrow + 4 && col == 2 && ncol % 8 == 0) { Corner4(); chr++; }

            do
            {
                if (row < nrow && col >= 0 && !placed[row, col]) { Utah(row, col); chr++; }
                row -= 2;
                col += 2;
            }
            while (row >= 0 && col < ncol);

            row += 1;
            col += 3;

            do
            {
                if (row >= 0 && col < ncol && !placed[row, col]) { Utah(row, col); chr++; }
                row += 2;
                col -= 2;
            }
            while (row < nrow && col >= 0);

            row += 3;
            col += 1;
        }
        while (row < nrow || col < ncol);

        // Sizes whose module count is not a multiple of 8 end with a fixed 2x2 checker in the lower-right corner.
        if (!placed[nrow - 1, ncol - 1])
        {
            bits[nrow - 1, ncol - 1] = true;
            bits[nrow - 2, ncol - 2] = true;
        }

        placedCodewords = chr;
        return bits;
    }
}
