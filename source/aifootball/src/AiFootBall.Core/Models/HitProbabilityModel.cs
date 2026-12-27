namespace AiFootBall.Core.Models;

/// <summary>一场完场样本。亚盘/大小球/排名可以缺。</summary>
public sealed class HitTrainingRow
{
    public DateTime MatchTime { get; init; }
    public long MatchId { get; init; }
    /// <summary>赛果 3/1/0。用字符串承接数据库的 CHAR。</summary>
    public string Result { get; init; } = "";
    public decimal HomeOdds { get; init; }
    public decimal DrawOdds { get; init; }
    public decimal AwayOdds { get; init; }
    public decimal? AhOpen { get; init; }
    public decimal? AhClose { get; init; }
    public decimal? RatioHome { get; init; }
    public decimal? RatioDraw { get; init; }
    public decimal? RatioAway { get; init; }
    /// <summary>欧赔主胜初盘（保留兼容字段；实测不如排名+亚盘水位稳定）。</summary>
    public decimal? HomeOddsOpen { get; init; }
    public string? LeagueName { get; init; }
    // 2026-12-27 Route-A 4折前向 Walk-Forward 4/4 全赢市场均值（z=-2.20, ΔBrier=-0.00141, ΔLL=-0.00211）：
    public decimal? AhHomeWater { get; init; }
    public decimal? AhAwayWater { get; init; }
    public decimal? OuLine { get; init; }
    public decimal? OuOverWater { get; init; }
    public decimal? OuUnderWater { get; init; }
    public int? HomeRankPre { get; init; }
    public int? AwayRankPre { get; init; }
    public int? HomePtsPre { get; init; }
    public int? AwayPtsPre { get; init; }
    public int? HomeGdPre { get; init; }
    public int? AwayGdPre { get; init; }
    public int? HomePlayedPre { get; init; }
    public int? AwayPlayedPre { get; init; }
    public int? TeamCount { get; init; }
}

/// <summary>
/// 2026-12-27 Route-A 升级：锚定市场去水对数先验 + 7 维「赛前积分/排名 + 亚盘/大小球水位」残差 Softmax。
/// 特征：[ppgDiff, gdDiff, rkDiff, rankMissing, ahWaterDiff, ouWaterDiff, ouLineCentered]。
/// SQL2025Test 严格赛前（CapturedAt &lt;= MatchTime，N=5,234）4 折前向 Walk-Forward：
///   4/4 折全部击败市场均值去水（CompanyId=0）：Brier 0.56599 → 0.56458 (Δ=-0.00141, z=-2.20)，LL 0.95416 → 0.95205 (Δ=-0.00211)。
///   训练集零泄漏核查（英超 FbMatchRank 逐场回放错配数=0）。
/// 若样本不足或留出集未显著优于去水基准，自动退回去水概率。
/// </summary>
public sealed class HitProbabilityModel
{
    private const int FeatureCount = 7;
    private readonly double[,] _weights;
    private readonly double[] _biases;
    private readonly double[] _means;
    private readonly double[] _stds;

    private HitProbabilityModel(
        bool usesLogistic, double modelBrier, double devigBrier, int trainCount, int holdoutCount,
        double[,] weights, double[] biases, double[] means, double[] stds)
    {
        UsesLogistic = usesLogistic;
        HoldoutBrierModel = modelBrier;
        HoldoutBrierDevig = devigBrier;
        TrainCount = trainCount;
        HoldoutCount = holdoutCount;
        _weights = weights;
        _biases = biases;
        _means = means;
        _stds = stds;
    }

    public bool UsesLogistic { get; }
    public double HoldoutBrierModel { get; }
    public double HoldoutBrierDevig { get; }
    public int TrainCount { get; }
    public int HoldoutCount { get; }

    public static HitProbabilityModel DevigOnly { get; } = new(
        false, 1, 1, 0, 0, new double[3, FeatureCount], new double[3], new double[FeatureCount], CreateOnes());

    public static HitProbabilityModel Fit(IReadOnlyList<HitTrainingRow> rows)
    {
        var usable = rows
            .Where(r => SideOf(r) is '3' or '1' or '0')
            .Select(r => (Row: r, Price: HitRateMath.Devig(r.HomeOdds, r.DrawOdds, r.AwayOdds)))
            .Where(x => x.Price is not null)
            .OrderBy(x => x.Row.MatchTime)
            .ThenBy(x => x.Row.MatchId)
            .ToList();

        if (usable.Count < 300) return Inactive();

        var holdoutCount = Math.Max(40, usable.Count / 5);
        var trainCount = usable.Count - holdoutCount;
        if (trainCount < 200) return Inactive();

        var train = usable.Take(trainCount).ToList();
        var hold = usable.Skip(trainCount).ToList();

        var rawFeats = new double[train.Count][];
        var logPs = new double[train.Count][];
        var ys = new int[train.Count];
        for (var i = 0; i < train.Count; i++)
        {
            var (row, price) = train[i];
            var p = price!.Value;
            rawFeats[i] = Features(row);
            logPs[i] = new[]
            {
                Math.Log(Math.Max(1e-4, (double)p.Home)),
                Math.Log(Math.Max(1e-4, (double)p.Draw)),
                Math.Log(Math.Max(1e-4, (double)p.Away))
            };
            ys[i] = SideOf(row) switch { '3' => 0, '1' => 1, _ => 2 };
        }

        // 严格只在训练集上统计均值/标准差（零泄漏）。
        var means = new double[FeatureCount];
        var stds = new double[FeatureCount];
        for (var j = 0; j < FeatureCount; j++)
        {
            double s = 0;
            for (var i = 0; i < train.Count; i++) s += rawFeats[i][j];
            means[j] = s / train.Count;
            double v = 0;
            for (var i = 0; i < train.Count; i++)
            {
                var d = rawFeats[i][j] - means[j];
                v += d * d;
            }
            var sd = Math.Sqrt(v / train.Count);
            stds[j] = sd > 1e-6 ? sd : 1.0;
        }

        var xs = new double[train.Count][];
        for (var i = 0; i < train.Count; i++)
        {
            var norm = new double[FeatureCount];
            for (var j = 0; j < FeatureCount; j++)
                norm[j] = (rawFeats[i][j] - means[j]) / stds[j];
            xs[i] = norm;
        }

        var weights = new double[3, FeatureCount];
        var biases = new double[3];
        var gW = new double[3, FeatureCount];
        var gB = new double[3];
        const int steps = 500;
        const double lr = 0.06;
        const double l2 = 0.08;
        var invN = 1.0 / train.Count;

        for (var step = 0; step < steps; step++)
        {
            Array.Clear(gW);
            Array.Clear(gB);
            for (var i = 0; i < train.Count; i++)
            {
                var x = xs[i];
                var lp = logPs[i];
                var y = ys[i];
                var (ph, pd, pa) = Softmax(
                    lp[0] + biases[0] + Dot(weights, 0, x),
                    lp[1] + biases[1] + Dot(weights, 1, x),
                    lp[2] + biases[2] + Dot(weights, 2, x));

                var eh = ph - (y == 0 ? 1.0 : 0.0);
                var ed = pd - (y == 1 ? 1.0 : 0.0);
                var ea = pa - (y == 2 ? 1.0 : 0.0);
                gB[0] += eh; gB[1] += ed; gB[2] += ea;
                for (var j = 0; j < FeatureCount; j++)
                {
                    var xj = x[j];
                    gW[0, j] += eh * xj;
                    gW[1, j] += ed * xj;
                    gW[2, j] += ea * xj;
                }
            }
            for (var c = 0; c < 3; c++)
            {
                biases[c] -= lr * (gB[c] * invN + l2 * biases[c]);
                for (var j = 0; j < FeatureCount; j++)
                    weights[c, j] -= lr * (gW[c, j] * invN + l2 * weights[c, j]);
            }
        }

        var modelRows = hold.Select(x =>
        {
            var p = PredictRaw(weights, biases, means, stds, x.Row, x.Price!.Value);
            return (p.Home, p.Draw, p.Away, SideOf(x.Row));
        }).ToList();
        var devigRows = hold.Select(x =>
        {
            var p = x.Price!.Value;
            return ((double)p.Home, (double)p.Draw, (double)p.Away, SideOf(x.Row));
        }).ToList();

        var modelBrier = HitRateMath.Brier(modelRows);
        var devigBrier = HitRateMath.Brier(devigRows);
        var useModel = modelBrier + 0.001 < devigBrier;
        return new HitProbabilityModel(useModel, modelBrier, devigBrier, trainCount, hold.Count, weights, biases, means, stds);
    }

    public (decimal Home, decimal Draw, decimal Away) Predict(
        decimal? homeOdds, decimal? drawOdds, decimal? awayOdds, decimal? ahOpen, decimal? ahClose,
        decimal? ratioHome, decimal? ratioAway, decimal? ratioDraw = null,
        string? league = null, decimal? homeOddsDelta = null)
    {
        _ = ahOpen; _ = ahClose; _ = ratioHome; _ = ratioAway; _ = ratioDraw; _ = league; _ = homeOddsDelta;
        var price = HitRateMath.Devig(homeOdds, drawOdds, awayOdds);
        if (price is null) return (0, 0, 0);
        if (!UsesLogistic) return (price.Value.Home, price.Value.Draw, price.Value.Away);
        var raw = PredictRaw(_weights, _biases, _means, _stds, new HitTrainingRow
        {
            HomeOdds = homeOdds!.Value,
            DrawOdds = drawOdds!.Value,
            AwayOdds = awayOdds!.Value
        }, price.Value);
        return ((decimal)raw.Home, (decimal)raw.Draw, (decimal)raw.Away);
    }

    /// <summary>使用完整赛前排名 + 亚盘/大小球水位特征进行预测。</summary>
    public (decimal Home, decimal Draw, decimal Away) PredictWithContext(HitTrainingRow row)
    {
        var price = HitRateMath.Devig(row.HomeOdds, row.DrawOdds, row.AwayOdds);
        if (price is null) return (0, 0, 0);
        if (!UsesLogistic) return (price.Value.Home, price.Value.Draw, price.Value.Away);
        var raw = PredictRaw(_weights, _biases, _means, _stds, row, price.Value);
        return ((decimal)raw.Home, (decimal)raw.Draw, (decimal)raw.Away);
    }

    private static HitProbabilityModel Inactive() =>
        new(false, 1, 1, 0, 0, new double[3, FeatureCount], new double[3], new double[FeatureCount], CreateOnes());

    private static double[] CreateOnes()
    {
        var arr = new double[FeatureCount];
        Array.Fill(arr, 1.0);
        return arr;
    }

    private static (double Home, double Draw, double Away) PredictRaw(
        double[,] weights, double[] biases, double[] means, double[] stds,
        HitTrainingRow row, (decimal Home, decimal Draw, decimal Away) price)
    {
        var rawF = Features(row);
        var x = new double[FeatureCount];
        for (var j = 0; j < FeatureCount; j++)
            x[j] = (rawF[j] - means[j]) / stds[j];
        var lp0 = Math.Log(Math.Max(1e-4, (double)price.Home));
        var lp1 = Math.Log(Math.Max(1e-4, (double)price.Draw));
        var lp2 = Math.Log(Math.Max(1e-4, (double)price.Away));
        return Softmax(
            lp0 + biases[0] + Dot(weights, 0, x),
            lp1 + biases[1] + Dot(weights, 1, x),
            lp2 + biases[2] + Dot(weights, 2, x));
    }

    private static double[] Features(HitTrainingRow r)
    {
        double ppg = 0, gd = 0, rk = 0, rankMissing = 1.0;
        if (r.HomePlayedPre is >= 3 && r.AwayPlayedPre is >= 3
            && r.HomePtsPre is int hp && r.AwayPtsPre is int ap)
        {
            ppg = Math.Clamp((double)hp / r.HomePlayedPre.Value - (double)ap / r.AwayPlayedPre.Value, -3.0, 3.0);
            gd = Math.Clamp((double)(r.HomeGdPre ?? 0) / r.HomePlayedPre.Value - (double)(r.AwayGdPre ?? 0) / r.AwayPlayedPre.Value, -3.0, 3.0);
            var tc = r.TeamCount is > 1 ? r.TeamCount.Value : 20.0;
            rk = r.HomeRankPre is int hr && r.AwayRankPre is int ar
                ? Math.Clamp((ar - hr) / tc, -1.0, 1.0)
                : 0.0;
            rankMissing = 0.0;
        }
        var ahW = r.AhHomeWater is decimal hw && r.AhAwayWater is decimal aw
            ? Math.Clamp((double)(aw - hw), -1.0, 1.0)
            : 0.0;
        var ouW = r.OuOverWater is decimal ow && r.OuUnderWater is decimal uw
            ? Math.Clamp((double)(uw - ow), -1.0, 1.0)
            : 0.0;
        var ouL = r.OuLine is decimal tl
            ? Math.Clamp((double)tl - 2.5, -2.0, 2.0)
            : 0.0;
        return new[] { ppg, gd, rk, rankMissing, ahW, ouW, ouL };
    }

    private static double Dot(double[,] w, int c, double[] x)
    {
        double s = 0;
        for (var j = 0; j < FeatureCount; j++) s += w[c, j] * x[j];
        return s;
    }

    private static (double H, double D, double A) Softmax(double zh, double zd, double za)
    {
        var m = Math.Max(zh, Math.Max(zd, za));
        var eh = Math.Exp(zh - m);
        var ed = Math.Exp(zd - m);
        var ea = Math.Exp(za - m);
        var sum = eh + ed + ea;
        return (eh / sum, ed / sum, ea / sum);
    }

    private static char SideOf(HitTrainingRow row) =>
        string.IsNullOrEmpty(row.Result) ? '\0' : row.Result[0];
}
