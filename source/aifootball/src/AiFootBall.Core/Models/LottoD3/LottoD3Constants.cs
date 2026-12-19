namespace AiFootBall.Core.Models.LottoD3;

public static class LottoD3MethodCodes
{
    public const string WuxingPdfV1 = "WUXING_PDF_V1";
}

public static class LottoD3ArchCodes
{
    public const string Single = "SINGLE";
    public const string Pair = "PAIR";
    public const string Triple = "TRIPLE";
}

public static class LottoD3FormCodes
{
    public const string Leopard = "LEOPARD";
    public const string Group3 = "GROUP3";
    public const string Group6 = "GROUP6";
}

/// <summary>开奖日天干五行 vs 地支五行（生克链与 <see cref="LottoD3CoreResolver"/> 一致）。</summary>
public static class LottoD3GanZhiRelations
{
    public const string HeavenGeneratesEarth = "天生地";
    public const string EarthGeneratesHeaven = "地生天";
    public const string HeavenConquersEarth = "天克地";
    public const string EarthConquersHeaven = "地克天";
    public const string Same = "天地相同";
}

public static class LottoD3AdjustModes
{
    public const string DirectCtrl = "DIRECT_CTRL";
    public const string ShengKe = "SHENG_KE";
    public const string FullOut = "FULL_OUT";
    public const string Balance = "BALANCE";
}

public static class LottoD3RunStatus
{
    public const string Draft = "DRAFT";
    public const string Ready = "READY";
    public const string Published = "PUBLISHED";
    public const string Settled = "SETTLED";
}

public static class LottoD3DraftStatus
{
    public const string Editing = "EDITING";
    public const string Locked = "LOCKED";
    public const string Printed = "PRINTED";
    public const string Void = "VOID";
}