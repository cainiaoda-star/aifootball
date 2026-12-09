namespace AiFootBall.SaveChain;

/// <summary>
/// 一个阶段的在售源场次和 SaveMilkAsync 输入是同一组场次。
/// 不预写拒绝行。产品源侧校验仍要求：源里的场要么在输入里，要么有真实拒绝证据。
/// </summary>
public sealed class SaveChainPhase
{
    public SaveChainPhase(
        string name, long[] matches, bool requiresPriorSuccess, string expected, string note,
        decimal bfImpliedSum = SaveChainPhases.StandardBfImplied)
    {
        Name = name;
        Matches = matches;
        RequiresPriorSuccess = requiresPriorSuccess;
        Expected = expected;
        Note = note;
        BfImpliedSum = bfImpliedSum;
    }

    public string Name { get; }

    /// <summary>在售合成卡和传入 SaveMilkAsync 的场次。两个用途读这一份数组。</summary>
    public long[] Matches { get; }

    public long[] SourceMatches => Matches;

    public long[] InputMatches => Matches;

    public bool RequiresPriorSuccess { get; }

    public string Expected { get; }

    public string Note { get; }

    /// <summary>比分合成赔率的 Σ(1/赔率)。引擎去水仍用固定水位 1.410，这里不改那个常数。</summary>
    public decimal BfImpliedSum { get; }
}

public static class SaveChainPhases
{
    /// <summary>与比分固定水位相同。逐档去水后 MarketPct 合计约 100。</summary>
    public const decimal StandardBfImplied = 1.410m;

    /// <summary>
    /// MilkProbScale 记录的当场 Σ(1/赔率)。固定水位仍是 1.410，比分 MarketPct 合计约 103.5。
    /// </summary>
    public const decimal WideBfImplied = 1.459m;

    public static readonly SaveChainPhase A = new(
        "A", new[] { SaveChainRunner.NormalMatch }, false, "success",
        "只播种并输入 101。不留下 102、103 的在售卡。");

    public static readonly SaveChainPhase B = new(
        "B", new[] { SaveChainRunner.NormalMatch, SaveChainRunner.UnnormalizedMatch, SaveChainRunner.UnitMatch },
        false, "success-only-101",
        "三场都在输入里。102、103 的概率在构建后扰动，由产品隔离。不预写拒绝。");

    public static readonly SaveChainPhase CPrior = new(
        "C-prior", new[] { SaveChainRunner.NormalMatch }, false, "success",
        "先发布 101，作为后面的上一成功榜。");

    public static readonly SaveChainPhase CAfter = new(
        "C-after", new[] { SaveChainRunner.UnnormalizedMatch, SaveChainRunner.UnitMatch }, true, "unpublished",
        "源侧只留 102、103。不删上一轮 Pick、Run、RunDate。两场被隔离后不发布。");

    public static readonly SaveChainPhase DPrior = new(
        "D-prior", new[] { SaveChainRunner.NormalMatch }, false, "success",
        "先发布 101。源侧没有 102、103。");

    public static readonly SaveChainPhase DFault = new(
        "D-fault", new[] { SaveChainRunner.NormalMatch }, true, "transaction-fail",
        "仍只输入 101。触发器在 FbMilkPick INSERT 事务内抛 50016。不提前返回失败。");

    public static readonly SaveChainPhase E = new(
        "E", new[] { SaveChainRunner.NormalMatch }, false, "success-without-evidence",
        "在售源只有 101。180、181、182 是注单证据，不是在售卡。");

    public static readonly SaveChainPhase F = new(
        "F", new[] { SaveChainRunner.NormalMatch }, false, "success-market-103.5",
        "只播种并输入 101。比分赔率的水位和是 1.459，去水仍用产品固定水位。不写入概率。",
        WideBfImplied);

    public static readonly SaveChainPhase[] All = { A, B, CPrior, CAfter, DPrior, DFault, E, F };

    /// <summary>
    /// 只删本次夹具 910000101–910000103 里不属于本阶段的受注卡、赔率和比赛行。
    /// 不碰 FbMilkPick、FbMilkRun、FbMilkRunDate。
    /// </summary>
    public const string FixtureSourceTrimSql =
        """
        DELETE FROM dbo.FbJcOddsHistory
        WHERE MatchId BETWEEN 910000101 AND 910000103
          AND MatchId NOT IN @keep;
        DELETE FROM dbo.BettingCard
        WHERE Board='jc' AND MatchId BETWEEN 910000101 AND 910000103
          AND MatchId NOT IN @keep;
        DELETE FROM dbo.FbMatch
        WHERE MatchId BETWEEN 910000101 AND 910000103
          AND MatchId NOT IN @keep;
        """;
}
