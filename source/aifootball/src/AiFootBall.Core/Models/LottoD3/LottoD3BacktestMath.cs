namespace AiFootBall.Core.Models.LottoD3;

public static class LottoD3BacktestMath
{
    public sealed record Row(
        string Issue,
        string? PredictArch,
        string? ActualArch,
        string? PredictMode,
        string? ActualMode,
        bool WxConfigHit,
        bool DirectHit,
        bool GroupHit,
        string DetailJson);

    public static Row Compare(
        string issue,
        string? predictArch,
        string? predictMode,
        char predWxH, char predWxT, char predWxU,
        string actualArch,
        string? actualMode,
        char actWxH, char actWxT, char actWxU,
        int drawH, int drawT, int drawU,
        int primaryH, int primaryT, int primaryU)
    {
        var wxHit = predWxH == actWxH && predWxT == actWxT && predWxU == actWxU;
        var groupWx = new[] { predWxH, predWxT, predWxU }.OrderBy(x => x)
            .SequenceEqual(new[] { actWxH, actWxT, actWxU }.OrderBy(x => x));
        var direct = primaryH == drawH && primaryT == drawT && primaryU == drawU;
        var group = LottoD3WuxingMath.GroupKey(drawH, drawT, drawU)
            == LottoD3WuxingMath.GroupKey(primaryH, primaryT, primaryU);
        var detail =
            $"{{\"predWx\":\"{predWxH}{predWxT}{predWxU}\",\"actWx\":\"{actWxH}{actWxT}{actWxU}\",\"draw\":\"{drawH}{drawT}{drawU}\",\"primary\":\"{primaryH}{primaryT}{primaryU}\"}}";
        return new Row(issue, predictArch, actualArch, predictMode, actualMode, groupWx, direct, group, detail);
    }
}