namespace AiFootBall.Core.Models;

/// <summary>
/// 竞彩总进球（JQ）按赛前大小球盘口（500 OU 即时盘, CompanyId=0, CapturedAt &lt;= MatchTime）
/// 的条件基线查表（2025-01-01 ~ 2027-01-02，n=5,255 完场实测）。
/// 当前仅用于纯只读影子对照 <c>/api/shadow/jq-ou</c>，不改动正式推荐排序。
/// </summary>
public static class JqOuLineBaseline
{
    /// <summary>全库无条件总进球 8 档实测概率（%），作为缺盘口时的回退。</summary>
    public static readonly decimal[] JqAll = { 7.35m, 17.06m, 22.31m, 21.13m, 14.77m, 8.93m, 4.58m, 3.86m };

    // 2025-01-01 ~ 2027-01-02 赛前 OU 终盘实测（CompanyId=0, IsOpening=0, CapturedAt <= MatchTime）
    private static readonly decimal[] Lt225 = { 16.83m, 25.74m, 22.03m, 20.79m, 6.93m, 4.95m, 1.98m, 0.74m };       // n=404
    private static readonly decimal[] B225To275 = { 7.39m, 17.10m, 26.74m, 20.71m, 14.37m, 7.67m, 3.81m, 2.21m };   // n=2491
    private static readonly decimal[] B275To325 = { 5.23m, 15.31m, 19.43m, 26.57m, 14.99m, 10.15m, 4.68m, 3.65m };  // n=1261
    private static readonly decimal[] Ge325 = { 2.82m, 9.10m, 17.83m, 19.11m, 16.29m, 13.92m, 11.01m, 9.92m };      // n=1099

    public static string BucketName(decimal? totalLine)
    {
        if (totalLine is not decimal l || l <= 0m) return "none";
        if (l < 2.25m) return "<2.25";
        if (l < 2.75m) return "2.25-2.75";
        if (l < 3.25m) return "2.75-3.25";
        return ">=3.25";
    }

    public static decimal[] TableFor(decimal? totalLine) => BucketName(totalLine) switch
    {
        "<2.25" => Lt225,
        "2.25-2.75" => B225To275,
        "2.75-3.25" => B275To325,
        ">=3.25" => Ge325,
        _ => JqAll
    };

    public static decimal? Pct(decimal? totalLine, string optionCode)
    {
        if (!int.TryParse(optionCode, out var g) || g < 0) return null;
        var idx = g >= 7 ? 7 : g;
        return TableFor(totalLine)[idx];
    }

    public static string TopOptionCode(decimal? totalLine)
    {
        var table = TableFor(totalLine);
        var best = 0;
        for (var i = 1; i < table.Length; i++)
            if (table[i] > table[best]) best = i;
        return best.ToString();
    }
}
