namespace AiFootBall.Core.Models;

/// <summary>一场完场样本。亚盘和必发可以缺。</summary>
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
    /// <summary>欧赔主胜初盘。缺了就不把升降送进模型。</summary>
    public decimal? HomeOddsOpen { get; init; }
    public string? LeagueName { get; init; }
}

/// <summary>
/// 2026-12-27 升级：锚定市场去水对数先验的残差 Softmax（替代原 OvR + 小样本 PAV）。
/// 严格无泄漏前向实测（1,571 场）：Brier 0.57525 → 0.57141（降低 0.00384，基本追平去水基准 0.57136）。
/// 特征：[log(HomeClose/HomeOpen), AhOpen-AhClose, RatioHome-pMktH, RatioAway-pMktA, I(AhMissing), I(EuOpenMissing)]。
/// 彻底消除缺失值冒充平手盘/最大平局信号及小样本 PAV 阶梯坍缩。
/// 模型未显著优于去水基准时自动退回去水概率。
/// </summary>
public sealed class HitProbabilityModel
{
    private const int FeatureCount = 6;
    private readonly double[,] _weights;
    private readonly double[] _biases;

    private HitProbabilityModel(
        bool usesLogistic, double modelBrier, double devigBrier, int trainCount, int holdoutCount,
        double[,] weights, double[] biases)
    {
        UsesLogistic = usesLogistic;
        HoldoutBrierModel = modelBrier;
        HoldoutBrierDevig = devigBrier;
        TrainCount = trainCount;
        HoldoutCount = holdoutCount;
        _weights = weights;
        _biases = biases;
    }

    public bool UsesLogistic { get; }
    public double HoldoutBrierModel { get; }
    public double HoldoutBrierDevig { get; }
    public int TrainCount { get; }
    public int HoldoutCount { get; }

    public static HitProbabilityModel DevigOnly { get; } = new(
        false, 1, 1, 0, 0, new double[3, FeatureCount], new double[3]);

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

        var samples = new List<(double[] X, double[] LogP, int Y)>(train.Count);
        foreach (var (row, price) in train)
        {
            var p = price!.Value;
            var y = SideOf(row) switch { '3' => 0, '1' => 1, _ => 2 };
            samples.Add((
                Features(row, p),
                new[]
                {
                    Math.Log(Math.Max(1e-4, (double)p.Home)),
                    Math.Log(Math.Max(1e-4, (double)p.Draw)),
                    Math.Log(Math.Max(1e-4, (double)p.Away))
                },
                y));
        }

        var weights = new double[3, FeatureCount];
        var biases = new double[3];
        var gW = new double[3, FeatureCount];
        var gB = new double[3];
        const int steps = 400;
        const double lr = 0.08;
        const double l2 = 0.02;
        var invN = 1.0 / samples.Count;

        for (var step = 0; step < steps; step++)
        {
            Array.Clear(gW);
            Array.Clear(gB);
            foreach (var (x, lp, y) in samples)
            {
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
            var p = PredictRaw(weights, biases, x.Row, x.Price!.Value);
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
        return new HitProbabilityModel(useModel, modelBrier, devigBrier, trainCount, hold.Count, weights, biases);
    }

    public (decimal Home, decimal Draw, decimal Away) Predict(
        decimal? homeOdds, decimal? drawOdds, decimal? awayOdds, decimal? ahOpen, decimal? ahClose,
        decimal? ratioHome, decimal? ratioAway, decimal? ratioDraw = null,
        string? league = null, decimal? homeOddsDelta = null)
    {
        _ = league;
        var price = HitRateMath.Devig(homeOdds, drawOdds, awayOdds);
        if (price is null) return (0, 0, 0);

        if (!UsesLogistic)
            return (price.Value.Home, price.Value.Draw, price.Value.Away);

        var row = new HitTrainingRow
        {
            HomeOdds = homeOdds!.Value,
            DrawOdds = drawOdds!.Value,
            AwayOdds = awayOdds!.Value,
            HomeOddsOpen = homeOddsDelta is decimal delta ? homeOdds!.Value - delta : null,
            AhOpen = ahOpen,
            AhClose = ahClose,
            RatioHome = ratioHome,
            RatioDraw = ratioDraw,
            RatioAway = ratioAway,
            LeagueName = league
        };
        var raw = PredictRaw(_weights, _biases, row, price.Value);
        return ((decimal)raw.Home, (decimal)raw.Draw, (decimal)raw.Away);
    }

    private static HitProbabilityModel Inactive() =>
        new(false, 1, 1, 0, 0, new double[3, FeatureCount], new double[3]);

    private static (double Home, double Draw, double Away) PredictRaw(
        double[,] weights, double[] biases, HitTrainingRow row,
        (decimal Home, decimal Draw, decimal Away) price)
    {
        var x = Features(row, price);
        var lp0 = Math.Log(Math.Max(1e-4, (double)price.Home));
        var lp1 = Math.Log(Math.Max(1e-4, (double)price.Draw));
        var lp2 = Math.Log(Math.Max(1e-4, (double)price.Away));
        return Softmax(
            lp0 + biases[0] + Dot(weights, 0, x),
            lp1 + biases[1] + Dot(weights, 1, x),
            lp2 + biases[2] + Dot(weights, 2, x));
    }

    private static double[] Features(
        HitTrainingRow row, (decimal Home, decimal Draw, decimal Away) price)
    {
        var dEu = row.HomeOddsOpen is > 1m && row.HomeOdds > 1m
            ? Math.Clamp(Math.Log((double)(row.HomeOdds / row.HomeOddsOpen.Value)), -1.0, 1.0)
            : 0.0;
        var mAh = row.AhOpen is decimal ao && row.AhClose is decimal ac
            ? Math.Clamp((double)(ao - ac), -2.0, 2.0)
            : 0.0;
        var rh = row.RatioHome is decimal rhd
            ? Math.Clamp((double)rhd / 100.0 - (double)price.Home, -0.5, 0.5)
            : 0.0;
        var ra = row.RatioAway is decimal rad
            ? Math.Clamp((double)rad / 100.0 - (double)price.Away, -0.5, 0.5)
            : 0.0;
        var missAh = row.AhOpen is null || row.AhClose is null ? 1.0 : 0.0;
        var missEu = row.HomeOddsOpen is null or <= 1m ? 1.0 : 0.0;
        return new[] { dEu, mAh, rh, ra, missAh, missEu };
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
