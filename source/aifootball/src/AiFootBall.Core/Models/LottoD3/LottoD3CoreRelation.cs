namespace AiFootBall.Core.Models.LottoD3;

/// <summary>
/// 百十个位五行相对「当日核心五行」的关系（<strong>以核心为主语</strong>）。
/// 主生=核生该位；被生=该位生核；主克=核克该位；被克=该位克核；相同=同五行。
/// </summary>
public static class LottoD3CoreRelation
{
    public const string Same = "相同";
    /// <summary>核生该位（例：核金、该位水 → 金生水 → 主生）。</summary>
    public const string CoreGeneratesDigit = "主生";
    /// <summary>该位生核（例：核金、该位土 → 土生金 → 被生）。</summary>
    public const string DigitGeneratesCore = "被生";
    /// <summary>核克该位（例：核金、该位木 → 金克木 → 主克）。</summary>
    public const string CoreConquersDigit = "主克";
    /// <summary>该位克核（例：核金、该位火 → 火克金 → 被克）。</summary>
    public const string DigitConquersCore = "被克";
}