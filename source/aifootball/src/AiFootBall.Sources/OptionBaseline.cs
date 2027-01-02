using AiFootBall.Core.Models;

namespace AiFootBall.Sources;

/// <summary>
/// 任意玩法任意档位的实测概率基线（%，2026-11-08 建）。
///
/// 为什么需要它：<see cref="LeagueHalfFullBaseline"/> 只覆盖半全场六个反转档，
/// 于是榜面上**只有单列注带着 BaselineProbability**，主榜注全是 NULL。
/// 后果是 <see cref="MilkPick.Ev"/> 变成了纯模型自证——用户在页面上看到「EV 1.24」，
/// 那只是「模型概率 × 赔率」，没有任何联赛实测校准，而每个玩法的返奖率
/// （半全场/总进球 0.797、比分 0.710）早把上限写死了。用户按 EV 挑注，
/// 正好挑到模型高估最狠的那一注（2026-11-08 十注复盘：八注真实 EV 加权 0.80 ≈ 返奖率）。
///
/// 覆盖范围与口径（全部 2023-08 起，FbMatch 完赛场次）：
///   · 半全场九档：反转六档走 <see cref="LeagueHalfFullBaseline"/>（联赛分层），
///     顺风三档（胜胜/平平/负负）走本类的 <see cref="BqForward"/>（联赛分层，样本 ≥600）。
///   · 比分 31 档：全库口径，**不分联赛**。31 档 × 几十个联赛的交叉表既没人维护也用不上——
///     比分档位的联赛差异主要在「大小球倾向」，而这一层已经由赔率本身表达了。
///   · 总进球 8 档：全库口径，同上。
///
/// 数据凭证：dbo.FbMatch 全库聚合（269091 场）。刷新方法见各类注释，不要手改单个数字。
///
/// <para>
/// **已知局限（2026-11-08 当天实测，必须知道）**：本类全部是**边际平均**——
/// 「这一档在所有场次里的频率」，**没有条件化到赔率**。同一档在不同赔率位置的真实频率差别极大。
/// 以半全场负负为例（主流联赛 1445 场，欧赔口径按客胜赔率分档）：
/// 客胜 &lt;2.20 → 45.88% / 2.20-2.60 → 32.57% / 2.60-3.00 → 21.16% / 3.00-3.40 → 14.37% / ≥3.40 → 11.79%。
/// 全库均值 18.2% 落在这条曲线的中段，于是**对强势客队偏保守、对均势/弱客队偏乐观**。
/// 实例：江原FC vs 全北现代（竞彩客胜 2.74 ≈ 欧赔 3.05），联赛均值给 17.37%、
/// 条件化后只有 14.4%，@5.30 的 EV 从 0.921 掉到 0.77——差 16 个点，足以改变"下不下"的结论。
/// 同一个错误此前在比分 0:0 上犯过一次（全库 7.35% 算出 EV 1.139，而市场只给 6.4%）。
/// **所以本类的输出只能当下限筛子（MinBaselineEvRatio）用，不能当价值证明。**
/// 要做条件化，得按「赔率档 × 档位」重建这张表并跑 walk-forward Brier，不是改个系数的事。
/// </para>
/// </summary>
public static class OptionBaseline
{
    /// <summary>
    /// 半全场顺风三档（胜胜 / 平平 / 负负）的联赛分层实测概率（%）。
    ///
    /// **2026-11-08 全表重算**，与 <see cref="LeagueHalfFullBaseline"/> 同一口径：
    /// FbMatch，MatchTime ≥ 2024-08-01，半场比分齐全且半场 ≤ 全场，样本 ≥ 500 场。
    /// 重采后的数据里「半场非空」就等于「真半场」，所以不需要再按「胜胜 &lt; 34%」筛人——
    /// 那条规则是旧代码用来躲「半场=全场」的坏联赛的（罗甲 44.10 / 捷甲 44.08 / 匈甲 43.01
    /// 的胜胜比例等于主胜率本身，就是整批副本的特征）。解析修好后这类假样本已不存在。
    /// </summary>
    private static readonly Dictionary<string, decimal[]> BqForward = new(StringComparer.OrdinalIgnoreCase)
    {
        ["球会友谊"] = new[] { 26.21m, 13.13m, 19.07m },   // n=13207
        ["西协丙"] = new[] { 25.49m, 17.43m, 15.77m },   // n=6425
        ["友谊赛"] = new[] { 29.06m, 13.27m, 19.86m },   // n=3761
        ["德地区"] = new[] { 24.04m, 13.13m, 20.42m },   // n=1934
        ["西协乙"] = new[] { 25.43m, 17.83m, 14.13m },   // n=1840
        ["西协甲"] = new[] { 26.09m, 19.68m, 12.76m },   // n=1748
        ["意丙1A"] = new[] { 24.51m, 17.42m, 16.20m },   // n=1648
        ["阿乙"] = new[] { 25.11m, 24.14m, 11.13m },   // n=1537
        ["挪丙"] = new[] { 34.03m, 8.05m, 20.87m },   // n=1428
        ["瑞典乙"] = new[] { 28.45m, 10.26m, 22.21m },   // n=1364
        ["英非联"] = new[] { 26.95m, 14.13m, 17.30m },   // n=1295
        ["英冠"] = new[] { 27.07m, 16.16m, 15.55m },   // n=1293
        ["英乙"] = new[] { 23.79m, 15.73m, 15.81m },   // n=1278
        ["英甲"] = new[] { 25.86m, 14.07m, 16.75m },   // n=1272
        ["英足总杯"] = new[] { 22.34m, 14.95m, 13.38m },   // n=1271
        ["阿甲"] = new[] { 24.01m, 23.06m, 13.74m },   // n=1266
        ["土丙"] = new[] { 26.54m, 16.23m, 18.71m },   // n=1251
        ["美职联"] = new[] { 29.34m, 12.64m, 17.52m },   // n=1210
        ["奥丙"] = new[] { 31.13m, 11.22m, 20.27m },   // n=1105
        ["俄乙B"] = new[] { 28.79m, 13.53m, 19.10m },   // n=1094
        ["捷丙"] = new[] { 27.81m, 12.63m, 23.15m },   // n=1093
        ["西乙"] = new[] { 26.47m, 17.03m, 15.62m },   // n=1069
        ["德青联H"] = new[] { 32.89m, 7.15m, 24.12m },   // n=1049
        ["哥甲"] = new[] { 27.31m, 19.31m, 13.29m },   // n=963
        ["巴乙"] = new[] { 25.84m, 17.30m, 12.66m },   // n=948
        ["瑞士甲"] = new[] { 27.14m, 11.78m, 20.43m },   // n=925
        ["瑞典甲"] = new[] { 26.15m, 13.57m, 20.02m },   // n=914
        ["荷乙"] = new[] { 28.32m, 11.64m, 19.87m },   // n=911
        ["巴甲"] = new[] { 29.97m, 15.37m, 12.73m },   // n=911
        ["土甲"] = new[] { 27.31m, 15.72m, 18.84m },   // n=897
        ["法U19"] = new[] { 26.63m, 13.26m, 15.28m },   // n=890
        ["德丙联"] = new[] { 27.82m, 13.40m, 17.34m },   // n=888
        ["意乙"] = new[] { 23.87m, 18.89m, 14.59m },   // n=884
        ["泰乙"] = new[] { 23.58m, 16.97m, 15.26m },   // n=878
        ["西甲"] = new[] { 26.58m, 14.09m, 13.29m },   // n=873
        ["意甲"] = new[] { 22.54m, 15.26m, 19.08m },   // n=865
        ["伊拉联"] = new[] { 21.60m, 17.89m, 18.35m },   // n=861
        ["日职"] = new[] { 23.08m, 17.95m, 15.97m },   // n=858
        ["英超"] = new[] { 27.25m, 14.39m, 16.96m },   // n=855
        ["法全乙"] = new[] { 23.38m, 18.42m, 14.76m },   // n=847
        ["中乙"] = new[] { 23.56m, 22.09m, 14.72m },   // n=815
        ["墨西联"] = new[] { 28.37m, 14.89m, 15.15m },   // n=779
        ["土乙"] = new[] { 26.17m, 14.19m, 21.48m },   // n=768
        ["欧协联"] = new[] { 27.76m, 14.96m, 16.98m },   // n=742
        ["土超"] = new[] { 28.34m, 14.71m, 16.60m },   // n=741
        ["俄甲"] = new[] { 26.50m, 21.04m, 16.67m },   // n=732
        ["罗甲"] = new[] { 26.81m, 16.83m, 14.91m },   // n=731
        ["埃及甲"] = new[] { 18.65m, 26.24m, 14.64m },   // n=724
        ["法乙"] = new[] { 23.37m, 16.32m, 17.57m },   // n=723
        ["荷甲"] = new[] { 29.31m, 14.44m, 17.64m },   // n=720
        ["秘鲁甲"] = new[] { 29.29m, 16.46m, 13.11m },   // n=717
        ["比甲"] = new[] { 27.23m, 15.36m, 18.44m },   // n=716
        ["厄甲"] = new[] { 26.23m, 17.95m, 16.13m },   // n=713
        ["沙特联"] = new[] { 26.40m, 12.22m, 19.80m },   // n=712
        ["波甲"] = new[] { 27.53m, 16.43m, 16.15m },   // n=712
        ["德乙"] = new[] { 24.16m, 14.19m, 16.43m },   // n=712
        ["葡超"] = new[] { 24.89m, 14.85m, 17.82m },   // n=707
        ["葡甲"] = new[] { 23.03m, 15.74m, 17.31m },   // n=699
        ["法甲"] = new[] { 28.92m, 12.52m, 18.71m },   // n=695
        ["波乙"] = new[] { 24.89m, 15.92m, 18.38m },   // n=691
        ["德甲"] = new[] { 27.68m, 14.35m, 20.87m },   // n=690
        ["日丙"] = new[] { 23.66m, 14.80m, 17.85m },   // n=689
        ["罗乙1"] = new[] { 29.07m, 12.50m, 18.75m },   // n=688
        ["日职乙"] = new[] { 21.99m, 15.40m, 18.33m },   // n=682
        ["乌拉超"] = new[] { 22.47m, 18.94m, 15.42m },   // n=681
        ["加纳甲"] = new[] { 29.78m, 21.48m, 13.93m },   // n=675
        ["欧罗巴"] = new[] { 29.06m, 13.11m, 19.97m },   // n=671
        ["塞甲联"] = new[] { 27.84m, 16.32m, 19.01m },   // n=668
        ["欧冠"] = new[] { 30.33m, 11.11m, 16.97m },   // n=666
        ["保超"] = new[] { 27.48m, 16.37m, 17.42m },   // n=666
        ["英非南"] = new[] { 27.02m, 12.82m, 18.47m },   // n=655
        ["英非北"] = new[] { 26.69m, 10.58m, 20.09m },   // n=652
        ["捷甲"] = new[] { 27.80m, 14.75m, 20.96m },   // n=644
        ["墨西乙"] = new[] { 31.56m, 13.59m, 13.12m },   // n=640
        ["巴丁"] = new[] { 25.16m, 19.52m, 12.74m },   // n=620
        ["K2联赛"] = new[] { 19.74m, 19.09m, 17.15m },   // n=618
        ["英挑杯"] = new[] { 22.98m, 11.49m, 21.52m },   // n=618
        ["意青乙"] = new[] { 23.82m, 14.42m, 19.45m },   // n=617
        ["瑞士乙"] = new[] { 25.16m, 12.99m, 19.90m },   // n=608
        ["威冠联"] = new[] { 28.15m, 10.60m, 19.87m },   // n=604
        ["芬乙"] = new[] { 35.99m, 8.96m, 16.75m },   // n=603
        ["玻甲联"] = new[] { 33.17m, 12.67m, 14.67m },   // n=600
        ["希腊超B"] = new[] { 25.50m, 16.61m, 16.95m },   // n=596
        ["阿尔乙"] = new[] { 30.20m, 17.79m, 10.91m },   // n=596
        ["挪甲"] = new[] { 28.74m, 10.59m, 20.84m },   // n=595
        ["印尼超"] = new[] { 26.77m, 13.80m, 18.69m },   // n=594
        ["美乙2"] = new[] { 31.16m, 11.13m, 20.72m },   // n=584
        ["巴拉联"] = new[] { 17.93m, 19.48m, 16.03m },   // n=580
        ["英南超中"] = new[] { 26.90m, 12.07m, 20.00m },   // n=580
        ["智乙"] = new[] { 27.16m, 19.55m, 12.63m },   // n=578
        ["英依超"] = new[] { 29.12m, 10.92m, 19.06m },   // n=577
        ["卢森甲"] = new[] { 26.43m, 12.17m, 24.70m },   // n=575
        ["英南超"] = new[] { 27.35m, 10.80m, 16.90m },   // n=574
        ["中甲"] = new[] { 25.31m, 17.80m, 15.36m },   // n=573
        ["瑞典超"] = new[] { 24.69m, 14.54m, 19.26m },   // n=571
        ["俄超"] = new[] { 24.39m, 15.61m, 17.54m },   // n=570
        ["比乙"] = new[] { 26.67m, 13.16m, 19.82m },   // n=570
        ["比业余"] = new[] { 28.92m, 12.17m, 21.52m },   // n=567
        ["乌超"] = new[] { 23.85m, 18.02m, 21.73m },   // n=566
        ["捷克乙"] = new[] { 25.99m, 14.87m, 18.64m },   // n=558
        ["挪超"] = new[] { 32.01m, 11.87m, 20.32m },   // n=556
        ["沙特乙"] = new[] { 19.57m, 19.75m, 14.13m },   // n=552
        ["奥乙"] = new[] { 26.32m, 13.43m, 20.87m },   // n=551
        ["智甲"] = new[] { 26.05m, 12.02m, 16.39m },   // n=549
        ["英北超"] = new[] { 25.78m, 14.44m, 18.83m },   // n=547
        ["乌克甲"] = new[] { 25.64m, 19.05m, 19.41m },   // n=546
        ["乌兹超"] = new[] { 24.77m, 15.60m, 15.23m },   // n=545
        ["以超"] = new[] { 24.59m, 14.50m, 21.10m },   // n=545
        ["北爱超"] = new[] { 26.80m, 10.91m, 22.00m },   // n=541
        ["中超"] = new[] { 29.63m, 12.04m, 16.30m },   // n=540
        ["泰超"] = new[] { 28.49m, 14.34m, 14.34m },   // n=537
        ["希腊超A"] = new[] { 27.43m, 16.23m, 18.66m },   // n=536
        ["苏超"] = new[] { 29.94m, 12.81m, 18.83m },   // n=531
        ["摩洛超"] = new[] { 21.17m, 19.85m, 17.01m },   // n=529
        ["瑞士超"] = new[] { 25.10m, 13.41m, 17.24m },   // n=522
        ["K1联赛"] = new[] { 18.57m, 19.54m, 17.99m },   // n=517
        ["以乙"] = new[] { 22.59m, 15.13m, 21.81m },   // n=509
        ["阿尔及甲"] = new[] { 27.50m, 22.00m, 10.22m },   // n=509

    };

    /// <summary>
    /// 未知联赛 / 半场数据可疑联赛的顺风三档兜底：全库 269091 场的九档实测
    /// （胜胜 27.4 / 平平 17.0 / 负负 18.2，合计 62.6%）。
    /// </summary>
    private static readonly decimal[] BqForwardDefault = { 26.43m, 15.08m, 17.53m };

    /// <summary>
    /// 竞彩比分 31 档全库实测概率（%，2023-08 起 269091 场）。
    /// 键与竞彩 OptionCode 完全一致（冒号分隔），不做格式转换。
    ///
    /// 「其它」三档是**差额**，不是直接统计出来的：胜其它 = 主胜率 43.511% − 已列主胜档合计 41.281% = 2.230%。
    /// 改这张表时三项必须跟着重算，否则 31 档合计不再等于 100%（现在合计 99.99，四舍五入误差）。
    /// </summary>
    private static readonly Dictionary<string, decimal> BfAll = new(StringComparer.Ordinal)
    {
        ["0:0"] = 7.35m, ["0:1"] = 7.54m, ["0:2"] = 4.70m, ["0:3"] = 2.51m, ["0:4"] = 1.17m, ["0:5"] = 0.55m,
        ["1:0"] = 9.52m, ["1:1"] = 10.95m, ["1:2"] = 6.62m, ["1:3"] = 2.88m, ["1:4"] = 1.18m, ["1:5"] = 0.46m,
        ["2:0"] = 6.66m, ["2:1"] = 8.05m, ["2:2"] = 4.82m, ["2:3"] = 2.06m, ["2:4"] = 0.71m, ["2:5"] = 0.23m,
        ["3:0"] = 3.95m, ["3:1"] = 3.93m, ["3:2"] = 2.49m, ["3:3"] = 1.04m,
        ["4:0"] = 1.96m, ["4:1"] = 1.75m, ["4:2"] = 0.96m,
        ["5:0"] = 0.90m, ["5:1"] = 0.75m, ["5:2"] = 0.36m,
        ["胜其它"] = 2.23m, ["平其它"] = 0.14m, ["负其它"] = 1.58m
    };

    /// <summary>
    /// 竞彩总进球 8 档全库实测概率（%），2023-08 起 269091 场。
    /// 索引即档位：0~6 球 + 7 球及以上（7+ 由 7/8/9/10/11/12/13/14/15/16 球累加，合计 3.86%）。
    /// </summary>
    private static readonly decimal[] JqAll = JqOuLineBaseline.JqAll;

    /// <summary>纯影子对照入口：按赛前 500 OU 盘口查总进球条件基线（缺盘口回退 <see cref="JqAll"/>）。</summary>
    public static decimal? JqByOuLine(decimal? totalLine, string optionCode)
        => JqOuLineBaseline.Pct(totalLine, optionCode);

    /// <summary>
    /// 取某联赛某玩法某档位的实测概率（百分数）。返回 null = 该档位没有基线，
    /// 调用方必须把 <see cref="MilkPick.BaselineProbability"/> 留空，**不要填 0 或猜一个值**。
    ///
    /// 三个玩法的口径不同：半全场联赛分层/欧赔条件化、比分全库、
    /// 总进球（JQ）**必须走赛前大小球盘口条件化**（2027-01-02 移除全库 2球 22.31% / 3球 21.13% 固定均值兜底）。
    /// 缺赛前大小球盘口时返回 null，不再拿全库 2球均值误导筛查、打标与排序。
    /// </summary>
    public static decimal? Pct(string? league, string playType, string optionCode,
                               decimal? homeOdds = null, decimal? awayOdds = null,
                               decimal? totalLine = null)
    {
        switch (playType)
        {
            case JcPlayTypes.Bq:
                return BqPct(league, optionCode, homeOdds, awayOdds);
            case JcPlayTypes.Bf:
                return BfAll.TryGetValue(optionCode, out var bf) ? bf : null;
            case JcPlayTypes.Jq:
                // 2027-01-02 移除全库固定均值 JqAll（2球 22.31% / 3球 21.13%）。
                // 只认赛前大小球盘口（totalLine > 0）的条件分布；无盘口返回 null，不回退 2球均值。
                if (totalLine is not > 0m) return null;
                return JqOuLineBaseline.Pct(totalLine, optionCode);
            default:
                // 胜平负/让球不落基线：这两个玩法的市场水位最薄（返奖率 0.878），
                // 且方向已由方向闸单独处理，再叠一层「全库均值」只会制造噪声。
                return null;
        }
    }

    private static decimal? BqPct(string? league, string optionCode, decimal? homeOdds, decimal? awayOdds)
    {
        // 反转六档优先走既有分层表（含 LeagueNames 归一与已知联赛显式否决）。
        var rev = LeagueHalfFullBaseline.Pct(league, optionCode);
        if (rev is not null) return rev;

        // 顺风三档：**赔率条件化优先于联赛分层**（2026-11-08 加）。
        // 依据是两者解释力差一个量级——同一档位在赔率两端相差 4 倍（胜胜 62%→17%、负负 46%→12%），
        // 而联赛之间的差异通常不到 1.5 倍。赔率把「这支队到底多强」定价了，联赛均值没有。
        // 查询顺序：能拿到该场赔率就用条件值，拿不到（快照缺 SPF）才回退联赛分层，最后回默认值。
        if (optionCode == "3-3" && homeOdds is decimal ho1 && ho1 > 0)
            return LerpBand(BqHomeOddsEdges, BqWinWinByHome, ho1 * JcToEuro);
        if (optionCode == "1-1" && homeOdds is decimal ho2 && ho2 > 0)
            return LerpBand(BqHomeOddsEdges, BqDrawByHome, ho2 * JcToEuro);
        if (optionCode == "0-0" && awayOdds is decimal ao && ao > 0)
            return LerpBand(BqAwayOddsEdges, BqLoseLoseByAway, ao * JcToEuro);

        var i = optionCode switch
        {
            "3-3" => 0,
            "1-1" => 1,
            "0-0" => 2,
            _ => -1
        };
        if (i < 0) return null;

        var name = LeagueNames.Resolve(league);
        if (name.Length > 0 && BqForward.TryGetValue(name, out var row)) return row[i];
        return BqForwardDefault[i];
    }

    // ---- 半全场顺风三档的赔率条件化基线（2026-11-08 建，同日第二版：换成真半场数据） ----
    //
    // 口径（**可复现，改数必须重跑同一条 SQL**）：
    //   源：FbOdds Company='平均值' OddsType='EU' IsOpening=1（欧赔初赔）
    //   范围：MatchTime >= 2024-08-01
    //   要求：半场比分齐全、且半场 ≤ 全场（真半场；见 HalfTimeQuality.SqlUsable）
    //   统计：半场平&全场平 → 平平；半场主胜&全场主胜 → 胜胜；半场客胜&全场客胜 → 负负
    //      分档按欧赔（不打折），调用方传竞彩价时要 × JcToEuro
    //
    //   重算 SQL（替换数组时照抄，别手改单个数字）：
    //     WITH o AS (SELECT MatchId,HomeWin,AwayWin FROM dbo.FbOdds
    //                WHERE Company=N'平均值' AND OddsType='EU' AND IsOpening=1 AND HomeWin>0 AND AwayWin>0)
    //     SELECT <分档>, COUNT(*), AVG(CASE WHEN <结果> THEN 1.0 ELSE 0 END)*100
    //     FROM o JOIN dbo.FbMatch m ON m.MatchId=o.MatchId
    //     WHERE m.HalfHomeScore IS NOT NULL AND m.HalfAwayScore IS NOT NULL
    //       AND m.HalfHomeScore<=m.HomeScore AND m.HalfAwayScore<=m.AwayScore
    //       AND m.MatchTime>='2024-08-01'
    //     GROUP BY <分档>
    //
    // **全联赛合并，不分联赛。** 不是因为联赛不重要，而是 7895 场再乘 118 个联赛，
    // 每格只剩几十场，估出来的数比噪声还小。赔率已经隐含联赛强弱，分层会稀释这个信号。
    //
    // ★★ 第一版这张表是错的（2026-11-08 上午），错在数据而不是方法：
    //   当时半场比分大面积是全场副本，而「胜胜/平平/负负」正是重灾区——
    //   半场=全场时这三档必然命中，于是它们被系统性抬高 10~15 个点
    //   （胜胜 61.63→48.42、负负 44.33→35.91、平平 22.62→16.83）。
    //   后果：朗斯 vs 马赛 平平 @6.20 算出 EV 1.166（市场隐含只有 12.85%），
    //   那不勒斯 负负 @4.40 算出 EV 1.038 —— 一注「稳赚」的假象。
    //   这正是「EV 超过返奖率就说明基线给高了」那条规则要拦的东西。
    //
    // ★ 仍然存在的局限：本表是**分档均值**，不是单场概率。每档样本 285~3089 场，
    //   95% 区间约 ±2~7 个点。它只能做「离谱程度」的上下限，见 MilkPickEngine.MaxBaselineEdgeRatio。
    //
    // 样本量（2024-08-01 起，真半场，合计 7895 场）：
    //   主胜赔率五档 1553/1309/1289/1304/2440；客胜赔率五档 1905/1100/1003/798/3089。
    /// <summary>
    /// 主胜欧赔分档边界。半全场顺风档和总进球实验共用这一组，实验不再另切边界。
    /// </summary>
    public static readonly decimal[] HomeOddsEdges = { 1.60m, 1.90m, 2.20m, 2.60m };

    private static decimal[] BqHomeOddsEdges => HomeOddsEdges;
    private static readonly decimal[] BqAwayOddsEdges = { 2.20m, 2.60m, 3.00m, 3.40m };

    /// <summary>胜胜（半场主胜→全场主胜），按该场主胜欧赔分档。样本 1553/1309/1289/1304/2440。</summary>
    private static readonly decimal[] BqWinWinByHome = { 48.42m, 33.00m, 26.53m, 21.32m, 12.62m };

    /// <summary>平平（半场平→全场平），按该场主胜欧赔分档。峰值在 1.90-2.60 的均势区（约 16%）。</summary>
    private static readonly decimal[] BqDrawByHome = { 9.40m, 13.22m, 16.83m, 15.80m, 14.63m };

    /// <summary>负负（半场客胜→全场客胜），按该场客胜欧赔分档。样本 1905/1100/1003/798/3089。</summary>
    private static readonly decimal[] BqLoseLoseByAway = { 35.91m, 23.00m, 17.85m, 16.54m, 8.61m };

    /// <summary>把赔率映射到分档下标（0..edges.Length）。边界含左不含右。</summary>
    public static int BandOf(decimal[] edges, decimal value)
    {
        var i = 0;
        while (i < edges.Length && value >= edges[i]) i++;
        return i;
    }

    /// <summary>在相邻分档中点之间线性插值，消除硬边界跳崖（如 1.33→1.34 骤降 15.4pp）。</summary>
    public static decimal LerpBand(decimal[] edges, decimal[] values, decimal value)
    {
        if (values.Length == 0) return 0m;
        if (edges.Length == 0 || values.Length == 1) return values[0];

        // 每档代表点（首尾对称外推半档宽度）
        var centers = new decimal[values.Length];
        var firstW = edges.Length > 1 ? edges[1] - edges[0] : 0.30m;
        var lastW = edges.Length > 1 ? edges[^1] - edges[^2] : 0.40m;
        centers[0] = edges[0] - firstW * 0.5m;
        for (var i = 1; i < edges.Length; i++)
            centers[i] = (edges[i - 1] + edges[i]) * 0.5m;
        centers[^1] = edges[^1] + lastW * 0.5m;

        if (value <= centers[0]) return values[0];
        if (value >= centers[^1]) return values[^1];
        for (var i = 0; i < centers.Length - 1; i++)
        {
            if (value <= centers[i + 1])
            {
                var t = (value - centers[i]) / (centers[i + 1] - centers[i]);
                return Math.Round(values[i] + (values[i + 1] - values[i]) * t, 2);
            }
        }
        return values[^1];
    }

    /// <summary>
    /// 竞彩赔率换算成欧赔的**乘数**。
    ///
    /// 2026-12-31 修复单位错误：此前误用 1.139 / 0.95 = 1.20（抽水倍数 ÷ 返奖率），
    /// 正确换算为 EuroReturn / JcReturn = 0.95 / 0.878 ≈ 1.082，取 1.08m。
    /// </summary>
    public const decimal JcToEuro = 1.08m;

    /// <summary>该联赛是否有半全场顺风档的分层数据（仅供诊断输出，不影响计算）。</summary>
    public static bool HasBqForward(string? league)
    {
        var name = LeagueNames.Resolve(league);
        return name.Length > 0 && BqForward.ContainsKey(name);
    }
}
