using System.Text;

namespace AiFootBall.Core.Models;

/// <summary>
/// 每日复盘第一层：只读算法体检与纠偏建议。
///
/// 硬原则：
///   1. 绝不自动修改任何线上权重、门槛或联赛名单；
///   2. 单日样本太小，只看滚动窗口（30 天 / 90 天），且达到最小样本门槛才亮红/黄灯；
///   3. 竞彩看模型概率与实际命中率校准偏差；北单强制并列 RoiBoard / RoiFinal / RoiFinalNet65；
///   4. 影子融合模型沿用项目 0.002 LogLoss 改善门槛。
/// </summary>
public static class AlgorithmHealthReport
{
    /// <summary>玩法/北单红黄灯的最小已结算注数（防止小样本追噪声）。</summary>
    public const int MinAlertSample = 30;

    /// <summary>多盘口融合影子模型评估的最小未见赛果场次。</summary>
    public const int MinShadowMatches = 200;

    /// <summary>影子模型达到「可提交人工评审切换」的 LogLoss 改善门槛（与 ModelWeightStudy 同源）。</summary>
    public const double MinShadowLogLossImprovement = 0.002;

    /// <summary>模型平均概率高出实际命中率多少个百分点时提示校准偏高。</summary>
    public const decimal OverconfidenceAlertGapPct = 8.0m;

    /// <summary>北单 RoiFinal 高出 RoiBoard 多少时提示警惕 SP 虚高。</summary>
    public const decimal BdFinalBoardGapAlert = 0.15m;

    public sealed record PlaySnapshot(
        string PlayType,
        int Total,
        int Hit,
        decimal Roi,
        decimal AvgOdds,
        decimal AvgModelProbPct)
    {
        public decimal HitRatePct => Total <= 0 ? 0m : Math.Round(Hit * 100m / Total, 1);
        public decimal OverconfidencePct => Math.Round(AvgModelProbPct - HitRatePct, 1);
    }

    public sealed record BdSnapshot(
        string Kind,
        int Settled,
        int Hits,
        decimal RoiBoard,
        decimal RoiFinal,
        decimal RoiFinalNet65,
        decimal AvgOdds)
    {
        public decimal HitRatePct => Settled <= 0 ? 0m : Math.Round(Hits * 100m / Settled, 1);
    }

    public sealed record FusionSnapshot(
        string ModelVersion,
        int Days,
        int Matches,
        double EuCloseLogLoss,
        double FusionLogLoss,
        double DeltaLogLoss,
        double EuCloseHitRatePct,
        double FusionHitRatePct,
        int FlipMatches,
        int FlipBaseHits,
        int FlipFusionHits);

    public sealed class Input
    {
        public int ShortDays { get; set; } = 30;
        public int LongDays { get; set; } = 90;
        public IReadOnlyList<PlaySnapshot> ShortPlays { get; set; } = Array.Empty<PlaySnapshot>();
        public IReadOnlyList<PlaySnapshot> LongPlays { get; set; } = Array.Empty<PlaySnapshot>();
        public IReadOnlyList<BdSnapshot> ShortBd { get; set; } = Array.Empty<BdSnapshot>();
        public IReadOnlyList<BdSnapshot> LongBd { get; set; } = Array.Empty<BdSnapshot>();
        public FusionSnapshot? ShortFusion { get; set; }
        /// <summary>90d 官方口径之外被排除的历史/未发布轮次对照说明（只展示）。</summary>
        public string? ExcludedPopulationNote { get; set; }
    }

    public sealed record Finding(string Level, string Scope, string Signal, string Suggestion);

    public sealed record Result(Input Data, IReadOnlyList<Finding> Findings);

    public static Result Evaluate(Input input)
    {
        var findings = new List<Finding>();

        // 1. 大奶各玩法：用较长窗口（90d）判断结构性盈亏与校准偏差，短窗口（30d）补记近期异常
        EvaluatePlays(findings, input.LongDays, input.LongPlays, primary: true);
        EvaluatePlays(findings, input.ShortDays, input.ShortPlays, primary: false);

        // 2. 北单胜平负：双口径（RoiBoard vs RoiFinal vs RoiFinalNet65），同时覆盖 90d 与 30d
        EvaluateBd(findings, input.LongDays, input.LongBd);
        EvaluateBd(findings, input.ShortDays, input.ShortBd);

        // 3. 多盘口融合影子对照（EU+AH+OU vs euClose）
        if (input.ShortFusion is { } f)
        {
            if (f.Matches < MinShadowMatches)
            {
                findings.Add(new Finding(
                    "观察",
                    $"影子融合 {f.Days}d",
                    $"已完赛样本 {f.Matches} 场（未满 {MinShadowMatches} 场）",
                    "继续影子累积，暂不评估切换"));
            }
            else if (f.DeltaLogLoss <= -MinShadowLogLossImprovement)
            {
                findings.Add(new Finding(
                    "绿灯",
                    $"影子融合 {f.Days}d",
                    $"LogLoss {f.EuCloseLogLoss:0.00000}→{f.FusionLogLoss:0.00000}（{f.DeltaLogLoss:+0.00000;-0.00000}），命中 {f.EuCloseHitRatePct:0.00}%→{f.FusionHitRatePct:0.00}%",
                    $"已达到 {MinShadowLogLossImprovement:0.000} 改善门槛，可安排人工评审是否纳入主线"));
            }
            else if (f.DeltaLogLoss < 0)
            {
                findings.Add(new Finding(
                    "观察",
                    $"影子融合 {f.Days}d",
                    $"LogLoss 改善 {f.DeltaLogLoss:+0.00000;-0.00000}（方向占优，未满 {MinShadowLogLossImprovement:0.000} 门槛）",
                    "继续影子累积观察，暂勿改动线上主模型"));
            }
            else if (f.DeltaLogLoss >= 0.001)
            {
                findings.Add(new Finding(
                    "黄灯",
                    $"影子融合 {f.Days}d",
                    $"LogLoss 变差 {f.DeltaLogLoss:+0.00000;-0.00000}（{f.EuCloseLogLoss:0.00000}→{f.FusionLogLoss:0.00000}）",
                    "影子模型在近期未见样本跑输欧赔收盘，检查特征漂移，暂勿接入主线"));
            }
            else
            {
                findings.Add(new Finding(
                    "观察",
                    $"影子融合 {f.Days}d",
                    $"LogLoss 变化 {f.DeltaLogLoss:+0.00000;-0.00000}，与欧赔收盘基本持平",
                    "继续累积样本，不做调整"));
            }
        }

        // 按严重度排序：红灯 → 黄灯 → 绿灯 → 观察
        var ordered = findings
            .OrderBy(x => SeverityRank(x.Level))
            .ToList();

        return new Result(input, ordered);
    }

    private static int SeverityRank(string level) => level switch
    {
        "红灯" => 0,
        "黄灯" => 1,
        "绿灯" => 2,
        _ => 3
    };

    private static void EvaluatePlays(List<Finding> findings, int days, IReadOnlyList<PlaySnapshot> plays, bool primary)
    {
        foreach (var p in plays.Where(x => x.PlayType != "ALL"))
        {
            var scope = $"大奶 {p.PlayType} ({days}d)";
            if (p.Total < MinAlertSample)
            {
                if (primary)
                {
                    findings.Add(new Finding(
                        "观察",
                        scope,
                        $"已结算 {p.Total} 注（未满 {MinAlertSample} 注门槛）",
                        "样本不足，暂不调参或移出玩法"));
                }
                continue;
            }

            var redThreshold = p.PlayType == JcPlayTypes.Bf ? 0.65m : 0.75m;
            if (p.Roi < redThreshold)
            {
                findings.Add(new Finding(
                    "红灯",
                    scope,
                    $"{p.Total}中{p.Hit}（{p.HitRatePct:0.0}%），平注回报 {p.Roi:0.000}（均赔 {p.AvgOdds:0.00}）",
                    "长期明显亏损，建议人工评估移出默认精选、收紧赔率上限或复查细分档位"));
            }
            else if (p.Roi < 0.90m)
            {
                findings.Add(new Finding(
                    "黄灯",
                    scope,
                    $"{p.Total}中{p.Hit}（{p.HitRatePct:0.0}%），平注回报 {p.Roi:0.000}（均赔 {p.AvgOdds:0.00}）",
                    "回报偏弱，建议在下次周复核检查赔率段与联赛结构"));
            }
            else if (primary && p.Roi >= 1.05m)
            {
                findings.Add(new Finding(
                    "绿灯",
                    scope,
                    $"{p.Total}中{p.Hit}（{p.HitRatePct:0.0}%），平注回报 {p.Roi:0.000}（均赔 {p.AvgOdds:0.00}）",
                    "保持当前规则与权重，勿因短期连红随意放宽门槛"));
            }

            // 2026-12-31 修复：兼顾绝对高估 (+8pp)、低概率相对高估 (模型 >= 实际×1.25 且差值 >= 3pp) 及 0 命中虚高 (>= 3pp)
            var relOver = (p.HitRatePct > 0m && p.AvgModelProbPct >= p.HitRatePct * 1.25m && p.OverconfidencePct >= 3.0m)
                          || (p.HitRatePct == 0m && p.AvgModelProbPct >= 3.0m);
            if (p.AvgModelProbPct > 0m && (p.OverconfidencePct >= OverconfidenceAlertGapPct || relOver))
            {
                findings.Add(new Finding(
                    "黄灯",
                    scope + " 校准",
                    $"模型平均给 {p.AvgModelProbPct:0.0}% 但实际命中 {p.HitRatePct:0.0}%（高估 +{p.OverconfidencePct:0.0}pp）",
                    "建议评估提高市场融合权重或引入/收紧温度缩放校准 T"));
            }
        }
    }

    private static void EvaluateBd(List<Finding> findings, int days, IReadOnlyList<BdSnapshot> rows)
    {
        foreach (var b in rows.Where(x => x.Kind != "total"))
        {
            var label = b.Kind == "reverse" ? "反转" : "稳健";
            var scope = $"北单 {label} ({days}d)";
            if (b.Settled < MinAlertSample)
            {
                findings.Add(new Finding(
                    "观察",
                    scope,
                    $"已结算 {b.Settled} 注（未满 {MinAlertSample} 注门槛）",
                    "样本不足，暂不调参"));
                continue;
            }

            if (b.RoiBoard < 0.85m)
            {
                findings.Add(new Finding(
                    "红灯",
                    scope,
                    $"{b.Settled}中{b.Hits}（{b.HitRatePct:0.0}%），推荐时点回报 {b.RoiBoard:0.000} / 开奖SP {b.RoiFinal:0.000} / 0.65折算 {b.RoiFinalNet65:0.000}",
                    "推荐时点口径亏损，建议维持深盘与负 gap 拦截并复核门槛"));
            }
            else if (b.RoiFinalNet65 < 0.85m)
            {
                findings.Add(new Finding(
                    "黄灯",
                    scope,
                    $"推荐时点 {b.RoiBoard:0.000}，乘 0.65 实付估算仅 {b.RoiFinalNet65:0.000}",
                    "实际派奖口径偏弱，调参时须以 0.65 折算和推荐时点为准"));
            }

            var gap = b.RoiFinal - b.RoiBoard;
            if (gap >= BdFinalBoardGapAlert)
            {
                findings.Add(new Finding(
                    "黄灯",
                    scope + " 口径",
                    $"RoiFinal ({b.RoiFinal:0.000}) 虚高于 RoiBoard ({b.RoiBoard:0.000}) +{gap:0.000}",
                    "严禁单看开奖 SP 判断盈利，复核异常跳升场次"));
            }
        }
    }

    public static string ToMarkdown(Result result)
    {
        var d = result.Data;
        var sb = new StringBuilder();
        sb.AppendLine();
        sb.AppendLine("## 算法体检与纠偏建议（只读诊断，不自动改参）");
        sb.AppendLine();
        sb.AppendLine($"> 本节由每日复盘自动生成，仅对滚动窗口（{d.ShortDays} 天 / {d.LongDays} 天）做体检与告警；");
        sb.AppendLine($"> **不会自动修改任何线上权重、门槛或联赛名单**。未满 {MinAlertSample} 注（影子未满 {MinShadowMatches} 场）不亮红/黄灯。");
        sb.AppendLine();

        if (d.ShortPlays.Count > 0 || d.LongPlays.Count > 0)
        {
            sb.AppendLine("### 1. 大奶各玩法滚动表现（已结算且未撤注，按业务键去重）");
            sb.AppendLine();
            sb.AppendLine("| 窗口 | 玩法 | 场次 | 命中 | 命中率 | 均赔 | 模型均概率 | 高估偏差 | 平注回报 |");
            sb.AppendLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
            AppendPlayRows(sb, $"{d.ShortDays}d", d.ShortPlays);
            AppendPlayRows(sb, $"{d.LongDays}d", d.LongPlays);
            if (!string.IsNullOrWhiteSpace(d.ExcludedPopulationNote))
                sb.AppendLine().AppendLine($"> 口径备注：{d.ExcludedPopulationNote}");
            sb.AppendLine();
        }

        if (d.ShortBd.Count > 0 || d.LongBd.Count > 0)
        {
            sb.AppendLine("### 2. 北单胜平负双口径（含 0.65 实付折算）");
            sb.AppendLine();
            sb.AppendLine("| 窗口 | 通道 | 场次 | 命中 | 命中率 | 均赔 | RoiBoard | RoiFinal | RoiFinalNet65 |");
            sb.AppendLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
            AppendBdRows(sb, $"{d.ShortDays}d", d.ShortBd);
            AppendBdRows(sb, $"{d.LongDays}d", d.LongBd);
            sb.AppendLine();
        }

        if (d.ShortFusion is { } f)
        {
            sb.AppendLine($"### 3. 多盘口融合影子对照（`{f.ModelVersion}`，近 {f.Days} 天未见完赛）");
            sb.AppendLine();
            sb.AppendLine($"- 样本：`{f.Matches}` 场；`euClose` LogLoss `{f.EuCloseLogLoss:0.00000}` → 融合 `{f.FusionLogLoss:0.00000}`（变化 `{f.DeltaLogLoss:+0.00000;-0.00000}`）");
            sb.AppendLine($"- 命中率：`{f.EuCloseHitRatePct:0.00}%` → `{f.FusionHitRatePct:0.00}%`；改判场次 `{f.FlipMatches}`（原判中 `{f.FlipBaseHits}` / 融合中 `{f.FlipFusionHits}`）");
            sb.AppendLine();
        }

        sb.AppendLine("### 4. 告警与纠偏建议清单");
        sb.AppendLine();
        if (result.Findings.Count == 0)
        {
            sb.AppendLine("- 暂无可评估样本。");
        }
        else
        {
            sb.AppendLine("| 级别 | 对象 | 观测信号 | 建议动作 |");
            sb.AppendLine("| --- | --- | --- | --- |");
            foreach (var item in result.Findings)
                sb.AppendLine($"| {item.Level} | {item.Scope} | {item.Signal} | {item.Suggestion} |");
        }
        sb.AppendLine();

        return sb.ToString();
    }

    private static void AppendPlayRows(StringBuilder sb, string win, IReadOnlyList<PlaySnapshot> rows)
    {
        foreach (var p in rows)
        {
            var gap = p.AvgModelProbPct > 0m ? $"{p.OverconfidencePct:+0.0;-0.0}pp" : "—";
            sb.AppendLine($"| {win} | {p.PlayType} | {p.Total} | {p.Hit} | {p.HitRatePct:0.0}% | {p.AvgOdds:0.00} | {p.AvgModelProbPct:0.0}% | {gap} | {p.Roi:0.000} |");
        }
    }

    private static void AppendBdRows(StringBuilder sb, string win, IReadOnlyList<BdSnapshot> rows)
    {
        foreach (var b in rows)
        {
            var name = b.Kind switch
            {
                "reverse" => "反转",
                "total" => "合计",
                _ => "稳健"
            };
            sb.AppendLine($"| {win} | {name} | {b.Settled} | {b.Hits} | {b.HitRatePct:0.0}% | {b.AvgOdds:0.00} | {b.RoiBoard:0.000} | {b.RoiFinal:0.000} | {b.RoiFinalNet65:0.000} |");
        }
    }
}
