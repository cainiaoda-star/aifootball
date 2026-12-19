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
}