namespace AiFootBall.Core.Models;

/// <summary>
/// 多盘口（EU + AH + OU）初盘/收盘聚合输入，供 <see cref="MultiMarketFusionModel"/> 做残差融合。
/// 全部数据来自 500.com 公开盘口聚合，零外部付费 API。
/// </summary>
public readonly record struct MultiMarketOddsInput(
    double EuOPh, double EuOPd, double EuOPa,
    double EuCPh, double EuCPd, double EuCPa,
    double EuStdPh, double EuStdPa,
    double EuRet, double EuKh, double EuKd, double EuKa,
    double AhOLine, double AhOHw, double AhOAw,
    double AhCLine, double AhCHw, double AhCAw,
    double AhStdLine, double AhStdHw,
    double OuOLine, double OuOOw, double OuOUw,
    double OuCLine, double OuCOw, double OuCUw,
    double OuStdLine, double OuStdOw);

public readonly record struct MultiMarketFusionPrediction(
    double Home, double Draw, double Away,
    double BaseHome, double BaseDraw, double BaseAway);

/// <summary>
/// EU+AH+OU 多盘口 Logistic 残差融合模型（冻结版本 <see cref="Version"/>）。
/// 在 EU 收盘去水对数概率基础上叠加 29 维多盘口残差微调（L2 正则化）。
///
/// 离线严格时间切分实证（15,897 场完整 E+A+O，65% 训练 / 15% 早停 / 20% 未见未来测试）：
///   · ALL（3,180 场未来测试）：LogLoss 0.96748 → 0.96535（-0.00213），命中率 53.27% → 53.74%（+0.47%）
///   · 2026-ONLY（2,188 场未来测试）：LogLoss 0.98119 → 0.97960（-0.00160），命中率 52.38% → 52.65%（+0.27%）
///
/// 当前仅用于**影子对照**（GET /api/shadow/fusion），不直接替换正式推荐输出。
/// </summary>
public static class MultiMarketFusionModel
{
    public const string Version = "mmf-v1-20261231";

    private static readonly double[] Mean =
    {
        0.421693865, 0.255358547, 0.322947588, 0.420610361, 0.254627123, 0.324762516,
        -0.00108350365, -0.000731424658, 0.00181492831, 0.0128816668, 0.0121780321,
        92.0336342, 0.000568613522, 0.922658828, -0.224920753, 0.00419515591, 0.00475796481,
        2.63849406, 0.899083626, 0.892037923, 0.00704570367, 0.00417058087, -0.0188754897,
        0.162492904, 0.143468905, 0.0994227115, 0.101009981, 0.629673859, 0.265981816
    };

    private static readonly double[] Std =
    {
        0.156857973, 0.0450008351, 0.147598026, 0.165670854, 0.0486451046, 0.155938958,
        0.0396362119, 0.0147801478, 0.0369368632, 0.00786771418, 0.00726538575,
        1.79470994, 0.0417445957, 0.023271473, 0.830464554, 0.209689633, 0.157625791,
        0.480196504, 0.0906992923, 0.0871822835, 0.169209155, 0.175148758, 0.171024754,
        0.0988278498, 0.105333198, 0.0721142731, 0.041700553, 0.586320344, 0.199001784
    };

    // W[k][0] = bias; W[k][1..29] = standardized feature weights
    private static readonly double[][] W =
    {
        new[]
        {
            0.00722538854, 0.00932777639, -0.00350229297, -0.00884517245, 0.0103372456, -0.00398363992,
            -0.00973968117, 0.00606971614, -0.00238102156, -0.00521307472, -0.00134949077, -0.00235650026,
            0.00463676554, -0.0133941909, 0.00467966819, -0.0104156914, -0.00845640039, -0.00895010841,
            -0.000776060879, -0.00872599577, 0.00885080081, -0.00949103601, 0.00294390478, -0.00986700962,
            -0.00390563714, -0.00262506733, 0.00119384617, 0.00149337249, 0.00789179962, 0.00745438452
        },
        new[]
        {
            -6.8475012E-05, -0.00288215259, 0.0127231545, -0.000816162432, -0.0030988555, 0.0113747835,
            -0.000256109801, -0.00176737043, -0.00137741996, 0.00241772017, 0.000922210444, 3.42655178E-05,
            -0.00803837057, 0.00993816089, -0.0106014703, 0.00115083513, 0.000995885202, 0.00422514818,
            -0.00994669111, 0.00978613567, -0.00890509508, 0.00959873354, 0.00668921363, 0.00734022635,
            0.0035359258, 0.00192983616, -0.0035346808, 4.89183067E-05, -0.00879912917, -0.00537903058
        },
        new[]
        {
            -0.00715691353, -0.0064456238, -0.00922086154, 0.00966133488, -0.00723839009, -0.00739114359,
            0.00999579097, -0.00430234571, 0.00375844152, 0.00279535456, 0.000427280326, 0.00232223474,
            0.00340160503, 0.00345602999, 0.00592180211, 0.00926485629, 0.00746051519, 0.00472496022,
            0.010722752, -0.00106013991, 5.42942768E-05, -0.000107697529, -0.00963311841, 0.00252678326,
            0.000369711337, 0.000695231168, 0.00234083463, -0.00154229079, 0.000907329554, -0.00207535393
        }
    };

    /// <summary>计算融合后的胜/平/负概率；输入缺盘或非法值时返回 null。</summary>
    public static MultiMarketFusionPrediction? Predict(in MultiMarketOddsInput x)
    {
        if (x.EuCPh <= 0 || x.EuCPd <= 0 || x.EuCPa <= 0 ||
            x.EuOPh <= 0 || x.EuOPd <= 0 || x.EuOPa <= 0 ||
            x.OuCLine <= 0.5 || x.OuCLine > 6.5 ||
            !double.IsFinite(x.EuCPh) || !double.IsFinite(x.EuCPd) || !double.IsFinite(x.EuCPa) ||
            !double.IsFinite(x.OuCLine) || !double.IsFinite(x.AhCLine))
            return null;

        Span<double> raw = stackalloc double[29];
        raw[0] = x.EuOPh;
        raw[1] = x.EuOPd;
        raw[2] = x.EuOPa;
        raw[3] = x.EuCPh;
        raw[4] = x.EuCPd;
        raw[5] = x.EuCPa;
        raw[6] = x.EuCPh - x.EuOPh;
        raw[7] = x.EuCPd - x.EuOPd;
        raw[8] = x.EuCPa - x.EuOPa;
        raw[9] = x.EuStdPh;
        raw[10] = x.EuStdPa;
        raw[11] = x.EuRet;
        raw[12] = x.EuKh - x.EuKa;
        raw[13] = x.EuKd;
        raw[14] = x.AhCLine;
        raw[15] = x.AhCLine - x.AhOLine;
        raw[16] = (x.AhCHw - x.AhCAw) - (x.AhOHw - x.AhOAw);
        raw[17] = x.OuCLine;
        raw[18] = x.OuCOw;
        raw[19] = x.OuCUw;
        raw[20] = x.OuCOw - x.OuCUw;
        raw[21] = x.OuCLine - x.OuOLine;
        raw[22] = (x.OuCOw - x.OuCUw) - (x.OuOOw - x.OuOUw);
        raw[23] = x.OuStdLine;
        raw[24] = x.OuStdOw;
        raw[25] = x.AhStdLine;
        raw[26] = x.AhStdHw;
        raw[27] = Math.Abs(x.AhCLine);
        raw[28] = Math.Abs(x.EuCPh - x.EuCPa);

        double[] baseP = { x.EuCPh, x.EuCPd, x.EuCPa };
        double baseSum = baseP[0] + baseP[1] + baseP[2];
        baseP[0] /= baseSum;
        baseP[1] /= baseSum;
        baseP[2] /= baseSum;

        Span<double> logits = stackalloc double[3];
        for (int k = 0; k < 3; k++)
        {
            double s = Math.Log(Math.Clamp(baseP[k], 1e-6, 1.0 - 1e-6)) + W[k][0];
            for (int j = 0; j < 29; j++)
            {
                double v = double.IsFinite(raw[j]) ? raw[j] : Mean[j];
                double z = Math.Clamp((v - Mean[j]) / Std[j], -5.0, 5.0);
                s += W[k][j + 1] * z;
            }
            logits[k] = s;
        }

        double mx = Math.Max(logits[0], Math.Max(logits[1], logits[2]));
        double e0 = Math.Exp(logits[0] - mx);
        double e1 = Math.Exp(logits[1] - mx);
        double e2 = Math.Exp(logits[2] - mx);
        double sum = e0 + e1 + e2;
        if (!double.IsFinite(sum) || sum <= 0) return null;
        return new MultiMarketFusionPrediction(e0 / sum, e1 / sum, e2 / sum, baseP[0], baseP[1], baseP[2]);
    }
}
