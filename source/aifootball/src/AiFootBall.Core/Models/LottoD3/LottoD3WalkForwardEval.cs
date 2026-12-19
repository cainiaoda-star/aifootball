namespace AiFootBall.Core.Models.LottoD3;

public static class LottoD3WalkForwardEval
{
    public sealed record DrawEvalInput(
        string Issue,
        DateOnly DrawDate,
        int D1, int D2, int D3,
        string ArchCode,
        string? ModeCode,
        char WxH, char WxT, char WxU);

    public sealed record Summary(
        int WalkForwardSamples,
        string FirstEvalIssue,
        string LastEvalIssue,
        int DirectHits,
        int WxHits,
        int ArchHits,
        int ModeHits,
        int GroupHits,
        double DirectHitRate,
        double WxConfigHitRate,
        double ArchHitRate,
        double ModeHitRate,
        double GroupHitRate);

    public static Summary Run(
        IReadOnlyList<DrawEvalInput> draws,
        LottoD3FilterProfileDto? filterProfile,
        bool pdfMicroTune = true)
    {
        var histArch = new List<string>();
        var histModes = new List<string?>();
        var direct = 0;
        var wx = 0;
        var archHit = 0;
        var modeHit = 0;
        var group = 0;
        var samples = 0;
        var firstIssue = "";
        var lastIssue = "";

        foreach (var d in draws)
        {
            histArch.Add(d.ArchCode);
            histModes.Add(d.ModeCode);

            if (histArch.Count <= 1) continue;

            var recentArch = histArch.Take(histArch.Count - 1).TakeLast(12).ToList();
            var recentModes = histModes.Take(histModes.Count - 1).TakeLast(12).ToList();
            var plan = LottoD3PipelinePlanner.Build(
                d.DrawDate, recentArch, recentModes, filterProfile, pdfMicroTune: pdfMicroTune);
            var primary = plan.Candidates.FirstOrDefault(c => c.Primary);
            if (primary == default) continue;

            var row = LottoD3BacktestMath.Compare(
                d.Issue,
                plan.Arch.ArchCode,
                plan.Mode.ModeCode,
                plan.WxH, plan.WxT, plan.WxU,
                d.ArchCode,
                d.ModeCode,
                d.WxH, d.WxT, d.WxU,
                d.D1, d.D2, d.D3,
                primary.H, primary.T, primary.U);

            samples++;
            if (samples == 1) firstIssue = d.Issue;
            lastIssue = d.Issue;
            if (row.DirectHit) direct++;
            if (row.WxConfigHit) wx++;
            if (string.Equals(plan.Arch.ArchCode, d.ArchCode, StringComparison.OrdinalIgnoreCase)) archHit++;
            if (string.Equals(plan.Mode.ModeCode, d.ModeCode, StringComparison.OrdinalIgnoreCase)) modeHit++;
            if (row.GroupHit) group++;
        }

        return new Summary(
            samples,
            firstIssue,
            lastIssue,
            direct,
            wx,
            archHit,
            modeHit,
            group,
            samples > 0 ? Math.Round(100.0 * direct / samples, 2) : 0,
            samples > 0 ? Math.Round(100.0 * wx / samples, 2) : 0,
            samples > 0 ? Math.Round(100.0 * archHit / samples, 2) : 0,
            samples > 0 ? Math.Round(100.0 * modeHit / samples, 2) : 0,
            samples > 0 ? Math.Round(100.0 * group / samples, 2) : 0);
    }

    public sealed record TopNHitRow(int N, int Hits, double HitRatePct, double RandomBaselinePct);

    public sealed record SetMetricsSummary(
        int WalkForwardSamples,
        string FirstEvalIssue,
        string LastEvalIssue,
        Summary BaselinePrimary,
        int SixPoolHits,
        double SixPoolHitRatePct,
        double SixPoolRandomBaselinePct,
        double AvgSixPoolDigitCount,
        int WxExpandedHits,
        double WxExpandedHitRatePct,
        double WxExpandedRandomBaselinePct,
        IReadOnlyList<TopNHitRow> TopNDirect,
        IReadOnlyList<TopNHitRow> TopNGroup,
        int NaturalCandidateCount,
        int NaturalDirectHits,
        double NaturalDirectHitRatePct);

    private static readonly int[] DefaultTopN = [1, 5, 10, 20, 50];

    public static SetMetricsSummary RunSetMetrics(
        IReadOnlyList<DrawEvalInput> draws,
        LottoD3FilterProfileDto? filterProfile,
        bool pdfMicroTune = true)
    {
        var histArch = new List<string>();
        var histModes = new List<string?>();
        var samples = 0;
        var firstIssue = "";
        var lastIssue = "";

        var sixHits = 0;
        var wxExpHits = 0;
        var poolSizeSum = 0;
        var poolRandomRateSum = 0.0;
        var wxExpandCountSum = 0;
        var naturalCandTotal = 0;

        var topNDirectHits = DefaultTopN.ToDictionary(n => n, n => 0);
        var topNGroupHits = DefaultTopN.ToDictionary(n => n, n => 0);
        var naturalDirectHits = 0;

        var direct = 0;
        var wx = 0;
        var archHit = 0;
        var modeHit = 0;
        var group = 0;

        foreach (var d in draws)
        {
            histArch.Add(d.ArchCode);
            histModes.Add(d.ModeCode);

            if (histArch.Count <= 1) continue;

            var recentArch = histArch.Take(histArch.Count - 1).TakeLast(12).ToList();
            var recentModes = histModes.Take(histModes.Count - 1).TakeLast(12).ToList();
            var plan = LottoD3PipelinePlanner.Build(
                d.DrawDate, recentArch, recentModes, filterProfile, pdfMicroTune: pdfMicroTune);
            var primary = plan.Candidates.FirstOrDefault(c => c.Primary);
            if (primary == default) continue;

            var row = LottoD3BacktestMath.Compare(
                d.Issue,
                plan.Arch.ArchCode,
                plan.Mode.ModeCode,
                plan.WxH, plan.WxT, plan.WxU,
                d.ArchCode,
                d.ModeCode,
                d.WxH, d.WxT, d.WxU,
                d.D1, d.D2, d.D3,
                primary.H, primary.T, primary.U);

            samples++;
            if (samples == 1) firstIssue = d.Issue;
            lastIssue = d.Issue;
            if (row.DirectHit) direct++;
            if (row.WxConfigHit) wx++;
            if (string.Equals(plan.Arch.ArchCode, d.ArchCode, StringComparison.OrdinalIgnoreCase)) archHit++;
            if (string.Equals(plan.Mode.ModeCode, d.ModeCode, StringComparison.OrdinalIgnoreCase)) modeHit++;
            if (row.GroupHit) group++;

            var pool = LottoD3SetHitMath.ParsePoolDigits(plan.SixPool.DigitsCsv);
            poolSizeSum += pool.Count;
            poolRandomRateSum += LottoD3SetHitMath.RandomPoolCoverRate(pool.Count);
            if (LottoD3SetHitMath.SixPoolCoversDraw(pool, d.D1, d.D2, d.D3)) sixHits++;

            var fullExpand = LottoD3WuxingMath.ExpandDirect(plan.WxH, plan.WxT, plan.WxU, 10000);
            wxExpandCountSum += fullExpand.Count;
            if (LottoD3SetHitMath.DrawInExpandedWx(plan.WxH, plan.WxT, plan.WxU, d.D1, d.D2, d.D3))
                wxExpHits++;

            foreach (var n in DefaultTopN)
            {
                if (LottoD3SetHitMath.TopNDirectHit(plan.Candidates, n, d.D1, d.D2, d.D3))
                    topNDirectHits[n]++;
                if (LottoD3SetHitMath.TopNGroupHit(plan.Candidates, n, d.D1, d.D2, d.D3))
                    topNGroupHits[n]++;
            }

            naturalCandTotal += plan.Candidates.Count;
            if (LottoD3SetHitMath.TopNDirectHit(plan.Candidates, plan.Candidates.Count, d.D1, d.D2, d.D3))
                naturalDirectHits++;
        }

        var avgPool = samples > 0 ? (double)poolSizeSum / samples : 0;
        var sixRandom = samples > 0 ? Math.Round(poolRandomRateSum / samples, 2) : 0;
        var avgExpand = samples > 0 ? (double)wxExpandCountSum / samples : 0;
        var wxRandom = Math.Round(avgExpand / 10.0, 2);

        var baseline = new Summary(
            samples,
            firstIssue,
            lastIssue,
            direct,
            wx,
            archHit,
            modeHit,
            group,
            samples > 0 ? Math.Round(100.0 * direct / samples, 2) : 0,
            samples > 0 ? Math.Round(100.0 * wx / samples, 2) : 0,
            samples > 0 ? Math.Round(100.0 * archHit / samples, 2) : 0,
            samples > 0 ? Math.Round(100.0 * modeHit / samples, 2) : 0,
            samples > 0 ? Math.Round(100.0 * group / samples, 2) : 0);

        var naturalN = samples > 0 ? (int)Math.Round((double)naturalCandTotal / samples) : 0;

        static double Rate(int hits, int n) => n > 0 ? Math.Round(100.0 * hits / n, 2) : 0;

        List<TopNHitRow> Rows(Dictionary<int, int> map, int total) =>
            DefaultTopN.Select(n => new TopNHitRow(
                n,
                map[n],
                Rate(map[n], total),
                Math.Round(LottoD3SetHitMath.RandomTopNDirectRate(n), 2))).ToList();

        List<TopNHitRow> GroupRows(Dictionary<int, int> map, int total) =>
            DefaultTopN.Select(n => new TopNHitRow(
                n,
                map[n],
                Rate(map[n], total),
                Math.Round(LottoD3SetHitMath.RandomTopNDirectRate(n), 2))).ToList();

        return new SetMetricsSummary(
            samples,
            firstIssue,
            lastIssue,
            baseline,
            sixHits,
            Rate(sixHits, samples),
            Math.Round(sixRandom, 2),
            Math.Round(avgPool, 2),
            wxExpHits,
            Rate(wxExpHits, samples),
            wxRandom,
            Rows(topNDirectHits, samples),
            GroupRows(topNGroupHits, samples),
            naturalN,
            naturalDirectHits,
            Rate(naturalDirectHits, samples));
    }
}