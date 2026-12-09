namespace AiFootBall.Core.Models;

/// <summary>
/// 页面字段。ev 保持基线期望。模型期望和校准期望分开，不把模型数写进 ev。
/// 页面最终突出哪一个仍待确认，这里不替页面做决定。
/// </summary>
public static class MilkBoardProjection
{
    public const string EvNote = "ev 是基线期望。modelEv 是模型期望。calibratedEv 在候选关闭时为空。页面最终突出哪一个仍待确认。";

    public static decimal? PageEv(MilkPick pick) => pick.BaselineEv;

    public static decimal? PageModelEv(MilkPick pick) => pick.ModelEv ?? pick.Ev;

    public static decimal? PageBaselineEv(MilkPick pick) => pick.BaselineEv;

    public static decimal? PageCalibratedEv(MilkPick pick) => null;
}
