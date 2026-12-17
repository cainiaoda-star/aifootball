namespace AiFootBall.Core.Models;

/// <summary>双概率已结算样本的实时库统计（只读展示用，不自动改验收证据）。</summary>
public sealed class BdDualProbLiveStats
{
    public int DualProbSettledSamples { get; init; }
    public int Hits { get; init; }
    public int HitsWithOpeningSp { get; init; }

    /// <summary>命中注中带开奖/终版 SP 的比例；命中为 0 时为 0。</summary>
    public decimal OpeningSpCoverageRatio =>
        Hits <= 0 ? 0m : (decimal)HitsWithOpeningSp / Hits;
}
