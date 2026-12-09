using System.Globalization;
using System.Text.Json;
using AiFootBall.Core.Models.Candidate;

namespace AiFootBall.Core.Models;

/// <summary>
/// 对照保存回执和读榜 JSON。概率保存侧是 0-1，读榜 ModelProbability 是百分数。
/// 让球 k 只认 officialK，它来自 DivergenceNote。Handicap 列应为空。没有现价时 currentOdds 必须为空。
/// </summary>
public static class JingcaiPicksReadCheck
{
    public static (bool Ok, string Detail) Compare(string seed, string picksJson, string salesDate)
    {
        var lines = Lines(seed);
        string Need(string key) => lines.TryGetValue(key, out var value) ? value : "";
        using var doc = JsonDocument.Parse(picksJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return (false, "picks-not-array");
        var rows = doc.RootElement.EnumerateArray().ToList();
        foreach (var play in new[] { "SPF", "NSPF", "BF", "JQ" })
        {
            var row = rows.FirstOrDefault(item => Text(item, "playType") == play);
            if (row.ValueKind == JsonValueKind.Undefined)
                return (false, "missing-play:" + play);
            if (Text(row, "optionCode") != Need(play.ToLowerInvariant()))
                return (false, play + "-option");
            if (Text(row, "matchId") != Need("matchId"))
                return (false, play + "-matchId");
            if (Text(row, "runId") != Need("runId"))
                return (false, play + "-runId");
            if (!Text(row, "pickDate").StartsWith(salesDate, StringComparison.Ordinal))
                return (false, play + "-date");
            if (Text(row, "modelVersion").Length == 0)
                return (false, play + "-model");
            if (!Close(Number(row, "odds"), Need(play.ToLowerInvariant() + "Odds")))
                return (false, play + "-odds");
            if (!Close(Number(row, "modelProbability") / 100m, Need(play.ToLowerInvariant() + "P")))
                return (false, play + "-probability");
            if (!Close(Number(row, "ev"), Need(play.ToLowerInvariant() + "Ev")))
                return (false, play + "-ev");
            if (row.TryGetProperty("currentOdds", out var current) && current.ValueKind is not JsonValueKind.Null)
                return (false, play + "-fabricated-odds-history");
            if (play == "NSPF")
            {
                if (!Text(row, "divergenceNote").Contains("k=" + Need("handicap"), StringComparison.Ordinal))
                    return (false, "nspf-note");
                if (!Close(Number(row, "officialK"), Need("handicap")))
                    return (false, "nspf-officialK");
                if (row.TryGetProperty("handicap", out var column) && column.ValueKind is not JsonValueKind.Null)
                    return (false, "nspf-handicap-column");
            }
        }
        return (true, "read-fields-ok");
    }

    /// <summary>
    /// 用已保存的选项和本票 officialK 计算期望，再对照读回的 hit。
    /// 让球以外的玩法不得带 officialK，Handicap 列不得被写成比赛盘口。
    /// </summary>
    public static (bool Ok, string Detail) CompareSettled(string picksJson, int home, int away)
    {
        using var doc = JsonDocument.Parse(picksJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return (false, "picks-not-array actual=" + doc.RootElement.ValueKind + " expected=array reason=shape");
        var rows = doc.RootElement.EnumerateArray().ToList();
        var lines = new List<string>();
        var failed = false;
        foreach (var play in new[] { "SPF", "NSPF", "BF", "JQ" })
        {
            var row = rows.FirstOrDefault(item => Text(item, "playType") == play);
            if (row.ValueKind == JsonValueKind.Undefined)
            {
                lines.Add(play + " actual=missing expected=row reason=missing-play");
                failed = true;
                continue;
            }
            var option = Text(row, "optionCode");
            decimal? k = null;
            if (play == "NSPF")
            {
                if (!row.TryGetProperty("officialK", out var official) || official.ValueKind != JsonValueKind.Number)
                {
                    lines.Add(play + " option=" + option + " actual=no-officialK expected=k-from-note reason=k-source");
                    failed = true;
                    continue;
                }
                k = official.GetDecimal();
            }
            else if (row.TryGetProperty("officialK", out var copied) && copied.ValueKind == JsonValueKind.Number)
            {
                lines.Add(play + " option=" + option + " actual=" + copied.GetRawText() + " expected=absent reason=k-copied");
                failed = true;
            }
            if (row.TryGetProperty("handicap", out var column) && column.ValueKind is not JsonValueKind.Null)
            {
                lines.Add(play + " option=" + option + " actual=" + column.GetRawText() + " expected=null reason=handicap-column-written");
                failed = true;
            }
            var expected = JingcaiOfficialChain.Score(play, option, home, away, k);
            var actual = HitText(row);
            var reason = actual == expected ? "ok" : "settle-mismatch";
            if (reason != "ok") failed = true;
            lines.Add(play + " option=" + option + " k=" + (k?.ToString(CultureInfo.InvariantCulture) ?? "absent")
                + " actual=" + actual + " expected=" + expected + " reason=" + reason);
        }
        return (!failed, string.Join("\n", lines));
    }

    static string HitText(JsonElement row)
    {
        if (!row.TryGetProperty("hit", out var value)) return "unset";
        return value.ValueKind switch
        {
            JsonValueKind.True => "hit",
            JsonValueKind.False => "miss",
            _ => "unset"
        };
    }

    static Dictionary<string, string> Lines(string text)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var cut = line.IndexOf('=');
            if (cut > 0) map[line[..cut]] = line[(cut + 1)..];
        }
        return map;
    }

    static string Text(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value)) return "";
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.Number => value.GetRawText(),
            _ => ""
        };
    }

    static decimal Number(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number) return decimal.MinValue;
        return value.GetDecimal();
    }

    static bool Close(decimal actual, string expected)
        => decimal.TryParse(expected, NumberStyles.Number, CultureInfo.InvariantCulture, out var wanted)
           && Math.Abs(actual - wanted) <= 0.001m;
}
