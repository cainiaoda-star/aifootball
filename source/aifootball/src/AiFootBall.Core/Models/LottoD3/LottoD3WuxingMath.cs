namespace AiFootBall.Core.Models.LottoD3;

/// <summary>PDF 五行—数字与相生链、组号位次展开（纯函数，无 I/O）。</summary>
public static class LottoD3WuxingMath
{
    /// <summary>相生序：水→木→火→土→金。</summary>
    private static readonly char[] ShengCycle = ['W', 'M', 'F', 'T', 'G'];

    private static readonly Dictionary<char, char> ShengChild = new()
    {
        ['W'] = 'M', ['M'] = 'F', ['F'] = 'T', ['T'] = 'G', ['G'] = 'W'
    };

    private static readonly Dictionary<char, char> KeVictim = new()
    {
        ['W'] = 'F', ['F'] = 'G', ['G'] = 'M', ['M'] = 'T', ['T'] = 'W'
    };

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

    public static string WuxingLetterToZh(char wx) => wx switch
    {
        'W' => "水",
        'M' => "木",
        'F' => "火",
        'T' => "土",
        'G' => "金",
        _ => wx.ToString()
    };

    public static string FormatDrawWuxingZh(char wxH, char wxT, char wxU) =>
        $"{WuxingLetterToZh(wxH)}{WuxingLetterToZh(wxT)}{WuxingLetterToZh(wxU)}";

    /// <summary>开奖位五行相对当日核心五行的关系（见 <see cref="LottoD3CoreRelation"/>）。</summary>
    public static string RelationToDayCore(char digitWx, char coreWx)
    {
        if (digitWx == coreWx) return LottoD3CoreRelation.Same;
        if (ShengChild.TryGetValue(coreWx, out var sheng) && sheng == digitWx)
            return LottoD3CoreRelation.CoreGeneratesDigit;
        if (ShengChild.TryGetValue(digitWx, out var parent) && parent == coreWx)
            return LottoD3CoreRelation.DigitGeneratesCore;
        if (KeVictim.TryGetValue(coreWx, out var ke) && ke == digitWx)
            return LottoD3CoreRelation.CoreConquersDigit;
        if (KeVictim.TryGetValue(digitWx, out var conqueror) && conqueror == coreWx)
            return LottoD3CoreRelation.DigitConquersCore;
        return LottoD3CoreRelation.Same;
    }

    public static string FormatCoreRelationPath(char wxH, char wxT, char wxU, char coreWx) =>
        $"{RelationToDayCore(wxH, coreWx)}/{RelationToDayCore(wxT, coreWx)}/{RelationToDayCore(wxU, coreWx)}";

    public static char ResolveDayCoreWuxing(DateOnly drawDate)
    {
        var cal = LottoD3SolarCalendar.Compute(drawDate);
        return LottoD3CoreResolver.Resolve(cal.DayWuxing1, cal.DayWuxing2, cal.DayWuxing3).CoreWuxing;
    }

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

    /// <summary>当日核相生链上某五行的位次（1＝核本身，5＝链末）。</summary>
    public static int WuxingRankInCoreChain(char digitWx, char coreWx)
    {
        var chain = BuildShengChain(coreWx);
        var idx = Array.IndexOf(chain, digitWx);
        return idx >= 0 ? idx + 1 : 0;
    }

    /// <summary>百十个红球五行在核链上的位次串，如 864 火核 →「543」。</summary>
    public static string FormatRankPath(int h, int t, int u, char coreWx) =>
        FormatRankPath(DigitWuxing(h), DigitWuxing(t), DigitWuxing(u), coreWx);

    public static string FormatRankPath(char wxH, char wxT, char wxU, char coreWx)
    {
        var chain = BuildShengChain(coreWx);
        return $"{RankAt(wxH)}{RankAt(wxT)}{RankAt(wxU)}";

        int RankAt(char wx)
        {
            var i = Array.IndexOf(chain, wx);
            return i >= 0 ? i + 1 : 0;
        }
    }

    /// <summary>从相生链按调节模式取三位配置（百十个顺序）。</summary>
    public static (char WxH, char WxT, char WxU, string FormulaRef) PickFormulaTriple(
        char core, char influence, string modeCode, char[] chain, bool pdfMicroTune = true)
    {
        if (chain.Length != 5) throw new ArgumentException("链长度须为 5");
        if (!pdfMicroTune)
            return PickFormulaTripleLegacy(modeCode, chain);

        return modeCode switch
        {
            LottoD3AdjustModes.DirectCtrl => (chain[0], chain[2], chain[3], "ACD"),
            LottoD3AdjustModes.ShengKe => PickShengKeTriple(core, influence, chain),
            LottoD3AdjustModes.FullOut => (chain[0], chain[1], chain[2], "ABC"),
            LottoD3AdjustModes.Balance => PickBalanceTriple(influence, chain),
            _ => (chain[0], chain[2], chain[4], "ACE")
        };
    }

    /// <summary>微调前公式位（固定 EAC/ECB，无生克木火金）。</summary>
    public static (char WxH, char WxT, char WxU, string FormulaRef) PickFormulaTripleLegacy(
        string modeCode, char[] chain)
    {
        return modeCode switch
        {
            LottoD3AdjustModes.DirectCtrl => (chain[0], chain[2], chain[3], "ACD"),
            LottoD3AdjustModes.ShengKe => (chain[4], chain[0], chain[2], "EAC"),
            LottoD3AdjustModes.FullOut => (chain[0], chain[1], chain[2], "ABC"),
            LottoD3AdjustModes.Balance => (chain[4], chain[2], chain[1], "ECB"),
            _ => (chain[0], chain[2], chain[4], "ACE")
        };
    }

    /// <summary>PDF 组三/豹子五行态：在链式三位上叠架构（两位同 / 三位同）。</summary>
    public static (char WxH, char WxT, char WxU) ApplyArchShape(string archCode, char wxH, char wxT, char wxU)
    {
        if (archCode == LottoD3ArchCodes.Pair)
            return (wxH, wxT, wxT);
        if (archCode == LottoD3ArchCodes.Triple)
            return (wxH, wxH, wxH);
        return (wxH, wxT, wxU);
    }

    private static (char, char, char, string) PickShengKeTriple(char core, char influence, char[] chain)
    {
        // PDF 木火金：母行生火克金 → 链上母位 + 核 + 影响元
        if (KeVictim.GetValueOrDefault(core) == influence)
        {
            var parent = ShengParent(core);
            var pi = Array.IndexOf(chain, parent);
            var ii = Array.IndexOf(chain, influence);
            if (pi >= 0 && ii >= 0)
                return (chain[pi], chain[0], chain[ii], "MHF");
        }

        return (chain[4], chain[0], chain[2], "EAC");
    }

    private static (char, char, char, string) PickBalanceTriple(char influence, char[] chain)
    {
        // PDF 制衡：火土金（链首三段）或 金木木（影响为木时末段双同）
        if (influence == 'M')
            return ('G', 'M', 'M', "GMM");
        return (chain[0], chain[1], chain[2], "FTG");
    }

    private static char ShengParent(char wx)
    {
        var idx = Array.IndexOf(ShengCycle, wx);
        if (idx < 0) return wx;
        return ShengCycle[(idx + ShengCycle.Length - 1) % ShengCycle.Length];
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

    public static string FormatDrawFormZh(int h, int t, int u) =>
        FormCodeFromDigits(h, t, u) switch
        {
            LottoD3FormCodes.Leopard => "豹子",
            LottoD3FormCodes.Group3 => "组三",
            _ => "组六"
        };
}