namespace AiFootBall.Core.Models;

/// <summary>北单让球胜平负（三项 SP）赛前快照一行。与平均欧赔、开奖 ResultSp 分开存。</summary>
public sealed class BdSpfOddsSnapshot
{
    public long MatchId { get; set; }
    /// <summary>受注日 scheduleDate（与 FbBettingCard.Expect 同源）。</summary>
    public string? Expect { get; set; }
    public string MatchNo { get; set; } = "";
    public decimal? Handicap { get; set; }
    public decimal SpHome { get; set; }
    public decimal SpDraw { get; set; }
    public decimal SpAway { get; set; }
    /// <summary>采样时刻（通常截断到分钟）。</summary>
    public DateTime CapturedAt { get; set; }
    /// <summary>销售截止 endTime（页面上与 ParseBd 一致）。</summary>
    public DateTime? EndTime { get; set; }
    /// <summary>开赛时刻（FbMatch.MatchTime）。无则不落库。</summary>
    public DateTime? KickoffTime { get; set; }
}

/// <summary>赛前 SP 快照是否可写入（纯函数，单测用）。</summary>
public static class BdSpfOddsSnapshotRules
{
    public static bool HasFullHandicapSp(decimal? home, decimal? draw, decimal? away)
        => home is > 1m && draw is > 1m && away is > 1m;

    /// <summary>采集早于开赛、三项 SP 齐全；赛后与占位 1.00 均拒绝。</summary>
    public static bool ShouldPersist(DateTime capturedAt, DateTime? kickoff,
        decimal? spHome, decimal? spDraw, decimal? spAway)
    {
        if (!HasFullHandicapSp(spHome, spDraw, spAway)) return false;
        if (kickoff is not DateTime ko) return false;
        return capturedAt < ko;
    }

    /// <summary>该快照是否处于销售截止前（含截止时刻），用于标「截止前最后一帧」。</summary>
    public static bool IsAtOrBeforeSaleEnd(DateTime capturedAt, DateTime? endTime)
        => endTime is null || capturedAt <= endTime.Value;
}