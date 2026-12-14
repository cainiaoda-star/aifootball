namespace AiFootBall.Core.Models;

/// <summary>
/// draft/save 在无法组票时的原因说明。计数必须与 <see cref="BdTicketBuilder"/> 过滤后一致。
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

        return new Result(
            "insufficient-steady-legs-min-13",
            $"过滤后可组票 {usable} 场（串关正路名单 {steadyCount} 场），不足 {min} 场，不出 15串1/14串1/13串1。",
            steadyCount,
            usable,
            min);
    }
}
