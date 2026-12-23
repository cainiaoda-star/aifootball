using AiFootBall.Core.Models.Candidate;

namespace AiFootBall.Core.Models;

/// <summary>
/// 正式票的落库面和结算。赔率、概率、期望按 FbMilkPick 的小数位比较。
/// 让球 k 只从本票备注的 k= 读取。比赛盘口不写回任何玩法。
/// </summary>
public static class OfficialTicketFace
{
    public static (decimal? Handicap, string Source, string Evidence) ParseNote(string? note)
    {
        decimal? handicap = null;
        var source = "absent";
        var evidence = "";
        foreach (var part in (note ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var cut = part.IndexOf('=');
            if (cut <= 0) continue;
            var key = part[..cut];
            var value = part[(cut + 1)..];
            if (key == "k" && value != "absent" && decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var k))
                handicap = k;
            else if (key == "k-source") source = value;
            else if (key == "evidence") evidence = value;
        }
        return (handicap, source, evidence);
    }

    /// <summary>
    /// 定价背离打标：NSPF 已写入 k= 时保留原备注，让球数仍只从该注读出；其余玩法沿用背离文案。
    /// 背离标签由调用方写入 <c>DivergenceTag</c>，不挤占 k=。
    /// </summary>
    public static string MergePriceDivergenceNote(string playType, string? existingNote, string divergenceNote)
    {
        if (string.Equals(playType, JcPlayTypes.Nspf, StringComparison.OrdinalIgnoreCase)
            && (existingNote ?? "").Contains("k=", StringComparison.Ordinal))
            return existingNote!;
        return divergenceNote;
    }

    /// <summary>paper-freeze：让球胜平负的冻结盘口只认出注备注里的 k=。</summary>
    public static decimal? NspfHandicapFromNote(string? divergenceNote) => ParseNote(divergenceNote).Handicap;

    /// <summary>
    /// 同一身份下，按库里实际保存的精度比较。概率列是百分数两位小数，期望三位，赔率两位。
    /// </summary>
    public static bool SameStored(JingcaiSavedRow left, JingcaiSavedRow right)
        => left.Play == right.Play
           && left.Option == right.Option
           && decimal.Round(left.Odds, 2, MidpointRounding.AwayFromZero) == decimal.Round(right.Odds, 2, MidpointRounding.AwayFromZero)
           && SamePercent(left.Probability, right.Probability)
           && SameMoney(left.ModelEv, right.ModelEv, 3)
           && SameK(left.Handicap, right.Handicap)
           && string.Equals(left.HandicapSource ?? "", right.HandicapSource ?? "", StringComparison.Ordinal);

    public static decimal Percent(double probability)
        => decimal.Round((decimal)probability * 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// 库里的百分数是 decimal(6,2)，读回 double 再乘 100 会差一个二进制尾巴。
    /// 差在 0.01 以内且原始概率差不到万分之一，仍是同一存储值。0.01 对 0.80 这种改内容过不了。
    /// </summary>
    public static bool SamePercent(double left, double right)
    {
        var a = Percent(left);
        var b = Percent(right);
        if (a == b) return true;
        return Math.Abs(a - b) <= 0.01m
               && Math.Abs((decimal)left - (decimal)right) < 0.0001m;
    }

    public static bool SameMoney(decimal left, decimal right, int scale)
    {
        var a = decimal.Round(left, scale, MidpointRounding.AwayFromZero);
        var b = decimal.Round(right, scale, MidpointRounding.AwayFromZero);
        return a == b || Math.Abs(left - right) <= 0.5m * (decimal)Math.Pow(10, -scale);
    }

    public static bool SameK(decimal? left, decimal? right)
        => left is null ? right is null : right is decimal other && left.Value == other;

    /// <summary>
    /// 结算这一张正式票。让球没有本票 k 时返回 null，调用方不得记成未中。
    /// 非让球玩法不使用 k。返回值里的 HandicapColumn 始终是 null：不把 k 写回列，更不写比赛盘口。
    /// </summary>
    public static (bool? Hit, decimal? HandicapColumn) Settle(string play, string option, string? note, int home, int away, int? halfHome, int? halfAway)
    {
        if (play == JcPlayTypes.Nspf)
        {
            var k = ParseNote(note).Handicap;
            if (k is null) return (null, null);
            return (JingcaiOfficialChain.Score(play, option, home, away, k) == "hit", null);
        }
        if (play == JcPlayTypes.Bq)
        {
            if (halfHome is null || halfAway is null) return (null, null);
            return (MilkPickMath.IsHit(play, option, home, away, halfHome, halfAway, null), null);
        }
        var text = JingcaiOfficialChain.Score(play, option, home, away, null);
        if (text != "hit" && text != "miss") return (null, null);
        return (text == "hit", null);
    }
}
