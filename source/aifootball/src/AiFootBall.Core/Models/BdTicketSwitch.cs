namespace AiFootBall.Core.Models;

/// <summary>
/// 北单专用出票开关。默认关闭；未通过验收时无法开启，且无配置文件绕过入口。
/// 打开开关本身不是开发任务——只提供拦截逻辑。
/// 与竞彩 CandidateTickets.Enabled / BoundEvidenceId 完全隔离，禁止改那两处。
/// </summary>
public static class BdTicketSwitch
{
    private static bool _armed;

    /// <summary>出票开关是否开启。恒等于 Armed &amp;&amp; Acceptance.Passed；外部不能直接赋值 true。</summary>
    public static bool Enabled => _armed && BdTicketAcceptance.Current.Passed;

    /// <summary>只读状态（冻结证据样本数）。生产展示请用 <see cref="StatusWithLive"/>。</summary>
    public static BdTicketSwitchStatus Status => StatusWithLive(null);

    /// <summary>
    /// 用实时库统计覆盖「双概率已结算 / 开奖 SP 覆盖率」展示字段；
    /// <see cref="BdTicketSwitchStatus.AcceptancePassed"/> / <see cref="Enabled"/> 仍只看冻结验收证据，绝不因样本涨到 200 自动打开。
    /// </summary>
    public static BdTicketSwitchStatus StatusWithLive(BdDualProbLiveStats? live)
    {
        var shownSamples = live?.DualProbSettledSamples
            ?? BdTicketAcceptance.Current.DualProbSettledSamples;
        return new BdTicketSwitchStatus
        {
            Enabled = Enabled,
            Armed = _armed,
            AcceptancePassed = BdTicketAcceptance.Current.Passed,
            DualProbSettledSamples = shownSamples,
            MinRequiredSamples = BdTicketAcceptance.MinDualProbSettledSamples,
            OpeningSpCoverageRatio = live?.OpeningSpCoverageRatio,
            OpeningSpHits = live?.Hits,
            OpeningSpHitsWithPay = live?.HitsWithOpeningSp,
            LiveStats = live is not null,
            BlockReason = BlockReason(shownSamples),
            CandidateTicketsEnabled = Candidate.CandidateTickets.Enabled,
            BoundEvidenceId = Candidate.CandidateProtocol.BoundEvidenceId
        };
    }

    public static string BlockReason()
        => BlockReason(BdTicketAcceptance.Current.DualProbSettledSamples);

    public static string BlockReason(int shownDualProbSettledSamples)
    {
        if (!BdTicketAcceptance.Current.Passed)
        {
            // Passed 仍由冻结证据推导；展示样本可用实时值，避免接口长期停在 69。
            if (!BdTicketAcceptance.MeetsSampleFloor(BdTicketAcceptance.Current)
                || shownDualProbSettledSamples < BdTicketAcceptance.MinDualProbSettledSamples)
            {
                return $"验证样本不足：双概率已结算 {shownDualProbSettledSamples}/{BdTicketAcceptance.MinDualProbSettledSamples}；独立验收未通过，出票关闭";
            }
            return $"双概率已结算 {shownDualProbSettledSamples}/{BdTicketAcceptance.MinDualProbSettledSamples}（已达下限展示），但独立验收未通过（无正期望证据或分档未成立），出票关闭";
        }
        if (!_armed) return "开关未解除武装（本次任务保持关闭）";
        return "";
    }

    /// <summary>
    /// 尝试开启。验收未通过时永远失败；验收通过后仍需显式 arm（本次交付默认不 arm）。
    /// </summary>
    public static bool TryEnable(out string reason)
    {
        if (!BdTicketAcceptance.Current.Passed)
        {
            reason = BlockReason();
            _armed = false;
            return false;
        }
        _armed = true;
        reason = "";
        return Enabled;
    }

    /// <summary>关闭并解除武装。</summary>
    public static void Disable() => _armed = false;

    /// <summary>测试用：强制解除武装（不提升 Passed）。</summary>
    internal static void ResetForTests() => _armed = false;
}

public sealed class BdTicketSwitchStatus
{
    public bool Enabled { get; init; }
    public bool Armed { get; init; }
    public bool AcceptancePassed { get; init; }
    public int DualProbSettledSamples { get; init; }
    public int MinRequiredSamples { get; init; }
    /// <summary>命中注开奖 SP 覆盖率（实时）；无实时统计时为 null。</summary>
    public decimal? OpeningSpCoverageRatio { get; init; }
    public int? OpeningSpHits { get; init; }
    public int? OpeningSpHitsWithPay { get; init; }
    /// <summary>true=样本/覆盖率来自实时库；false=来自冻结验收证据快照。</summary>
    public bool LiveStats { get; init; }
    public string BlockReason { get; init; } = "";
    public bool CandidateTicketsEnabled { get; init; }
    public string BoundEvidenceId { get; init; } = "";
}
