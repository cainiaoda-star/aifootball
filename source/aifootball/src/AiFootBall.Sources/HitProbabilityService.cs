using AiFootBall.Core.Models;
using AiFootBall.Data;

namespace AiFootBall.Sources;

/// <summary>给推荐标上预计命中率。模型按时间切分后缓存半小时。</summary>
public sealed class HitProbabilityService
{
    private readonly BettingRepository _repo;
    private readonly MilkModelFitStore? _fitStore;
    private readonly MaintenanceGate _maintenance;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);
    private Snapshot _cache = Snapshot.Empty;
    private DateTime _cachedAt = DateTime.MinValue;

    /// <summary>
    /// 上一次拟合失败的原因（成功时清空）。
    ///
    /// 2026-11-05 加：原来这里 catch 之后静默换成 Empty，还把「空模型」当成正常结果缓存半小时。
    /// 后果是大奶榜整整半小时一场不出，而接口只说一句「0 注」，看的人以为是「今天没有正期望的注」，
    /// 实际是模型根本没跑起来。失败必须能说出来，而且不能被缓存住。
    /// </summary>
    public string? LastError { get; private set; }

    /// <summary>
    /// 最近一次刷新的留痕诊断。发布不得读它：下一次刷新会盖掉，和已经取出的快照不是同一轮。
    /// </summary>
    public string? LastTraceError { get; private set; }

    /// <summary>测试可让诊断写入抛错。生产为 null。抛错不得阻止缓存更新。</summary>
    internal Action<string>? TraceDiagnostic { get; set; }

    internal void SeedCache(Snapshot snapshot)
    {
        _cache = snapshot;
        _cachedAt = DateTime.UtcNow;
    }

    internal Snapshot Cached => _cache;

    internal void WriteTraceDiagnostic(string reason)
    {
        try
        {
            LastTraceError = reason;
            TraceDiagnostic?.Invoke(reason);
        }
        catch
        {
            // 诊断写失败也不换缓存。当次原因已经在快照的 TraceError 上。
        }
    }

    internal void CommitComputedSnapshot(Snapshot snapshot)
    {
        _cache = snapshot;
        _cachedAt = DateTime.UtcNow;
    }

    /// <summary>测试替换真实拟合。生产为 null。</summary>
    internal Func<CancellationToken, Task>? RefreshOverride { get; set; }

    public MaintenanceGate Maintenance => _maintenance;

    public HitProbabilityService(BettingRepository repo, MilkModelFitStore? fitStore = null, MaintenanceGate? maintenance = null)
    {
        _repo = repo;
        _fitStore = fitStore;
        _maintenance = maintenance ?? new MaintenanceGate();
    }

    internal void MarkCacheExpired() => _cachedAt = DateTime.UtcNow - CacheTtl - TimeSpan.FromMinutes(1);

    public async Task<Snapshot> GetSnapshotAsync(CancellationToken ct = default)
    {
        // 有未过期的快照就直接返回，不启动拟合。
        // 过期但仍有快照时，正常态在后台刷新并立刻返回旧快照（2026-11-05：避免请求干等 30 秒）。
        // 维护态不启动新拟合。有快照就继续用它；没有快照就明确不可用，不造一份空分布。
        if (_cache.Loaded && DateTime.UtcNow - _cachedAt < CacheTtl)
            return _cache;

        var scheduled = _maintenance.TrySchedule(MaintenanceScope.ModelRefresh, RunTrackedRefreshAsync, out var work);
        if (!scheduled)
        {
            if (_cache.Loaded) return _cache;
            throw new MaintenanceUnavailableException();
        }

        if (_cache.Loaded) return _cache;

        // 冷启动必须等这一次拟合写完。调用方取消只结束等待，登记要等任务自己结束才释放。
        await work!.Task.WaitAsync(ct).ConfigureAwait(false);
        return _cache;
    }

    private async Task RunTrackedRefreshAsync()
    {
        try
        {
            if (RefreshOverride is not null)
                await RefreshOverride(CancellationToken.None).ConfigureAwait(false);
            else
                await RefreshAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            throw;
        }
    }

    private async Task<Snapshot> RefreshAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (DateTime.UtcNow - _cachedAt < CacheTtl && _cache.Loaded)
                return _cache;

            try
            {
                // 拟合时刻只取一次，取样与 Fit 用同一个值（2026-11-13）。
                // 之前线上 Fit 不传 asOf，模型对「开赛时间在未来却已有比分」的场次毫无防备：
                // 库里有 2 场这种脏数据，把版本戳的拟合窗口推到两天之后。
                // 现在取样 SQL 与 Fit 两层都卡这个时刻，任何一层漏了，另一层还能兜住。
                var fitMoment = DateTime.Now;
                var rows = await _repo.GetHitTrainingRowsAsync(ct);
                var buckets = await _repo.GetHitBucketsAsync(ct);
                var batch = await _repo.GetScoreSamplesWithClockAsync(ct, asOf: fitMoment);
                var map = new Dictionary<(char Side, string Band), (int Hits, int Total)>();
                foreach (var b in buckets)
                {
                    if (string.IsNullOrEmpty(b.Side)) continue;
                    map[(b.Side[0], b.Band)] = (b.Hits, b.Total);
                }
                var scores = ScorelineModel.Fit(batch.Samples, asOf: fitMoment);
                // 留痕失败只让实例编号空着。拟合结果照常换进缓存，其它调用方仍拿到新模型。
                long? instanceId = null;
                string? traceError = null;
                LastTraceError = null;
                if (scores.Ready && scores.Trace is not null && _fitStore is not null)
                {
                    try
                    {
                        instanceId = await _fitStore.SaveReadyInstanceAsync(
                            scores.Trace, fitMoment, batch.QueryClock,
                            MilkPickEngine.FitConfigVersion(), ct);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        instanceId = null;
                        traceError = MilkFitTraceDiagnostics.DescribePersist(ex, fitMoment, batch.QueryClock);
                        WriteTraceDiagnostic(traceError);
                    }
                }
                var computed = new Snapshot(
                    HitProbabilityModel.Fit(rows), map, true, scores, instanceId, traceError);
                CommitComputedSnapshot(computed);
                LastError = null;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 失败不写缓存：_cachedAt 停在旧值，下一次请求会重试整条拟合。
                // 换来的代价是数据库抖动期间每次请求都要多试一次，但比「空半小时还理直气壮」好。
                LastError = ex.Message;
                _cache = new Snapshot(HitProbabilityModel.DevigOnly, new(), true, ScorelineModel.Empty);
                return _cache;
            }

            _cachedAt = DateTime.UtcNow;
            return _cache;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>标上预计命中率。模型明显强于规则时改方向，返回方向是否变了。</summary>
    public static bool Stamp(
        MatchRecommendation rec, Snapshot snapshot,
        decimal? home, decimal? draw, decimal? away,
        decimal? ahOpen, decimal? ahClose,
        bool allowSideChange = true,
        HitTrainingRow? context = null)
    {
        var price = HitRateMath.Devig(home, draw, away);
        if (price is null) return false;

        var modelPrice = context is not null
            ? snapshot.Model.PredictWithContext(context)
            : snapshot.Model.Predict(
                home, draw, away, ahOpen, ahClose, rec.RatioHome, rec.RatioAway, rec.RatioDraw,
                rec.LeagueName, rec.HomeOddsDelta);
        if (modelPrice.Home <= 0 && modelPrice.Draw <= 0 && modelPrice.Away <= 0)
            modelPrice = price.Value;

        var changed = allowSideChange
                      && snapshot.Model.UsesLogistic
                      && TryApplyModelSide(rec, modelPrice, home, draw, away);

        if (rec.RecResult is not char side || side is not ('3' or '1' or '0')) return changed;
        var p0 = side switch
        {
            '3' => modelPrice.Home,
            '1' => modelPrice.Draw,
            _ => modelPrice.Away
        };
        if (p0 <= 0)
        {
            p0 = side switch { '3' => price.Value.Home, '1' => price.Value.Draw, _ => price.Value.Away };
        }

        // 市场基准：同一方向的去水概率。模型与它的差值就是「这单到底有没有 edge」。
        var marketP = side switch { '3' => price.Value.Home, '1' => price.Value.Draw, _ => price.Value.Away };
        rec.MarketProb = Math.Round(marketP <= 0 ? 0m : marketP * 100m, 1);

        var odds = side switch { '3' => home, '1' => draw, _ => away };
        var band = odds is > 1 ? HitRateMath.OddsBand(odds.Value) : "";
        var hits = 0;
        var total = 0;
        if (band.Length > 0 && snapshot.Buckets.TryGetValue((side, band), out var bucket))
        {
            hits = bucket.Hits;
            total = bucket.Total;
        }

        // 2026-12-26 修复 P0-3：不再用 HitRateMath.Shrink(hits, total, p0) 把单场概率拉向水位段无条件均值。
        // 原公式在 total=1000（均值 50%）时会把 p0=75% 强队坍缩成 51.9%，越跑越平庸。
        // 历史桶命中率仍交给下方 ApplyEmpiricalGate 做降级判断（那里的先验是 55% 精选门槛，符合统计用途）。
        rec.HitProbability = Math.Round(p0 * 100m, 1);
        rec.HitProbabilityNote = snapshot.Model.UsesLogistic
            ? "去水后用欧赔升降、亚盘和必发校准（保留单场区分度）"
            : "去水后的市场隐含概率（保留单场区分度）";

        // 落库用：水位是「这条预测值多少钱」的唯一凭据，模型标识用来事后区分
        // 哪一版模型给出的预测，避免模型换代后把两批结论混在一起算校准。
        rec.PickOdds = odds;
        rec.ModelTag = BuildModelTag(snapshot.Model);

        // 该侧×水位段历史命中偏低时，硬编码置信度让位给经验率，并可能踢出精选
        ApplyEmpiricalGate(rec, hits, total, odds);
        return changed;
    }

    /// <summary>
    /// 模型标识。只保留能区分「预测能力是否变化」的要素：是否走了回归、训练样本量、
    /// 留出集 Brier。不写时间戳——同一版模型跨天应当可以合并统计。
    /// </summary>
    private static string BuildModelTag(HitProbabilityModel model)
    {
        if (!model.UsesLogistic) return $"devig n={model.TrainCount}";
        return $"logistic n={model.TrainCount} b={model.HoldoutBrierModel:0.0000}/{model.HoldoutBrierDevig:0.0000}";
    }

    /// <summary>
    /// 规则先给方向。模型三项里最高的一项领先次高至少 5 个点、且不低于 50% 时，可以改方向。
    /// 水位低于 1.90 不改上去。平局只作参考，不进精选。必发 ≥75% 不追。
    /// </summary>
    internal static bool TryApplyModelSide(
        MatchRecommendation rec,
        (decimal Home, decimal Draw, decimal Away) p,
        decimal? home, decimal? draw, decimal? away)
    {
        var best = '3';
        var top = p.Home;
        if (p.Draw > top) { best = '1'; top = p.Draw; }
        if (p.Away > top) { best = '0'; top = p.Away; }
        var second = best switch
        {
            '3' => Math.Max(p.Draw, p.Away),
            '1' => Math.Max(p.Home, p.Away),
            _ => Math.Max(p.Home, p.Draw)
        };
        var lead = top - second;
        if ((best == '3' && rec.RatioHome >= RecommendationScoring.ExtremeHotRatio)
            || (best == '0' && rec.RatioAway >= RecommendationScoring.ExtremeHotRatio))
            return false;

        var odds = best switch { '3' => home, '1' => draw, _ => away };
        if (best == '1')
        {
            if (top < 0.42m || lead < 0.04m) return false;
            if (rec.RecResult is '3' or '0' && rec.SignalLevel >= 2 && top < 0.48m) return false;
            var was = rec.RecResult;
            rec.RecResult = '1';
            rec.SignalLevel = 1;
            rec.Confidence = Math.Min(45m, decimal.Round(top * 100m, 1));
            rec.IsOddsFallback = false;
            if ((rec.Tags & SignalTag.DrawByModel) == 0)
            {
                rec.Tags |= SignalTag.DrawByModel | SignalTag.NotFeatured;
                rec.SignalDesc += "；模型看平，不进精选";
            }
            return was != '1';
        }

        var strong = top >= 0.50m && lead >= 0.05m;
        if (!strong) return false;
        if (odds is < RecommendationScoring.MinPublishOdds) return false;
        if (rec.RecResult == best) return false;

        var previous = rec.RecResult;
        rec.RecResult = best;
        rec.SignalLevel = 2;
        rec.Confidence = Math.Max(RecommendationScoring.PublishConfidence, decimal.Round(top * 100m, 1));
        rec.IsOddsFallback = false;
        // 「模型改看客胜」也是单信号客向，长水降权要按它判，所以和「大升看客胜」同一位。
        if (best == '0') rec.Tags |= SignalTag.AwayPick;
        var name = best == '3' ? "主胜" : "客胜";
        rec.SignalDesc += $"；模型改看{name} {top * 100m:0.#}%";
        return previous != best;
    }

    /// <summary>
    /// 样本够时：用真实命中率校正置信度。水位段低于精选门槛则降权，等级 3 也同样。
    /// 超低水热门不在这里误杀，市场价已经定价了命中率。
    /// 样本量分级：≥40 场才允许踢出精选，20~39 场只调置信度，20 场以下完全不动。
    /// 12 场的点估计区间约 ±28 点，拿它否决 944 场的 55 门槛属于用噪声推翻证据。
    /// </summary>
    internal static void ApplyEmpiricalGate(
        MatchRecommendation rec, int hits, int total, decimal? pickOdds)
    {
        if (total < RecommendationScoring.MinSampleForConfidence || rec.RecResult is null || rec.IsOddsFallback) return;
        if (pickOdds is > 1m and < 1.40m) return;

        var rate = 100m * hits / total;
        // 先验取精选门槛本身：扣掉运气成分，样本越少越贴近先验，不会把 1/12 当成 8.3%。
        var prior = RecommendationScoring.MinFeaturedHitProbability / 100m;
        var shrunk = 100m * HitRateMath.Shrink(hits, total, prior);

        if (rec.Confidence is decimal conf)
            rec.Confidence = Math.Round(0.35m * conf + 0.65m * shrunk, 1);

        if (total < RecommendationScoring.MinSampleForDemote) return;
        if (shrunk >= RecommendationScoring.MinFeaturedHitProbability || rec.SignalLevel < 2) return;

        rec.SignalLevel = 1;
        if (rec.Confidence is null || rec.Confidence >= RecommendationScoring.PublishConfidence)
            rec.Confidence = Math.Min(rec.Confidence ?? 55m, 55m);
        rec.Tags |= SignalTag.NotFeatured;
        rec.SignalDesc += $"；该侧水位段历史命中 {rate:0.#}%({hits}/{total})，收缩后 {shrunk:0.#}%，降权不进精选";
    }

    public sealed class Snapshot
    {
        public static Snapshot Empty { get; } = new(HitProbabilityModel.DevigOnly, new(), false, ScorelineModel.Empty);

        public Snapshot(
            HitProbabilityModel model,
            Dictionary<(char Side, string Band), (int Hits, int Total)> buckets,
            bool loaded,
            ScorelineModel? scores = null,
            long? fitInstanceId = null,
            string? traceError = null)
        {
            Model = model;
            Buckets = buckets;
            Loaded = loaded;
            Scores = scores ?? ScorelineModel.Empty;
            FitInstanceId = fitInstanceId is > 0 ? fitInstanceId : null;
            TraceError = string.IsNullOrEmpty(traceError) ? null : traceError;
        }

        public HitProbabilityModel Model { get; }
        public Dictionary<(char Side, string Band), (int Hits, int Total)> Buckets { get; }
        public bool Loaded { get; }
        public ScorelineModel Scores { get; }

        /// <summary>
        /// 已提交的 ready 拟合实例。null 表示这份快照可以拿来算，但留痕还没就绪。
        /// 轮次只能引用非空值，并且发布前还要再确认库里的状态是 ready。
        /// </summary>
        public long? FitInstanceId { get; }

        /// <summary>这份快照自己的留痕失败原因。后续刷新不会改这个字符串。</summary>
        public string? TraceError { get; }
    }
}
