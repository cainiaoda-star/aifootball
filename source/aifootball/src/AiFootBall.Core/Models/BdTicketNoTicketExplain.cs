namespace AiFootBall.Core.Models;

/// <summary>
/// draft/save 在无法组票时的原因说明。计数必须与 <see cref="BdTicketBuilder"/> 过滤后一致。
/// 2026-12-15：1~14 场可出 N串1，不再使用 insufficient-steady-legs-min-13。
/// </summary>
public static class BdTicketNoTicketExplain
{
    public sealed record Result(
        string Reason,
        string Message,
        int SteadyCount,
        int UsableLegCount,
        int MinTicketLegs);

    public static Result FromSteady(IReadOnlyCollection<BdSpfPick>? steady)
    {
        var steadyCount = steady?.Count ?? 0;
        var usable = BdTicketBuilder.CountUsableLegs(steady);
        var min = BdTicketRules.MinTicketLegs;
        if (steadyCount <= 0)
        {
            return new Result(
                "no-steady-legs",
                "暂无串关正路，无法生成草稿票。",
                0,
                usable,
                min);
        }

        // steady&gt;0 但过滤后 usable=0（无方向 / 无价 / 全 reverse）
        return new Result(
            "no-usable-legs",
            $"有串关正路名单 {steadyCount} 场，但过滤后可组票 {usable} 场（须有让球方向且 HandicapOdds&gt;1），无法生成草稿。",
            steadyCount,
            usable,
            min);
    }
}
