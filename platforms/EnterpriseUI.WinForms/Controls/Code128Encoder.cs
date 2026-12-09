using System;
using System.Collections.Generic;

namespace EnterpriseUI.WinForms;

/// <summary>ISO/IEC 15417 Code 128 encoder using subsets B and C with checksum and stop pattern.</summary>
internal static class Code128Encoder
{
    private const int StartB = 104, StartC = 105, CodeB = 100, CodeC = 99, Stop = 106;

    /// <summary>Bar/space element widths (bar first) for symbol values 0-106; the stop pattern has 7 elements.</summary>
    private static readonly string[] Patterns =
    {
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112"
    };

    /// <summary>Quiet zone required on each side, in modules.</summary>
    public const int QuietZoneModules = 10;

    /// <summary>Encodes <paramref name="text"/> into alternating bar/space module widths starting with a bar.</summary>
    public static bool TryEncode(string text, out int[]? elements, out string? error)
    {
        elements = null;
        if (string.IsNullOrEmpty(text))
        {
            error = "Code 128 needs a non-empty payload.";
            return false;
        }

        foreach (var ch in text)
        {
            if (ch < 32 || ch > 126)
            {
                error = "Code 128 (subsets B and C) supports printable ASCII characters only.";
                return false;
            }
        }

        var codes = new List<int>(text.Length + 3);
        var subset = '\0';
        var i = 0;
        while (i < text.Length)
        {
            var run = DigitRun(text, i);
            var useC = subset == 'C' ? run >= 2 : run >= (subset == '\0' ? 4 : 6);
            if (useC)
            {
                if (subset != 'C')
                {
                    if ((run & 1) == 1)
                    {
                        if (subset == '\0') { codes.Add(StartB); subset = 'B'; }
                        codes.Add(text[i] - 32);
                        i++;
                    }

                    codes.Add(subset == '\0' ? StartC : CodeC);
                    subset = 'C';
                }

                codes.Add((text[i] - '0') * 10 + (text[i + 1] - '0'));
                i += 2;
            }
            else
            {
                if (subset == '\0') codes.Add(StartB);
                else if (subset == 'C') codes.Add(CodeB);
                subset = 'B';
                codes.Add(text[i] - 32);
                i++;
            }
        }

        var checksum = codes[0];
        for (var k = 1; k < codes.Count; k++) checksum += codes[k] * k;
        codes.Add(checksum % 103);
        codes.Add(Stop);

        var result = new List<int>(codes.Count * 6 + 1);
        foreach (var code in codes)
        {
            foreach (var width in Patterns[code]) result.Add(width - '0');
        }

        elements = result.ToArray();
        error = null;
        return true;
    }

    private static int DigitRun(string text, int start)
    {
        var n = 0;
        while (start + n < text.Length && text[start + n] >= '0' && text[start + n] <= '9') n++;
        return n;
    }
}
