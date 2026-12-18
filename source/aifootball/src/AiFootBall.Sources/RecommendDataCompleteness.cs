using AiFootBall.Core.Models;

namespace AiFootBall.Sources;

/// <summary>推荐批次数据完整度计数（P1-1），只读展示，不降门槛。</summary>
public static class RecommendDataCompleteness
{
    public static (int Total, int MissingEu, int MissingTotal, int MissingExchange) Count(
        IEnumerable<MatchRecommendation> recs)
    {
        var list = recs.ToList();
        if (list.Count == 0) return (0, 0, 0, 0);
        var missEu = list.Count(r => !r.HasEuDelta);
        var missOu = list.Count(r => !r.HasTotalLine);
        var missEx = list.Count(r => !r.HasExchange);
        return (list.Count, missEu, missOu, missEx);
    }

    public static string FormatEndNote(IEnumerable<MatchRecommendation> recs)
    {
        var (total, missEu, missOu, missEx) = Count(recs);
        if (total == 0) return "";
        return $"本批 {total} 场：缺欧赔升降 {missEu}、缺大小球 {missOu}、缺必发 {missEx}";
    }
}