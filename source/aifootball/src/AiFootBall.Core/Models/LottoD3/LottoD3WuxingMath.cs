namespace AiFootBall.Core.Models.LottoD3;

/// <summary>PDF 五行—数字与相生链、组号位次展开（纯函数，无 I/O）。</summary>
public static class LottoD3WuxingMath
{
    /// <summary>相生序：水→木→火→土→金。</summary>
    private static readonly char[] ShengCycle = ['W', 'M', 'F', 'T', 'G'];

    private static readonly Dictionary<char, char[]> DigitByWuxing = new()
    {
        ['W'] = ['1', '6'],
        ['F'] = ['2', '7'],
        ['M'] = ['3', '8'],
        ['G'] = ['4', '9'],
        ['T'] = ['5', '0'],
    };

    private static readonly Dictionary<int, char> DigitToWx = new()
    {
        [0] = 'T', [5] = 'T',
        [1] = 'W', [6] = 'W',
        [2] = 'F', [7] = 'F',
        [3] = 'M', [8] = 'M',
        [4] = 'G', [9] = 'G',
    };

    /// <summary>日尾数五行（与号码五行映射一致）。</summary>
    public static char DayTailWuxing(int solarDay)
    {
        var d = Math.Clamp(solarDay, 1, 31) % 10;
        return DigitToWx[d];
    }

    public static char DigitWuxing(int digit) =>
        DigitToWx.GetValueOrDefault(digit, 'T');

    public static string WuxingArch(IReadOnlyList<char> slotWx)
    {
        if (slotWx.Count != 3) throw new ArgumentException("需要三位五行槽位");
        var distinct = slotWx.Distinct().Count();
        return distinct switch
        {
            1 => LottoD3ArchCodes.Triple,
            2 => LottoD3ArchCodes.Pair,
            _ => LottoD3ArchCodes.Single
        };
    }

    public static char[] BuildShengChain(char core)
    {
        var idx = Array.IndexOf(ShengCycle, core);
        if (idx < 0) idx = 0;
        var chain = new char[5];
        for (var i = 0; i < 5; i++)
            chain[i] = ShengCycle[(idx + i) % ShengCycle.Length];
        return chain;
    }

    /// <summary>从相生链按调节模式取三位配置（百十个顺序）。</summary>
    public static (char WxH, char WxT, char WxU, string FormulaRef) PickFormulaTriple(
        char core, char influence, string modeCode, char[] chain)
    {
        if (chain.Length != 5) throw new ArgumentException("链长度须为 5");
        return modeCode switch
        {
            LottoD3AdjustModes.DirectCtrl => (chain[0], chain[2], chain[3], "ACD"),
            LottoD3AdjustModes.ShengKe => (chain[4], chain[0], chain[2], "EAC"),
            LottoD3AdjustModes.FullOut => (chain[0], chain[1], chain[2], "ABC"),
            LottoD3AdjustModes.Balance => (chain[4], chain[2], chain[1], "ECB"),
            _ => (chain[0], chain[2], chain[4], "ACE")
        };
    }

    public static IEnumerable<int> DigitsForWuxing(char wx) =>
        DigitByWuxing.TryGetValue(wx, out var ds)
            ? ds.Select(c => c - '0')
            : Enumerable.Empty<int>();

    /// <summary>三位五行配置笛卡尔积展开直选候选（上限防炸）。</summary>
    public static List<(int H, int T, int U)> ExpandDirect(char wxH, char wxT, char wxU, int maxCount = 512)
    {
        var hs = DigitsForWuxing(wxH).ToList();
        var ts = DigitsForWuxing(wxT).ToList();
        var us = DigitsForWuxing(wxU).ToList();
        var list = new List<(int, int, int)>();
        foreach (var h in hs)
        foreach (var t in ts)
        foreach (var u in us)
        {
            list.Add((h, t, u));
            if (list.Count >= maxCount) return list;
        }
        return list;
    }

    public static string NumberKey(int h, int t, int u) => $"{h}{t}{u}";

    public static string GroupKey(int h, int t, int u)
    {
        var a = new[] { h, t, u };
        Array.Sort(a);
        return $"{a[0]}{a[1]}{a[2]}";
    }

    public static string FormCodeFromDigits(int h, int t, int u)
    {
        if (h == t && t == u) return LottoD3FormCodes.Leopard;
        if (h == t || h == u || t == u) return LottoD3FormCodes.Group3;
        return LottoD3FormCodes.Group6;
    }
}