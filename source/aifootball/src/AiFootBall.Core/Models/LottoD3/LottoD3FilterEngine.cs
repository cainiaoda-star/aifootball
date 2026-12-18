namespace AiFootBall.Core.Models.LottoD3;

public sealed class LottoD3FilterProfileDto
{
    public int ProfileId { get; set; }
    public string Name { get; set; } = "";
    public string? KillDigitsCsv { get; set; }
    public string? SumTailAllowCsv { get; set; }
    public byte? SumMin { get; set; }
    public byte? SumMax { get; set; }
    public byte? SpanMin { get; set; }
    public byte? SpanMax { get; set; }
    public string? OddCountAllow { get; set; }
    public string? BigCountAllow { get; set; }
    public string? RoadPattern { get; set; }
}

/// <summary>候选号码过滤器（合值/跨度/奇偶/大小/012/杀号）。</summary>
public static class LottoD3FilterEngine
{
    public sealed record Result(bool Passed, string? FailReason, string MetricsJson);

    public static Result Evaluate(int h, int t, int u, LottoD3FilterProfileDto? profile)
    {
        var digits = new[] { h, t, u };
        var sum = digits.Sum();
        var span = digits.Max() - digits.Min();
        var odd = digits.Count(x => x % 2 == 1);
        var big = digits.Count(x => x >= 5);
        var r0 = digits.Count(x => x % 3 == 0);
        var r1 = digits.Count(x => x % 3 == 1);
        var r2 = digits.Count(x => x % 3 == 2);
        var metrics = $"{{\"sum\":{sum},\"span\":{span},\"odd\":{odd},\"big\":{big},\"r0\":{r0},\"r1\":{r1},\"r2\":{r2}}}";

        if (profile is null)
            return LottoD3CandidateFilter.Passes(h, t, u)
                ? new Result(true, null, metrics)
                : new Result(false, "SUM_SPAN_DEFAULT", metrics);

        if (!string.IsNullOrWhiteSpace(profile.KillDigitsCsv))
        {
            var kills = ParseCsv(profile.KillDigitsCsv);
            if (digits.Any(d => kills.Contains(d)))
                return new Result(false, "KILL_DIGIT", metrics);
        }

        if (profile.SumMin is not null && sum < profile.SumMin) return new Result(false, "SUM", metrics);
        if (profile.SumMax is not null && sum > profile.SumMax) return new Result(false, "SUM", metrics);
        if (profile.SpanMin is not null && span < profile.SpanMin) return new Result(false, "SPAN", metrics);
        if (profile.SpanMax is not null && span > profile.SpanMax) return new Result(false, "SPAN", metrics);

        if (!string.IsNullOrWhiteSpace(profile.SumTailAllowCsv))
        {
            var allow = ParseCsv(profile.SumTailAllowCsv).Select(x => x % 10).ToHashSet();
            if (!allow.Contains(sum % 10)) return new Result(false, "SUM_TAIL", metrics);
        }

        if (!string.IsNullOrWhiteSpace(profile.OddCountAllow))
        {
            var allow = ParseCsv(profile.OddCountAllow).ToHashSet();
            if (!allow.Contains(odd)) return new Result(false, "ODD", metrics);
        }

        if (!string.IsNullOrWhiteSpace(profile.BigCountAllow))
        {
            var allow = ParseCsv(profile.BigCountAllow).ToHashSet();
            if (!allow.Contains(big)) return new Result(false, "BIG", metrics);
        }

        if (!string.IsNullOrWhiteSpace(profile.RoadPattern))
        {
            var parts = profile.RoadPattern.Split(':', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3
                && int.TryParse(parts[0], out var e0) && int.TryParse(parts[1], out var e1) && int.TryParse(parts[2], out var e2))
            {
                if (r0 != e0 || r1 != e1 || r2 != e2) return new Result(false, "ROAD", metrics);
            }
        }

        return new Result(true, null, metrics);
    }

    private static HashSet<int> ParseCsv(string csv) =>
        csv.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.Parse(s.Trim()))
            .ToHashSet();
}