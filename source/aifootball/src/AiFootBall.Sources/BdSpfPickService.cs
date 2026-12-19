using AiFootBall.Core.Models;
using AiFootBall.Data;
using Microsoft.Extensions.Logging;

namespace AiFootBall.Sources;

/// <summary>
/// 北单「让球胜平负」推荐（2026-11-06 重写为让球盘）。
///
/// 关键纠正：北单主玩法是「让球胜平负」（带让球数 rangqiuNum），不是不让球。
/// 用户实盘看到的是「主队 -1 胜 @2.77」这种让球盘，不是不让球「主胜」。
/// 之前版本错把不让球方向当推荐方向、把平均欧赔当赔率，跟实盘对不上。
///
/// 现在直接复用引擎已算好的让球盘结果：
///   · RecHandicap：让球盘方向（3=让胜 / 1=让平 / 0=让负）；
///   · HandicapProbability：该让球方向打出的概率（引擎用让球盘去水或欧赔反推）；
///   · HandicapOdds：让球盘 SP（开奖前会变，参考值）。
/// 串关正路按 HandicapProbability 降序取前 15（宁缺毋滥；组票规则见 BdTicketRules 2026-12-15 口径）；
/// 必发反向信号场次（主队热门但钱跑客队）单独列「爆冷参考」，不进串关。
/// </summary>
public sealed class BdSpfPickService
{
    /// <summary>串关正路最多取多少场（推断落实：为支持 15串1，上限 15）。</summary>
    public const int MaxSerialPicks = 15;

    /// <summary>
    /// 同一联赛最多取几注（2026-11-10 崩盘后加）。
    ///
    /// 事故：11-10 期（26114）英锦赛 14 场 + 日联杯 4 场，按让球概率降序取前 10，
    /// 结果 **10 注全部落在英锦赛**，日联杯一场没进。当晚 10 注只中 2，回报 0.669。
    /// 前四天（11-06~09）单一联赛最多 2 注，回报分别 1.471 / 1.025 / 0.913 / 0.900。
    ///
    /// 5 天样本不足以证明"集中必亏"，但这是组合构建错误，不需要统计证明：
    /// 把全部仓位押在同一项赛事上，等于把一个赛事的形态风险放大 10 倍。
    /// 英锦赛恰恰是形态最特殊的赛事（538 场：平局仅 17.3%、场均 3.13 球，
    /// 英甲英乙是 25~27% 平局、2.5 球），模型按全库进球分布算的概率在这里天然失真。
    ///
    /// 取 3 而不是 2：北单某些期只有 2~3 个联赛，卡太死会直接出不了票。
    /// </summary>
    public const int MaxPerLeague = 3;

    /// <summary>客胜盈亏指数（PnlIdxAway）深负阈值：钱净流入客胜，主胜热门被爆冷的前兆。</summary>
    public const decimal AwayPnlDeepNegative = -60m;

    /// <summary>主胜盈亏指数（PnlIdxHome）深负阈值：主胜被买重（庄家在主胜结果上亏钱），主胜热门是「假热门」。
    /// 语义订正（2026-11-07，珀斯光荣场公式反推验证）：PnlIdx = Pnl/TotalVolume×100，
    /// 负数一律代表「该方向被买重」，与 PnlIdxAway 深负=钱流入客胜 对称；旧注释「钱逃离主胜」是反的。
    /// 2026-11-07 赛果验证（SkillId=8）后从 -45 退回 -60：11-06 夜场「热门翻车」预测仅 1/5，
    /// 中等强度被买重信号（-37~-56）在北单小联赛基本是噪音（场5德累斯顿 3:0 大胜属错杀）。
    /// 中等强度信号不再踢出串关，只用于「让平优先」提示。</summary>
    public const decimal HomePnlDeepNegative = -60m;

    /// <summary>「主胜大热」阈值：必发主胜占比 ≥70% 才算大热。</summary>
    public const decimal HotRatioThreshold = 70m;

    /// <summary>「主胜大热」的竞彩低水口径（技能10，FbBdHistory 10.8万场回测）：
    /// SPF 主胜 ≤1.5 + 让-1 深盘 → 让平 26.4%、EV 0.92。必发热度和低水满足其一即触发让平档。</summary>
    public const decimal JcLowWaterThreshold = 1.5m;

    /// <summary>深盘让平雷阈值（2026-11-07 三张实购票复盘）：让-1 且让平概率 ≥25% 的场次，
    /// 净胜卡盘近似掷硬币，让胜/让负两侧都可能是坟场（场40 押负、票三押胜，全死在让平）——踢出串关。
    /// 让平命门命中的场次例外：那类场直接改推让平，是出注不是踢出。</summary>
    public const decimal SerialHcpDrawVeto = 25m;

    /// <summary>平局风险提示阈值：模型让平/平局概率 ≥30% 时在推荐理由里明示，用户自己决定要不要。</summary>
    public const decimal DrawRiskNoteThreshold = 30m;

    private readonly RecommendationService _svc;
    private readonly BettingRepository _cards;
    private readonly ILogger<BdSpfPickService>? _log;

    public BdSpfPickService(RecommendationService svc, BettingRepository cards, ILogger<BdSpfPickService>? log = null)
    {
        _svc = svc;
        _cards = cards;
        _log = log;
    }

    public async Task<BdSpfPickDay?> BuildAsync(CancellationToken ct = default)
        => (await BuildDetailAsync(ct)).Day;

    /// <summary>
    /// 生成当天北单让球盘推荐（串关用途）。Day 为 null 时看 <see cref="BdSpfPickBuildResult.Reason"/>。
    /// </summary>
    public async Task<BdSpfPickBuildResult> BuildDetailAsync(CancellationToken ct = default)
    {
        var recs = await _svc.RecommendAsync(Boards.Bd, null, ct);
        if (recs.Count == 0)
            return new BdSpfPickBuildResult { Reason = BdSpfPickBuildReason.NoCards };

        // 北单一期（scheduleDate=今天）的场次会跨到次日凌晨开赛（最晚约 08:50）。
        // BettingCard 没存 scheduleDate/期号，只能用开赛时间界定「今晚这一期」：
        // 取 [今天 00:00, 明天 12:00) 开赛的场次，排除提前预售的未来几天场次。
        var today = DateTime.Today;
        var cutoff = today.AddDays(1).AddHours(12);
        var live = recs
            .Where(r => r.MatchId is > 0 && r.MatchTime is not null
                        && r.MatchTime >= today && r.MatchTime < cutoff
                        && r.MatchTime > DateTime.Now)
            .ToList();

        if (live.Count == 0)
            return new BdSpfPickBuildResult
            {
                Reason = BdSpfPickBuildReason.NoLiveMatches,
                CandidateMatches = recs.Count
            };

        // 技能10（FbBdHistory 10.8万场回测）口径：竞彩低水大热（主胜≤1.5）+ 让-1 深盘 → 让平 26.4%、EV 0.92。
        // 11-06 版只看必发热度（RatioHome≥70），没有必发数据的小联赛（如捷克甲 1.52 让-1）会漏掉。
        var spfHomeByMatch = new Dictionary<long, decimal?>();
        try
        {
            var ids = live.Where(r => r.MatchId is > 0).Select(r => r.MatchId!.Value).Distinct().ToList();
            var cards = await _cards.GetCardsByMatchIdsAsync("bd", ids, ct);
            foreach (var c in cards)
                if (c.MatchId is long mid) spfHomeByMatch[mid] = c.SpfHome;
        }
        catch (Exception ex)
        {
            _log?.LogWarning(ex, "北单推荐读取竞彩卡片主胜水位失败");
        }

        var steady = new List<BdSpfPick>();
        var steadyBeforePrice = 0;
        var reverse = new List<BdSpfPick>();
        var filteredDeepNoTotal = 0;
        var filteredExtremeHot = 0;

        foreach (var r in live)
        {
            // 联赛黑名单（2026-11-07 用户拍板）：澳超整类不进串关——无升降级+高方差+判罚争议高发，
            // 11-07 珀斯光荣（越位进球判有效）正是实购 4 串 1 的挂腿。名单见 NoParlayLeagues。
            if (NoParlayLeagues.IsExcluded(r.LeagueName)) continue;

            // 没有让球盘方向（引擎没算出让球结果）的场次跳过。
            if (r.RecHandicap is not char hside) continue;

            if (RecommendationSelection.IsBdDeepWithoutTotal(r))
            {
                filteredDeepNoTotal++;
                continue;
            }

            var hotRatio = hside == '3' ? r.RatioHome : hside == '0' ? r.RatioAway : null;
            if (hotRatio is decimal hr && hr >= RecommendationScoring.ExtremeHotRatio)
            {
                filteredExtremeHot++;
                continue;
            }

            // 教训 1e/1l（11-07 赛果验证 2/2：町田2:1申花、场40克拉科夫2:1、场49阿根廷独立2:1）：
            // 主胜大热 + 深盘让-1 + 引擎还推「让胜」（追大热）→ 「赢球不赢盘」让平才是高概率落点，
            // 让胜（需净胜≥2）是负期望陷阱。把方向改成让平档。
            // 大热两个口径满足其一即可：必发 RatioHome≥70，或竞彩 SPF 主胜低水≤1.5（技能10）。
            var spfHome = r.MatchId is long mid2 && spfHomeByMatch.TryGetValue(mid2, out var sh) ? sh : null;
            var hotByBf = (r.RatioHome ?? 0) >= HotRatioThreshold;
            var hotByJc = spfHome is decimal s && s > 0 && s <= JcLowWaterThreshold;
            if (r.Handicap is decimal dh && dh <= -1m
                && (hotByBf || hotByJc)
                && hside == '3'
                && r.HandicapDrawProbability is decimal dp)
            {
                steady.Add(BuildDrawPick(r, dp, r.HandicapDrawOdds));
                continue;
            }

            // 深盘让平雷（2026-11-07 票复盘：15 条挂腿 9 条死于"平"）：让-1 且让平概率≥25%，
            // 剩下的让胜/让负方向是掷硬币，不进串关（让平命门命中的已经在上面改推让平了）。
            if (r.Handicap is decimal dh2 && dh2 <= -1m
                && r.HandicapDrawProbability is decimal dv && dv >= SerialHcpDrawVeto)
            {
                continue;
            }

            // 必发反向信号：主队被买成大热，且主胜被买重（PnlIdx 深负）/客胜被买重 → 让球盘方向可能翻车，单独列不进串关。
            if (IsReverseSignal(r, hside))
            {
                reverse.Add(BuildPick(r, hside, reversed: true));
                continue;
            }

            // 串关正路：直接采用引擎的让球盘方向，按让球概率排序。
            steady.Add(BuildPick(r, hside, reversed: false));
        }

        steadyBeforePrice = steady.Count + reverse.Count;

        // 无价注一律丢弃（2026-11-09 实测事故）：北单是实购串关，回报必须靠赔率算，
        // 没有 SP 的注等于「发了一张买不到价、也算不出回报的票」。
        // 当日实例：克里斯蒂安松 vs 瓦勒伦加（平手盘）让负 41.3% 上榜，Odds=NULL——
        // 该场北单页面抓不到让球 SP，台账里成了空价行，结算分母里也白占一格。
        // 注意与竞彩 ForJcHandicap 的区别：那边「水位未知保留」是为了不误杀数据缺口下的正常注（单关，回报事后补）；
        // 北单做的是串关，缺一腿就整串作废，所以这里必须硬拦。
        steady = steady.Where(HasUsablePrice).ToList();
        reverse = reverse.Where(HasUsablePrice).ToList();

        // 精选层输入：Cap 之前的串关正路全集（双概率落库口径不变，精选另算）。
        var serialSamplingPool = steady.ToList();

        // 串关正路：按让球盘概率降序取前 MaxSerialPicks（宁缺毋滥），同一联赛不超过 MaxPerLeague 注，
        // 再按场次号升序展示。
        //
        // 为什么要显式循环而不是 Where 过滤：Where 带外部计数状态时，集合被二次枚举会重复计数
        // （Take 之后还有 OrderBy，多次枚举是常态），计数一乱就可能放出超过上限的注。
        steady = CapPerLeague(
                steady.OrderByDescending(p => p.HandicapProbability ?? 0),
                MaxSerialPicks,
                MaxPerLeague)
            .OrderBy(p => MatchNoKey(p.MatchNo))
            .ToList();

        // 爆冷参考：按「钱往客胜跑」的坚决度（客胜盈亏深负优先）排序。
        reverse = reverse
            .OrderBy(p => p.PnlIdxAway ?? 999)
            .ToList();

        if (steady.Count == 0 && reverse.Count == 0)
        {
            var reason = RecommendationService.LastBdSpFetchFailed && steadyBeforePrice == 0
                ? BdSpfPickBuildReason.SpFetchFailed
                : steadyBeforePrice > 0
                    ? BdSpfPickBuildReason.AllDroppedNoPrice
                    : filteredDeepNoTotal + filteredExtremeHot > 0
                        ? BdSpfPickBuildReason.AllFilteredByRules
                        : BdSpfPickBuildReason.AllDroppedNoPrice;
            return new BdSpfPickBuildResult
            {
                Reason = reason,
                CandidateMatches = recs.Count,
                AfterLiveFilter = live.Count,
                SteadyBeforePrice = steadyBeforePrice,
                FilteredDeepNoTotal = filteredDeepNoTotal,
                FilteredExtremeHot = filteredExtremeHot
            };
        }

        var curated = BdSpfCuratedRules.Evaluate(serialSamplingPool);
        foreach (var a in curated.Audit)
        {
            if (a.CuratedPick is { } cp)
                cp.RejectReasons = a.RejectReasons.ToList();
        }

        return new BdSpfPickBuildResult
        {
            Reason = BdSpfPickBuildReason.Ok,
            CandidateMatches = recs.Count,
            AfterLiveFilter = live.Count,
            SteadyBeforePrice = steadyBeforePrice,
            FilteredDeepNoTotal = filteredDeepNoTotal,
            FilteredExtremeHot = filteredExtremeHot,
            Day = new BdSpfPickDay
            {
                Day = DateTime.Today,
                Steady = steady,
                Reverse = reverse,
                FilteredDeepNoTotal = filteredDeepNoTotal,
                FilteredExtremeHot = filteredExtremeHot,
                CuratedPicks = curated.CuratedPicks,
                CuratedAudit = curated.Audit
            }
        };
    }

    /// <summary>对已有采样日补算稳当精选（读库/回放用，不改变 Steady 落库行数）。</summary>
    public static void AttachCuratedLayer(BdSpfPickDay day)
    {
        if (day.CuratedPicks.Count > 0 && day.CuratedAudit.Count > 0) return;
        var curated = BdSpfCuratedRules.Evaluate(day.Steady);
        foreach (var a in curated.Audit)
        {
            if (a.CuratedPick is { } cp)
                cp.RejectReasons = a.RejectReasons.ToList();
        }

        day.CuratedPicks = curated.CuratedPicks;
        day.CuratedAudit = curated.Audit;
    }

    /// <summary>
    /// 这一注有没有可用的北单 SP。串关靠赔率算回报，缺价就没法下、也没法结算，
    /// 所以 <see cref="BdSpfPickService.BuildAsync"/> 在出榜前用它硬拦（2026-11-09 加）。
    /// 门槛用 1.00：赔率 ≤1 在数学上不可能是有效报价，等同于没价。
    /// </summary>
    public static bool HasUsablePrice(BdSpfPick pick) => pick.HandicapOdds is > 1m;

    /// <summary>
    /// 按传入顺序取注，但同一联赛最多 <paramref name="perLeague"/> 注，总数不超过 <paramref name="max"/>。
    /// 联赛名为空的注各自视为独立（不合并计数），避免脏数据被误判成同一联赛。
    /// </summary>
    public static List<BdSpfPick> CapPerLeague(IEnumerable<BdSpfPick> ordered, int max, int perLeague)
    {
        var used = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var kept = new List<BdSpfPick>(max);
        var anon = 0;

        foreach (var p in ordered)
        {
            if (kept.Count >= max) break;

            var league = p.LeagueName;
            if (string.IsNullOrWhiteSpace(league))
            {
                // 无联赛名 → 每注单独占一格，永远不会被上限卡住
                used[$"#anon{anon++}"] = 1;
                kept.Add(p);
                continue;
            }

            used.TryGetValue(league, out var n);
            if (n >= perLeague) continue;
            used[league] = n + 1;
            kept.Add(p);
        }
        return kept;
    }

    /// <summary>场次号排序键：取末尾连续数字做数值排序（"周五001"→1、"25"→25），非数字兜底排最后。</summary>
    private static int MatchNoKey(string? matchNo)
    {
        if (string.IsNullOrWhiteSpace(matchNo)) return int.MaxValue;
        var digits = 0;
        for (var i = matchNo.Length - 1; i >= 0; i--)
        {
            if (!char.IsDigit(matchNo[i])) break;
            digits++;
        }
        if (digits == 0) return int.MaxValue;
        var tail = matchNo[^digits..];
        return int.TryParse(tail, out var n) ? n : int.MaxValue;
    }

    /// <summary>
    /// 反向价值：主队被买成大热，且资金重压在客胜或主胜（教训 1 的「主胜大热反向」）。
    /// 前提是「主队本来是热门」——主胜必发占比得有一定热度（≥40%），
    /// 否则「钱在客胜」只是客队本来的强势，不是反向。
    ///
    /// 语义订正（2026-11-07）：PnlIdx 负数 = 该方向被买重（庄家在该结果上亏钱），
    /// 与 PnlIdxAway 深负=钱流入客胜 对称。旧注释「钱逃离主胜」写反了，逻辑行为不受影响
    /// （主胜被买重 + 占比≥70% 本身就是教训1的「大热反向」画像）。
    ///
    /// 2026-11-06 补充方向维度：只有当「让球方向是让胜（hside='3'，追主队赢）」时，
    /// 「主胜大热 + 主胜被买重」才是自相矛盾的翻车画像。若让球方向本来就是「让负」（已看衰主队），
    /// 那主胜被买重与让负方向并不矛盾，不能轻易误伤（例：场40让-1让负，PnlIdxHome=-52）。
    /// </summary>
    private static bool IsReverseSignal(MatchRecommendation r, char hside)
    {
        if (r.RatioHome is not decimal rh || rh < 40m) return false;
        // 客胜盈亏深负（钱净流入客胜）——不管让球方向，主胜热门被客队爆冷的前兆。
        if (r.PnlIdxAway is <= AwayPnlDeepNegative) return true;
        // 主胜大热且主胜被买重（庄家在此结果亏钱）——只有「追主队的让胜」方向才自相矛盾，是假热门；
        // 「让负」方向本来就赌主队输盘，不标反向。
        if (hside == '3' && rh >= HotRatioThreshold && r.PnlIdxHome is <= HomePnlDeepNegative) return true;
        return false;
    }

    /// <summary>
    /// 「赢球不赢盘」让平档（教训 1e/1l）：主胜大热 + 深盘让-1 时，
    /// 强队最可能「只赢 1 球」——让平（北单 SP 通常 3.4~3.6）才是高概率落点，
    /// 让胜（需净胜≥2）是资金追热买出来的负期望陷阱。
    /// </summary>
    private static BdSpfPick BuildDrawPick(MatchRecommendation r, decimal drawProb, decimal? drawOdds)
    {
        var pick = BuildPick(r, '1', reversed: false);
        pick.HandicapProbability = Math.Round(drawProb, 1);
        pick.HandicapOdds = drawOdds;
        pick.Odds = drawOdds;
        // 方向已被改成「让平」，而 r 里的这两个值存的是原方向（让胜）的概率。
        // 直接留着就是错配数据 —— 实测今日 19 号场（谢周三 让-1 让平）就出现了
        // MarketProb=34.0%（让胜的市场概率）挂在让平这一注上。两个都置空。
        pick.HandicapModelProb = null;
        pick.HandicapMarketProb = null;
        pick.Confidence = (int)Math.Round(drawProb);
        var hcp = r.Handicap is decimal h ? $"{h:0.##}" : "?";
        pick.Reason = $"让{hcp} 让平；赢球不赢盘（大热+深盘，只赢1球概率高）" +
                      (r.RatioHome is decimal rh ? $"；主胜必发 {rh:0.#}%" : "") +
                      (drawOdds is decimal o ? $"；SP {o:0.00}" : "");
        return pick;
    }

    private static BdSpfPick BuildPick(MatchRecommendation r, char hside, bool reversed)
    {
        // 让球盘方向的中文名。
        var hsideName = BdSpfCuratedRules.HandicapOutcomeName(r.Handicap, hside);

        return new BdSpfPick
        {
            MatchId = r.MatchId ?? 0,
            MatchNo = r.MatchNo,
            LeagueName = r.LeagueName,
            HomeTeam = r.HomeTeam,
            AwayTeam = r.AwayTeam,
            MatchTime = r.MatchTime,
            // 不让球方向保留（仅参考，北单不卖），Side 仍按让球方向填以兼容旧前端，但真正投注看 HandicapSide。
            Side = hside,
            SideName = hsideName,
            Odds = r.HandicapOdds,
            Handicap = r.Handicap,
            HandicapSide = hside,
            HandicapSideName = hsideName,
            HandicapProbability = r.HandicapProbability,
            // 模型 vs 市场双留（2026-11-11）：方向是按市场概率选的，所以 HandicapProbability 就是市场值。
            // 不把模型自己的概率也存下来，就永远无法回答「这套推荐到底比盘口准不准」。
            HandicapModelProb = r.HandicapModelProbability,
            HandicapMarketProb = r.HandicapMarketProbability,
            HandicapOdds = r.HandicapOdds,
            HitProbability = r.HitProbability,
            MarketProb = r.MarketProb,
            RatioHome = r.RatioHome,
            RatioAway = r.RatioAway,
            PnlIdxHome = r.PnlIdxHome,
            PnlIdxAway = r.PnlIdxAway,
            Kind = reversed ? "reverse" : "steady",
            Confidence = (int)Math.Round(r.HandicapProbability ?? 0),
            Reason = BuildReason(r, hside, reversed)
        };
    }

    private static string BuildReason(MatchRecommendation r, char hside, bool reversed)
    {
        var bits = new List<string>();
        var hcp = r.Handicap is decimal h ? (h > 0 ? $"+{h:0.##}" : $"{h:0.##}") : "?";
        bits.Add($"让{hcp}");
        if (r.HandicapProbability is decimal hp) bits.Add($"让球概率 {hp:0.#}%");
        if (r.RatioHome is decimal rh) bits.Add($"主胜必发 {rh:0.#}%");
        if (r.RatioAway is decimal ra) bits.Add($"客胜必发 {ra:0.#}%");
        if (r.PnlIdxAway is decimal pa && pa <= AwayPnlDeepNegative) bits.Add($"客胜盈亏 {pa:0}（钱入客胜）");
        // 平局/让平风险明示（2026-11-07 票复盘：3 场平局 + 2 场让平杀掉 9 条腿）。受让+1/平手盘时让平≈平局。
        if (r.HandicapDrawProbability is decimal dpr && dpr >= DrawRiskNoteThreshold)
            bits.Add($"平局/让平风险 {dpr:0.#}%");
        if (reversed) bits.Add("主胜假热门反向，不进串关");
        return string.Join("；", bits);
    }
}
