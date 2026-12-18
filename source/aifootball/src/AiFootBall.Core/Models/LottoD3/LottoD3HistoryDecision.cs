namespace AiFootBall.Core.Models.LottoD3;

/// <summary>读近 N 期 DrawExt 的形态与调节模式，判定本期架构/模式。</summary>
public static class LottoD3HistoryDecision
{
    public sealed record ArchDecision(string ArchCode, byte RecentSingleCount, byte RecentPairCount, string Reason);

    public sealed record ModeDecision(string ModeCode, string RecentModeTrail, string Reason);

    public static ArchDecision DecideArch(IReadOnlyList<string> recentArchCodes, int window = 10)
    {
        var slice = recentArchCodes.Take(window).ToList();
        var single = (byte)slice.Count(x => x == LottoD3ArchCodes.Single);
        var pair = (byte)slice.Count(x => x == LottoD3ArchCodes.Pair);
        var triple = (byte)slice.Count(x => x == LottoD3ArchCodes.Triple);
        string arch;
        string reason;
        if (pair + triple >= single && pair >= triple)
        {
            arch = LottoD3ArchCodes.Pair;
            reason = $"近{slice.Count}期双同/三同偏多({pair}+{triple})，倾向组三五行态";
        }
        else
        {
            arch = LottoD3ArchCodes.Single;
            reason = $"近{slice.Count}期单一架构占优({single})";
        }
        return new ArchDecision(arch, single, pair, reason);
    }

    public static ModeDecision DecideMode(IReadOnlyList<string?> recentModes, int window = 6)
    {
        var trail = recentModes.Take(window)
            .Select(m => string.IsNullOrWhiteSpace(m) ? LottoD3AdjustModes.DirectCtrl : m!)
            .ToList();
        var trailCsv = string.Join(",", trail);
        var direct = trail.Count(m => m == LottoD3AdjustModes.DirectCtrl);
        var shengFull = trail.Count(m => m is LottoD3AdjustModes.ShengKe or LottoD3AdjustModes.FullOut);

        string mode;
        string reason;
        if (direct >= 3)
        {
            mode = LottoD3AdjustModes.ShengKe;
            reason = "近期多直接克制，轮转生克";
        }
        else if (shengFull >= 3)
        {
            mode = LottoD3AdjustModes.DirectCtrl;
            reason = "近期多生克/完整，轮转直接克制";
        }
        else if (trail.FirstOrDefault() == LottoD3AdjustModes.Balance)
        {
            mode = LottoD3AdjustModes.FullOut;
            reason = "上期制衡，本期完整出号";
        }
        else
        {
            mode = LottoD3AdjustModes.Balance;
            reason = "默认制衡保护核心";
        }
        return new ModeDecision(mode, trailCsv, reason);
    }
}