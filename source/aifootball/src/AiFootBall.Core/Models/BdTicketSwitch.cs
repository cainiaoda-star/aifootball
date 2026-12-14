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

    /// <summary>只读状态，供页面/API 展示。</summary>
    public static BdTicketSwitchStatus Status => new()
    {
        Enabled = Enabled,
        Armed = _armed,
        AcceptancePassed = BdTicketAcceptance.Current.Passed,
        DualProbSettledSamples = BdTicketAcceptance.Current.DualProbSettledSamples,
        MinRequiredSamples = BdTicketAcceptance.MinDualProbSettledSamples,
        BlockReason = BlockReason(),
        CandidateTicketsEnabled = Candidate.CandidateTickets.Enabled,
        BoundEvidenceId = Candidate.CandidateProtocol.BoundEvidenceId
    };

    public static string BlockReason()
    {
        if (!BdTicketAcceptance.Current.Passed)
        {
            if (!BdTicketAcceptance.MeetsSampleFloor(BdTicketAcceptance.Current))
                return $"验证样本不足：双概率已结算 {BdTicketAcceptance.Current.DualProbSettledSamples}/{BdTicketAcceptance.MinDualProbSettledSamples}";
            return "验收未通过（无正期望证据或分档未成立）";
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
    public string BlockReason { get; init; } = "";
    public bool CandidateTicketsEnabled { get; init; }
    public string BoundEvidenceId { get; init; } = "";
}
