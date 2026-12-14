namespace AiFootBall.Core.Models;

/// <summary>
/// 北单独立验收口径。与 <see cref="BdTicketSwitch"/> 绑定：未通过时开关不能开启，也不能靠改配置绕过。
/// </summary>
public static class BdTicketAcceptance
{
    /// <summary>至少同时带模型概率与市场概率的已结算样本数（原计划，不许降低）。</summary>
    public const int MinDualProbSettledSamples = 200;

    /// <summary>旧结论原文（不要改写）：55 注 avg(p×SP)=0.9834，没有正期望。</summary>
    public const string Legacy55Conclusion =
        "55 注实测 avg(p×SP)=0.9834，没有正期望（出处：BdSpfPickModels / 判据库.md 第38条 / RecommendationSelection 注释）。";

    /// <summary>
    /// WinSev25Data 2026-12-14 只读核对冻结证据（样本不足，验收未通过）。
    /// </summary>
    public static BdTicketValidationEvidence WinSev25Data_20261214 { get; } = new()
    {
        DualProbSettledSamples = 69,
        HistoryScoredSamplesUsed = 110917,
        Legacy55StillHolds = true,
        EdgeBucketsMonotonicOrInconclusive = false,
        PositiveExpectationProven = false,
        CountedTowardJc400 = false,
        EvaluatedAt = new DateTime(2026, 12, 14, 13, 30, 0),
        Notes = "双概率已结算 69<200；旧 55 注结论仍作历史记录保留；edge 分档样本不足不宣称单调；未计入竞彩 400 场。"
    };

    /// <summary>
    /// 当前冻结的验收证据。启动时用 WinSev25Data_20261214；禁止 appsettings 覆盖 Passed。
    /// </summary>
    public static BdTicketValidationEvidence Current { get; private set; } = WinSev25Data_20261214;

    /// <summary>仅允许用完整证据对象替换；Passed 只能由证据字段推导，不能单独设 true。</summary>
    public static void ReplaceEvidence(BdTicketValidationEvidence evidence)
        => Current = evidence ?? BdTicketValidationEvidence.FailDefault;

    public static bool MeetsSampleFloor(BdTicketValidationEvidence e)
        => e.DualProbSettledSamples >= MinDualProbSettledSamples;

    public static bool EvaluatePassed(BdTicketValidationEvidence e)
    {
        if (!MeetsSampleFloor(e)) return false;
        if (!e.Legacy55StillHolds) return false;
        if (!e.EdgeBucketsMonotonicOrInconclusive) return false;
        if (e.CountedTowardJc400) return false;
        if (e.PositiveExpectationProven != true) return false;
        return true;
    }
}

/// <summary>北单验证证据快照（可序列化进研究报告）。</summary>
public sealed class BdTicketValidationEvidence
{
    public static BdTicketValidationEvidence FailDefault { get; } = new()
    {
        DualProbSettledSamples = 0,
        Legacy55StillHolds = true,
        EdgeBucketsMonotonicOrInconclusive = false,
        PositiveExpectationProven = false,
        CountedTowardJc400 = false,
        Notes = "默认未验证"
    };

    public int DualProbSettledSamples { get; init; }
    public int HistoryScoredSamplesUsed { get; init; }
    public bool Legacy55StillHolds { get; init; } = true;
    /// <summary>edge 分档回报是否呈现可用单调性；样本不足时必须为 false。</summary>
    public bool EdgeBucketsMonotonicOrInconclusive { get; init; }
    /// <summary>是否已证明正期望。样本不足或微亏 → false/null。</summary>
    public bool? PositiveExpectationProven { get; init; }
    public bool CountedTowardJc400 { get; init; }
    public string Notes { get; init; } = "";
    public DateTime? EvaluatedAt { get; init; }

    public bool Passed => BdTicketAcceptance.EvaluatePassed(this);
}
