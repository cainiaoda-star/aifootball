namespace AiFootBall.Core.Models;

/// <summary>
/// <c>SaveMilkAsync</c> 在组计划之前做的单场隔离。夹具与正式落库共用这一份，避免测试另写一套闸。
/// </summary>
public static class MilkRoundQuarantine
{
    public readonly record struct Result(
        System.Collections.Generic.IReadOnlyList<long> QuarantineMatchIds,
        bool RunFatal,
        string? FatalDetail,
        int Dropped,
        bool NoPublishable);

    public static Result Apply(MilkBuildResult build)
    {
        var part = MilkLedgerIsolation.Partition(MilkProbScale.Verify(build.ProbSnapshots));
        var before = build.Picks.Count;
        var dropped = MilkLedgerIsolation.RemovePicks(build.Picks, part.QuarantineMatchIds);
        var none = MilkLedgerIsolation.NoPublishableLeft(
            before, build.Picks.Count, part.QuarantineMatchIds.Count);
        return new Result(part.QuarantineMatchIds, part.RunFatal, part.FatalDetail, dropped, none);
    }
}
