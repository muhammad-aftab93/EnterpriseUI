using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using EnterpriseUI.WinForms;
using Xunit;

namespace EnterpriseUI.Tests.Unit;

/// <summary>Verifies the QR Code and Data Matrix encoders against published vectors and an independent test-side decoder.</summary>
public class BarcodeEncoderTests
{
    // ---------- shared helpers ----------

    private static int GfMultiply(int x, int y, int poly)
    {
        var z = 0;
        for (var i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * poly);
            z ^= ((y >> i) & 1) * x;
        }

        return z;
    }

    /// <summary>Evaluates the codeword polynomial (highest degree first) at α^root; zero means the syndrome is clean.</summary>
    private static int Syndrome(IEnumerable<int> codewords, int root, int poly)
    {
        var alphaPower = 1;
        for (var i = 0; i < root; i++) alphaPower = GfMultiply(alphaPower, 2, poly);
        var acc = 0;
        foreach (var c in codewords) acc = GfMultiply(acc, alphaPower, poly) ^ c;
        return acc;
    }

    // ---------- QR Code: known vectors ----------

    [Fact]
    public void Qr_HelloWorld_Version1Q_MatchesPublishedCodewords()
    {
        // The 13 data codewords of 1-Q (the task's list shows 16 words, but a 1-Q symbol holds 13 data + 13 EC).
        var expectedData = new byte[] { 32, 91, 11, 120, 209, 114, 220, 77, 67, 64, 236, 17, 236 };
        var expectedEcc = new byte[] { 168, 72, 22, 82, 217, 54, 156, 0, 46, 15, 180, 122, 16 };

        Assert.True(QrCodeEncoder.TryBuildDataCodewords("HELLO WORLD", QrErrorCorrection.Quartile, out var version, out var data, out var error), error);
        Assert.Equal(1, version);
        Assert.Equal(expectedData, data);
        Assert.Equal(expectedEcc, QrCodeEncoder.ReedSolomonRemainder(data, 13));
        Assert.Equal(expectedData.Concat(expectedEcc).ToArray(), QrCodeEncoder.AddEccAndInterleave(data, 1, QrErrorCorrection.Quartile));
    }

    [Fact]
    public void Qr_Numeric_01234567_MatchesSpecExample()
    {
        // ISO 18004 example: "01234567" version 1-M -> 0001 0000001000 0000001100 0101011001 1000011 + terminator/pads.
        Assert.True(QrCodeEncoder.TryBuildDataCodewords("01234567", QrErrorCorrection.Medium, out var version, out var data, out _));
        Assert.Equal(1, version);
        Assert.Equal(16, data.Length);
        Assert.Equal(new byte[] { 0x10, 0x20, 0x0C, 0x56, 0x61, 0x80, 0xEC, 0x11, 0xEC, 0x11, 0xEC, 0x11, 0xEC, 0x11, 0xEC, 0x11 }, data);
    }

    [Fact]
    public void Qr_ReedSolomon_CodewordsHaveZeroSyndromes()
    {
        var data = Enumerable.Range(1, 40).Select(i => (byte)(i * 7)).ToArray();
        foreach (var degree in new[] { 7, 10, 18, 30 })
        {
            var ecc = QrCodeEncoder.ReedSolomonRemainder(data, degree);
            var all = data.Concat(ecc).Select(b => (int)b).ToArray();
            for (var r = 0; r < degree; r++) Assert.Equal(0, Syndrome(all, r, 0x11D));
        }
    }

    [Theory]
    [InlineData(0, 0, 0b111011111000100)]
    [InlineData(1, 0, 0b101010000010010)]
    [InlineData(2, 0, 0b011010101011111)]
    [InlineData(3, 0, 0b001011010001001)]
    [InlineData(1, 5, 0b100000011001110)]
    public void Qr_FormatInformation_MatchesSpecTable(int level, int mask, int expected) =>
        Assert.Equal(expected, QrCodeEncoder.FormatInformation((QrErrorCorrection)level, mask));

    [Fact]
    public void Qr_VersionInformation_MatchesSpecTable()
    {
        Assert.Equal(0b000111110010010100, QrCodeEncoder.VersionInformation(7));
        Assert.Equal(0b001000010110111100, QrCodeEncoder.VersionInformation(8));
        Assert.Equal(0b101000110001101001, QrCodeEncoder.VersionInformation(40));
    }

    [Fact]
    public void Qr_Tables_MatchPublishedCapacities()
    {
        var expected = new Dictionary<int, int[]>
        {
            // version -> data codewords for L, M, Q, H
            [1] = new[] { 19, 16, 13, 9 },
            [5] = new[] { 108, 86, 62, 46 },
            [7] = new[] { 156, 124, 88, 66 },
            [10] = new[] { 274, 216, 154, 122 },
            [15] = new[] { 523, 415, 295, 223 },
            [20] = new[] { 861, 669, 485, 385 },
            [40] = new[] { 2956, 2334, 1666, 1276 }
        };
        foreach (var pair in expected)
        {
            for (var level = 0; level < 4; level++)
            {
                Assert.Equal(pair.Value[level], QrCodeEncoder.NumDataCodewords(pair.Key, (QrErrorCorrection)level));
            }
        }

        Assert.Equal(208, QrCodeEncoder.NumRawDataModules(1));
        Assert.Equal(359, QrCodeEncoder.NumRawDataModules(2));
        Assert.Equal(1568, QrCodeEncoder.NumRawDataModules(7));
        Assert.Equal(29648, QrCodeEncoder.NumRawDataModules(40));

        for (var v = 1; v <= 40; v++)
        {
            var previous = int.MaxValue;
            for (var level = 0; level < 4; level++)
            {
                var capacity = QrCodeEncoder.NumDataCodewords(v, (QrErrorCorrection)level);
                Assert.InRange(capacity, 1, previous - 1);
                previous = capacity;
                QrCodeEncoder.GetBlockStructure(v, (QrErrorCorrection)level, out var blocks, out var ecc);
                Assert.True(ecc * blocks < QrCodeEncoder.NumRawDataModules(v) / 8);
            }
        }
    }

    [Fact]
    public void Qr_AlignmentPatternPositions_MatchSpecTable()
    {
        Assert.Equal(new[] { 6, 18 }, QrCodeEncoder.AlignmentPatternPositions(2, 25));
        Assert.Equal(new[] { 6, 22, 38 }, QrCodeEncoder.AlignmentPatternPositions(7, 45));
        Assert.Equal(new[] { 6, 26, 46, 66 }, QrCodeEncoder.AlignmentPatternPositions(14, 73));
        Assert.Equal(new[] { 6, 34, 60, 86, 112, 138 }, QrCodeEncoder.AlignmentPatternPositions(32, 145));
        Assert.Equal(new[] { 6, 24, 50, 76, 102, 128, 154 }, QrCodeEncoder.AlignmentPatternPositions(36, 161));
        Assert.Equal(new[] { 6, 30, 58, 86, 114, 142, 170 }, QrCodeEncoder.AlignmentPatternPositions(40, 177));
    }

    [Fact]
    public void Qr_ByteCapacity_SelectsExpectedVersions()
    {
        // (level, version, max bytes) published in the ISO 18004 capacity tables.
        var cases = new[]
        {
            (QrErrorCorrection.Low, 10, 271), (QrErrorCorrection.Medium, 10, 213), (QrErrorCorrection.Quartile, 10, 151), (QrErrorCorrection.High, 10, 119),
            (QrErrorCorrection.Low, 20, 858), (QrErrorCorrection.Medium, 20, 666), (QrErrorCorrection.Quartile, 20, 482), (QrErrorCorrection.High, 20, 382),
            (QrErrorCorrection.Low, 1, 17), (QrErrorCorrection.Medium, 1, 14), (QrErrorCorrection.Quartile, 1, 11), (QrErrorCorrection.High, 1, 7)
        };
        foreach (var (level, version, capacity) in cases)
        {
            Assert.True(QrCodeEncoder.TryBuildDataCodewords(new string('a', capacity), level, out var fit, out _, out _));
            Assert.Equal(version, fit);
            Assert.True(QrCodeEncoder.TryBuildDataCodewords(new string('a', capacity + 1), level, out var over, out _, out _));
            Assert.Equal(version + 1, over);
        }

        Assert.True(QrCodeEncoder.TryEncode(new string('a', 2953), QrErrorCorrection.Low, out var maxMatrix, out _));
        Assert.Equal(177, maxMatrix!.GetLength(0));
        Assert.False(QrCodeEncoder.TryEncode(new string('a', 2954), QrErrorCorrection.Low, out var none, out var error));
        Assert.Null(none);
        Assert.False(string.IsNullOrEmpty(error));
        Assert.False(QrCodeEncoder.TryEncode(new string('a', 2332), out _, out _));
        Assert.True(QrCodeEncoder.TryEncode(new string('a', 2331), out _, out _));
        Assert.True(QrCodeEncoder.TryEncode(new string('7', 7089), QrErrorCorrection.Low, out _, out _));
        Assert.False(QrCodeEncoder.TryEncode(new string('7', 7090), QrErrorCorrection.Low, out _, out _));
        Assert.True(QrCodeEncoder.TryEncode(new string('A', 4296), QrErrorCorrection.Low, out _, out _));
        Assert.False(QrCodeEncoder.TryEncode(new string('A', 4297), QrErrorCorrection.Low, out _, out _));
    }

    [Fact]
    public void Qr_EmptyPayload_ReportsError()
    {
        Assert.False(QrCodeEncoder.TryEncode(string.Empty, out var matrix, out var error));
        Assert.Null(matrix);
        Assert.False(string.IsNullOrEmpty(error));
    }

    // ---------- QR Code: structure and round-trip through an independent decoder ----------

    [Fact]
    public void Qr_Matrix_HasFinderTimingAndDarkModule()
    {
        Assert.True(QrCodeEncoder.TryEncode("https://example.com/enterprise-ui", out var m, out _));
        var size = m!.GetLength(0);
        Assert.Equal(0, (size - 17) % 4);
        foreach (var (ox, oy) in new[] { (0, 0), (size - 7, 0), (0, size - 7) })
        {
            for (var dy = 0; dy < 7; dy++)
            {
                for (var dx = 0; dx < 7; dx++)
                {
                    var ring = Math.Max(Math.Abs(dx - 3), Math.Abs(dy - 3));
                    Assert.Equal(ring != 2, m[oy + dy, ox + dx]);
                }
            }
        }

        for (var i = 8; i < size - 8; i++)
        {
            Assert.Equal(i % 2 == 0, m[6, i]);
            Assert.Equal(i % 2 == 0, m[i, 6]);
        }

        Assert.True(m[size - 8, 8]);
    }

    public static IEnumerable<object[]> QrPayloads()
    {
        yield return new object[] { "HELLO WORLD" };
        yield return new object[] { "0123456789012345678901234567890" };
        yield return new object[] { "A" };
        yield return new object[] { "1" };
        yield return new object[] { "ABC-123 $%*+./:" };
        yield return new object[] { "https://example.com/path?query=Value&x=1" };
        yield return new object[] { "Grüße, 世界! \u00e9\u00e8 \ud83d\ude00" };
        yield return new object[] { new string('9', 400) };
        yield return new object[] { string.Concat(Enumerable.Repeat("QR/ALNUM ", 120)) };
        yield return new object[] { string.Concat(Enumerable.Range(0, 300).Select(i => (char)('a' + i % 26))) };
        yield return new object[] { string.Concat(Enumerable.Range(0, 1200).Select(i => (char)('!' + (i * 7) % 90))) };
        yield return new object[] { new string('z', 2331) };
    }

    [Theory]
    [MemberData(nameof(QrPayloads))]
    public void Qr_RoundTrips_AtEveryLevel(string payload)
    {
        for (var level = 0; level < 4; level++)
        {
            var ecl = (QrErrorCorrection)level;
            if (!QrCodeEncoder.TryEncode(payload, ecl, out var matrix, out var error))
            {
                // Only the largest payload may exceed the higher levels.
                Assert.True(payload.Length > 1000, error);
                continue;
            }

            Assert.Equal(payload, DecodeQr(matrix!, ecl));
        }
    }

    [Fact]
    public void Qr_RoundTrips_EveryVersionBoundary()
    {
        for (var v = 1; v <= 40; v++)
        {
            for (var level = 0; level < 4; level++)
            {
                var ecl = (QrErrorCorrection)level;
                var capacityBits = QrCodeEncoder.NumDataCodewords(v, ecl) * 8;
                var countBits = v <= 9 ? 8 : 16;
                var bytes = (capacityBits - 4 - countBits) / 8;
                var payload = string.Concat(Enumerable.Range(0, bytes).Select(i => (char)('a' + (i * 5 + v) % 26)));
                Assert.True(QrCodeEncoder.TryEncode(payload, ecl, out var matrix, out var error), error);
                Assert.Equal(v * 4 + 17, matrix!.GetLength(0));
                Assert.Equal(payload, DecodeQr(matrix, ecl));
            }
        }
    }

    private static bool[,] QrFunctionMask(int version, int size)
    {
        var fn = new bool[size, size];
        void Fill(int x0, int y0, int w, int h)
        {
            for (var y = y0; y < y0 + h; y++)
            {
                for (var x = x0; x < x0 + w; x++) fn[y, x] = true;
            }
        }

        Fill(0, 0, 9, 9);
        Fill(size - 8, 0, 8, 9);
        Fill(0, size - 8, 9, 8);
        Fill(6, 0, 1, size);
        Fill(0, 6, size, 1);
        var centers = QrCodeEncoder.AlignmentPatternPositions(version, size);
        for (var i = 0; i < centers.Length; i++)
        {
            for (var j = 0; j < centers.Length; j++)
            {
                if ((i == 0 && j == 0) || (i == 0 && j == centers.Length - 1) || (i == centers.Length - 1 && j == 0)) continue;
                Fill(centers[i] - 2, centers[j] - 2, 5, 5);
            }
        }

        if (version >= 7)
        {
            Fill(size - 11, 0, 3, 6);
            Fill(0, size - 11, 6, 3);
        }

        return fn;
    }

    private static string DecodeQr(bool[,] m, QrErrorCorrection expectedLevel)
    {
        var size = m.GetLength(0);
        var version = (size - 17) / 4;
        var fn = QrFunctionMask(version, size);

        var first = 0;
        var second = 0;
        for (var i = 0; i < 15; i++)
        {
            var (x1, y1) = i <= 5 ? (8, i) : i == 6 ? (8, 7) : i == 7 ? (8, 8) : i == 8 ? (7, 8) : (14 - i, 8);
            var (x2, y2) = i < 8 ? (size - 1 - i, 8) : (8, size - 15 + i);
            if (m[y1, x1]) first |= 1 << i;
            if (m[y2, x2]) second |= 1 << i;
        }

        Assert.Equal(first, second);
        var mask = -1;
        for (var candidate = 0; candidate < 8; candidate++)
        {
            if (QrCodeEncoder.FormatInformation(expectedLevel, candidate) == first) mask = candidate;
        }

        Assert.True(mask >= 0, "Format information does not match the requested level.");
        if (version >= 7)
        {
            var bits = QrCodeEncoder.VersionInformation(version);
            for (var i = 0; i < 18; i++)
            {
                var expected = ((bits >> i) & 1) != 0;
                Assert.Equal(expected, m[i / 3, size - 11 + i % 3]);
                Assert.Equal(expected, m[size - 11 + i % 3, i / 3]);
            }
        }

        bool Inverted(int x, int y) => mask switch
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

        var bitsRead = new List<bool>();
        for (var right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (var vert = 0; vert < size; vert++)
            {
                for (var j = 0; j < 2; j++)
                {
                    var x = right - j;
                    var y = ((right + 1) & 2) == 0 ? size - 1 - vert : vert;
                    if (fn[y, x]) continue;
                    bitsRead.Add(m[y, x] ^ Inverted(x, y));
                }
            }
        }

        var rawModules = QrCodeEncoder.NumRawDataModules(version);
        Assert.Equal(rawModules, bitsRead.Count);
        var codewords = new int[rawModules / 8];
        for (var i = 0; i < codewords.Length * 8; i++)
        {
            if (bitsRead[i]) codewords[i >> 3] |= 0x80 >> (i & 7);
        }

        QrCodeEncoder.GetBlockStructure(version, expectedLevel, out var blocks, out var eccLen);
        var numShort = blocks - codewords.Length % blocks;
        var shortLen = codewords.Length / blocks;
        var dataBlocks = new List<int>[blocks];
        var eccBlocks = new List<int>[blocks];
        for (var b = 0; b < blocks; b++)
        {
            dataBlocks[b] = new List<int>();
            eccBlocks[b] = new List<int>();
        }

        var pos = 0;
        for (var i = 0; i <= shortLen - eccLen; i++)
        {
            for (var b = 0; b < blocks; b++)
            {
                if (i < shortLen - eccLen + (b < numShort ? 0 : 1)) dataBlocks[b].Add(codewords[pos++]);
            }
        }

        for (var i = 0; i < eccLen; i++)
        {
            for (var b = 0; b < blocks; b++) eccBlocks[b].Add(codewords[pos++]);
        }

        Assert.Equal(codewords.Length, pos);
        var stream = new List<bool>();
        for (var b = 0; b < blocks; b++)
        {
            var whole = dataBlocks[b].Concat(eccBlocks[b]).ToList();
            for (var r = 0; r < eccLen; r++) Assert.Equal(0, Syndrome(whole, r, 0x11D));
            foreach (var cw in dataBlocks[b])
            {
                for (var bit = 7; bit >= 0; bit--) stream.Add(((cw >> bit) & 1) != 0);
            }
        }

        var cursor = 0;
        int Take(int n)
        {
            var value = 0;
            for (var i = 0; i < n; i++) value = (value << 1) | (stream[cursor++] ? 1 : 0);
            return value;
        }

        const string alnum = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";
        var band = version <= 9 ? 0 : version <= 26 ? 1 : 2;
        var mode = Take(4);
        var text = new StringBuilder();
        if (mode == 1)
        {
            var count = Take(10 + band * 2);
            for (; count >= 3; count -= 3) text.Append(Take(10).ToString("D3", System.Globalization.CultureInfo.InvariantCulture));
            if (count == 2) text.Append(Take(7).ToString("D2", System.Globalization.CultureInfo.InvariantCulture));
            if (count == 1) text.Append(Take(4).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else if (mode == 2)
        {
            var count = Take(9 + band * 2);
            for (; count >= 2; count -= 2)
            {
                var pair = Take(11);
                text.Append(alnum[pair / 45]).Append(alnum[pair % 45]);
            }

            if (count == 1) text.Append(alnum[Take(6)]);
        }
        else
        {
            Assert.Equal(4, mode);
            var count = Take(band == 0 ? 8 : 16);
            var bytes = new byte[count];
            for (var i = 0; i < count; i++) bytes[i] = (byte)Take(8);
            text.Append(Encoding.UTF8.GetString(bytes));
        }

        Assert.Equal(0, Take(Math.Min(4, stream.Count - cursor)));
        return text.ToString();
    }

    // ---------- Data Matrix ----------

    [Fact]
    public void DataMatrix_A_EncodesAsCodeword66WithRandomizedPad()
    {
        Assert.True(DataMatrixEncoder.TryBuildDataCodewords("A", out var data, out var symbol, out var error), error);
        Assert.Equal(10, symbol[0]);
        Assert.Equal(new byte[] { 66, 129, 70 }, data);
    }

    [Fact]
    public void DataMatrix_PadCodewords_FollowThe253StateAlgorithm()
    {
        // 14x14 holds 8 data codewords: 6 data, pad 129 at position 7, then 129 + (149*8 mod 253) + 1 = 310 -> 56.
        Assert.True(DataMatrixEncoder.TryBuildDataCodewords("ABCDEF", out var data, out var symbol, out _));
        Assert.Equal(14, symbol[0]);
        Assert.Equal(new byte[] { 66, 67, 68, 69, 70, 71, 129, 56 }, data);
    }

    [Fact]
    public void DataMatrix_DigitPairs_AndExtendedCharacters()
    {
        Assert.True(DataMatrixEncoder.TryBuildDataCodewords("123456", out var data, out _, out _));
        Assert.Equal(new byte[] { 142, 164, 186 }, data);

        Assert.True(DataMatrixEncoder.TryBuildDataCodewords("1A2", out data, out _, out _));
        Assert.Equal(new byte[] { 50, 66, 51 }, data);

        Assert.True(DataMatrixEncoder.TryBuildDataCodewords("\u00e9", out data, out _, out _));
        Assert.Equal(new byte[] { 235, 106, 129 }, data);
    }

    [Fact]
    public void DataMatrix_123456_MatchesPublishedErrorCorrection()
    {
        Assert.True(DataMatrixEncoder.TryBuildDataCodewords("123456", out var data, out var symbol, out _));
        var full = DataMatrixEncoder.AddEccAndInterleave(data, symbol);
        Assert.Equal(new byte[] { 142, 164, 186, 114, 25, 5, 88, 102 }, full);
    }

    [Fact]
    public void DataMatrix_ReedSolomon_CodewordsHaveZeroSyndromes()
    {
        var data = Enumerable.Range(1, 50).Select(i => (byte)(i * 11)).ToArray();
        foreach (var degree in new[] { 5, 12, 28, 62 })
        {
            var all = data.Concat(DataMatrixEncoder.ReedSolomonRemainder(data, degree)).Select(b => (int)b).ToArray();
            for (var r = 1; r <= degree; r++) Assert.Equal(0, Syndrome(all, r, 0x12D));
        }
    }

    [Fact]
    public void DataMatrix_SymbolTable_IsConsistent()
    {
        Assert.Equal(24, DataMatrixEncoder.Symbols.Length);
        foreach (var s in DataMatrixEncoder.Symbols)
        {
            var size = s[0];
            var regions = size / (s[4] + 2);
            Assert.Equal(size, regions * (s[4] + 2));
            var area = regions * s[4] * regions * s[4];
            var total = s[1] + s[2];
            Assert.True(area >= total * 8 && area - total * 8 <= 4, $"{size}x{size}: {area} modules for {total} codewords");
            Assert.Equal(0, s[2] % s[3]);
        }
    }

    [Fact]
    public void DataMatrix_Placement_CoversEveryModuleExactlyOnce()
    {
        foreach (var s in DataMatrixEncoder.Symbols)
        {
            var n = s[0] / (s[4] + 2) * s[4];
            var total = s[1] + s[2];
            var baseline = DataMatrixEncoder.Place(new byte[total], n, n, out var placedCount);
            Assert.Equal(total, placedCount);

            var seen = new bool[n, n];
            for (var bit = 1; bit <= 8; bit++)
            {
                var plane = DataMatrixEncoder.Place(Enumerable.Repeat((byte)(1 << (8 - bit)), total).ToArray(), n, n, out _);
                var count = 0;
                for (var r = 0; r < n; r++)
                {
                    for (var c = 0; c < n; c++)
                    {
                        if (!plane[r, c] || baseline[r, c]) continue;
                        Assert.False(seen[r, c], $"{s[0]}x{s[0]}: module ({r},{c}) used twice");
                        seen[r, c] = true;
                        count++;
                    }
                }

                Assert.Equal(total, count);
            }
        }
    }

    [Fact]
    public void DataMatrix_FixedCornerPattern_OnlyForNonMultipleOfEightSizes()
    {
        foreach (var s in DataMatrixEncoder.Symbols)
        {
            var n = s[0] / (s[4] + 2) * s[4];
            var baseline = DataMatrixEncoder.Place(new byte[s[1] + s[2]], n, n, out _);
            var fixedModules = baseline.Cast<bool>().Count(b => b);
            if (n * n % 8 == 4)
            {
                Assert.Equal(2, fixedModules);
                Assert.True(baseline[n - 1, n - 1] && baseline[n - 2, n - 2]);
            }
            else
            {
                Assert.Equal(0, fixedModules);
            }
        }
    }

    [Fact]
    public void DataMatrix_SymbolSelection_UsesSmallestSquare()
    {
        foreach (var s in DataMatrixEncoder.Symbols)
        {
            Assert.True(DataMatrixEncoder.TryEncode(new string('X', s[1]), out var fit, out var error), error);
            Assert.Equal(s[0], fit!.GetLength(0));
            if (s[0] < 144)
            {
                Assert.True(DataMatrixEncoder.TryEncode(new string('X', s[1] + 1), out var next, out _));
                Assert.True(next!.GetLength(0) > s[0]);
            }
        }

        Assert.False(DataMatrixEncoder.TryEncode(new string('X', 1559), out var none, out var tooLong));
        Assert.Null(none);
        Assert.False(string.IsNullOrEmpty(tooLong));
        Assert.True(DataMatrixEncoder.TryEncode(new string('7', 3116), out var digits, out _));
        Assert.Equal(144, digits!.GetLength(0));
        Assert.False(DataMatrixEncoder.TryEncode(new string('7', 3118), out _, out _));
        Assert.False(DataMatrixEncoder.TryEncode(string.Empty, out _, out _));
    }

    [Fact]
    public void DataMatrix_FinderAndClockTrack_AreCorrect()
    {
        Assert.True(DataMatrixEncoder.TryEncode("Data Matrix finder pattern check, 2026", out var m, out _));
        var size = m!.GetLength(0);
        for (var i = 0; i < size; i++)
        {
            Assert.True(m[i, 0]);
            Assert.True(m[size - 1, i]);
            Assert.Equal(i % 2 == 0, m[0, i]);
            Assert.Equal(i % 2 == 1, m[i, size - 1]);
        }
    }

    public static IEnumerable<object[]> DataMatrixPayloads()
    {
        yield return new object[] { "A" };
        yield return new object[] { "123456" };
        yield return new object[] { "1234567890123" };
        yield return new object[] { "Hello, World! 12345" };
        yield return new object[] { "Caf\u00e9 \u00dcber \u00ff" };
        yield return new object[] { "\u65e5\u672c\u8a9e \u00e9 \ud83d\ude00" };
        yield return new object[] { "\u0001\u0002 tab\there" };
        yield return new object[] { string.Concat(Enumerable.Range(0, 100).Select(i => (char)('A' + i % 26))) };
        yield return new object[] { string.Concat(Enumerable.Range(0, 500).Select(i => (char)(' ' + (i * 13) % 90))) };
        yield return new object[] { string.Concat(Enumerable.Range(0, 3000).Select(i => (char)('0' + (i * 7) % 10))) };
        yield return new object[] { string.Concat(Enumerable.Range(0, 1558).Select(i => (char)('a' + i % 26))) };
    }

    [Theory]
    [MemberData(nameof(DataMatrixPayloads))]
    public void DataMatrix_RoundTrips_ThroughIndependentDecoder(string payload)
    {
        Assert.True(DataMatrixEncoder.TryEncode(payload, out var matrix, out var error), error);
        Assert.Equal(payload, DecodeDataMatrix(matrix!));
    }

    [Fact]
    public void DataMatrix_RoundTrips_EverySymbolSize()
    {
        foreach (var s in DataMatrixEncoder.Symbols)
        {
            var payload = string.Concat(Enumerable.Range(0, s[1]).Select(i => (char)('A' + (i * 3 + s[0]) % 26)));
            Assert.True(DataMatrixEncoder.TryEncode(payload, out var matrix, out var error), error);
            Assert.Equal(s[0], matrix!.GetLength(0));
            Assert.Equal(payload, DecodeDataMatrix(matrix));
        }
    }

    private static string DecodeDataMatrix(bool[,] m)
    {
        var size = m.GetLength(0);
        var s = DataMatrixEncoder.Symbols.Single(x => x[0] == size);
        var span = s[4] + 2;
        var n = size / span * s[4];
        var total = s[1] + s[2];

        var mapping = new bool[n, n];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var r = y % span;
                var c = x % span;
                if (c == 0 || r == span - 1) Assert.True(m[y, x]);
                else if (r == 0) Assert.Equal(c % 2 == 0, m[y, x]);
                else if (c == span - 1) Assert.Equal(r % 2 == 1, m[y, x]);
                else mapping[y / span * s[4] + r - 1, x / span * s[4] + c - 1] = m[y, x];
            }
        }

        // Invert the placement: bit-plane b / index-bit j probes give each module's (codeword, bit).
        var baseline = DataMatrixEncoder.Place(new byte[total], n, n, out _);
        var codewords = new int[total];
        for (var bit = 1; bit <= 8; bit++)
        {
            var plane = DataMatrixEncoder.Place(Enumerable.Repeat((byte)(1 << (8 - bit)), total).ToArray(), n, n, out _);
            var index = new int[n, n];
            for (var j = 0; j < 12; j++)
            {
                var probe = new byte[total];
                for (var k = 0; k < total; k++) probe[k] = ((k >> j) & 1) != 0 ? (byte)(1 << (8 - bit)) : (byte)0;
                var placed = DataMatrixEncoder.Place(probe, n, n, out _);
                for (var r = 0; r < n; r++)
                {
                    for (var c = 0; c < n; c++)
                    {
                        if (placed[r, c] && plane[r, c] && !baseline[r, c]) index[r, c] |= 1 << j;
                    }
                }
            }

            for (var r = 0; r < n; r++)
            {
                for (var c = 0; c < n; c++)
                {
                    if (!plane[r, c] || baseline[r, c]) continue;
                    if (mapping[r, c]) codewords[index[r, c]] |= 1 << (8 - bit);
                }
            }
        }

        for (var r = 0; r < n; r++)
        {
            for (var c = 0; c < n; c++)
            {
                if (baseline[r, c]) Assert.True(mapping[r, c]);
            }
        }

        var blocks = s[3];
        for (var b = 0; b < blocks; b++)
        {
            var whole = new List<int>();
            for (var k = b; k < s[1]; k += blocks) whole.Add(codewords[k]);
            var eccPerBlock = s[2] / blocks;
            for (var k = 0; k < eccPerBlock; k++) whole.Add(codewords[s[1] + b + k * blocks]);
            for (var r = 1; r <= eccPerBlock; r++) Assert.Equal(0, Syndrome(whole, r, 0x12D));
        }

        var bytes = new List<byte>();
        var utf8 = false;
        for (var i = 0; i < s[1]; i++)
        {
            var cw = codewords[i];
            if (cw == 129) break;
            if (cw >= 1 && cw <= 128) bytes.Add((byte)(cw - 1));
            else if (cw >= 130 && cw <= 229)
            {
                var pair = cw - 130;
                bytes.Add((byte)('0' + pair / 10));
                bytes.Add((byte)('0' + pair % 10));
            }
            else if (cw == 235) bytes.Add((byte)(codewords[++i] + 127));
            else if (cw == 241)
            {
                Assert.Equal(27, codewords[++i]);
                utf8 = true;
            }
            else Assert.Fail($"Unexpected codeword {cw}");
        }

        return (utf8 ? Encoding.UTF8 : Encoding.Latin1).GetString(bytes.ToArray());
    }
}
