namespace AiFootBall.Core.Models.LottoD3;

/// <summary>纯函数：日历 + 历史 → 架构/模式/五行配置/候选（便于单测）。</summary>
public static class LottoD3PipelinePlanner
{
    public sealed record Plan(
        LottoD3SolarCalendar.DayCalendar Calendar,
        LottoD3CoreResolver.CoreDecision Core,
        LottoD3HistoryDecision.ArchDecision Arch,
        LottoD3HistoryDecision.ModeDecision Mode,
        char[] Chain,
        char WxH, char WxT, char WxU,
        string FormulaRef,
        LottoD3DigitPoolBuilder.SixCompound SixPool,
        List<(int H, int T, int U, decimal Score, bool Primary, bool FilterPassed)> Candidates);

    public static Plan Build(
        DateOnly drawDate,
        IReadOnlyList<string> recentArchCodes,
        IReadOnlyList<string?> recentModes,
        LottoD3FilterProfileDto? filterProfile,
        int maxCandidates = 128,
        bool pdfMicroTune = true)
    {
        var cal = LottoD3SolarCalendar.Compute(drawDate);
        var core = pdfMicroTune
            ? LottoD3CoreResolver.Resolve(cal.DayWuxing1, cal.DayWuxing2, cal.DayWuxing3)
            : LottoD3CoreResolver.ResolveLegacy(cal.DayWuxing1, cal.DayWuxing2, cal.DayWuxing3);
        var arch = LottoD3HistoryDecision.DecideArch(recentArchCodes);
        var mode = LottoD3HistoryDecision.DecideMode(recentModes);
        var chain = LottoD3WuxingMath.BuildShengChain(core.CoreWuxing);
        var (wxH, wxT, wxU, formulaRef) = LottoD3WuxingMath.PickFormulaTriple(
            core.CoreWuxing, core.InfluenceWuxing, mode.ModeCode, chain, pdfMicroTune);
        (wxH, wxT, wxU) = LottoD3WuxingMath.ApplyArchShape(arch.ArchCode, wxH, wxT, wxU);

        var expanded = LottoD3WuxingMath.ExpandDirect(wxH, wxT, wxU, maxCandidates * 2);
        var list = new List<(int, int, int, decimal, bool, bool)>();
        var rank = 0;
        foreach (var x in expanded)
        {
            var fr = LottoD3FilterEngine.Evaluate(x.H, x.T, x.U, filterProfile);
            if (!fr.Passed) continue;
            list.Add((x.H, x.T, x.U, 100m - rank, false, true));
            rank++;
            if (list.Count >= maxCandidates) break;
        }

        if (list.Count == 0 && expanded.Count > 0)
        {
            var x = expanded[0];
            list.Add((x.H, x.T, x.U, 50m, false, false));
        }

        if (list.Count > 0)
        {
            var top = list[0];
            list[0] = (top.Item1, top.Item2, top.Item3, top.Item4 + 10m, true, top.Item6);
        }

        var pool = LottoD3DigitPoolBuilder.BuildSixCompound(wxH, wxT, wxU);
        return new Plan(cal, core, arch, mode, chain, wxH, wxT, wxU, formulaRef, pool, list);
    }
}