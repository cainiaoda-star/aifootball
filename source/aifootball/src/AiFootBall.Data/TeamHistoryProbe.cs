using System.Text;
using System.Text.RegularExpressions;
using AiFootBall.Core.Models;

namespace AiFootBall.Data;

/// <summary>
/// 近 18 个月队名的预过滤。真正的计数仍是核心名相等并且 <see cref="TeamNames.SameIdentity"/>。
///
/// 2026-11-19：只拿 <see cref="TeamNames.CoreKey"/> 做一条连续 LIKE 会漏掉「ASCII 夹在汉字中间」的写法。
/// <c>布拉干蒂诺RB青年队</c> 去掉末尾「队」和 RB 之后变成 <c>布拉干蒂诺青年</c>，
/// 库里的原名并不包含这六个字连在一起的子串，于是精确 SQL 有 2 场、这个查询返回 0。
/// 别名表是整名精确匹配，没有把「布拉干蒂诺RB」当成前缀替换进青年队。
/// 这里再补一条「汉字段按原顺序、ASCII 当作缺口」的 LIKE。多捞上来的行由核心名和身份闸丢掉。
/// </summary>
public static class TeamHistoryProbe
{
    public static IReadOnlyList<string> LikePatterns(string name)
    {
        var list = new List<string>();
        var core = TeamNames.CoreKey(name);
        if (core.Length >= 2)
            Add(list, TeamNames.ContainsPattern(core));
        var gap = GapPattern(name);
        if (gap is not null)
            Add(list, gap);
        return list;
    }

    public static int Count(string query, IEnumerable<(string Name, int N)> rows)
    {
        var core = TeamNames.CoreKey(query);
        if (core.Length < 2) return 0;
        var patterns = LikePatterns(query);
        var sum = 0;
        foreach (var row in rows)
        {
            if (!patterns.Any(p => Matches(row.Name, p))) continue;
            if (!string.Equals(TeamNames.CoreKey(row.Name), core, StringComparison.Ordinal)) continue;
            if (!TeamNames.SameIdentity(query, row.Name)) continue;
            sum += row.N;
        }
        return sum;
    }

    public static string OrLike(string column, int count)
    {
        if (column is not ("HomeTeamName" or "AwayTeamName"))
            throw new ArgumentOutOfRangeException(nameof(column));
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
        var parts = new string[count];
        for (var i = 0; i < count; i++)
            parts[i] = column + " LIKE @pat" + i;
        return string.Join(" OR ", parts);
    }

    public static bool Matches(string text, string pattern)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(pattern)) return false;
        return LikeRegex(pattern).IsMatch(text);
    }

    private static void Add(List<string> list, string pattern)
    {
        if (!list.Contains(pattern, StringComparer.Ordinal))
            list.Add(pattern);
    }

    private static string? GapPattern(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var pieces = new List<string>();
        var current = new StringBuilder();
        void Flush()
        {
            if (current.Length == 0) return;
            pieces.Add(Escape(current.ToString()));
            current.Clear();
        }

        foreach (var ch in name.Trim())
        {
            if (IsGap(ch)) Flush();
            else current.Append(ch);
        }
        Flush();
        if (pieces.Count == 0) return null;
        return "%" + string.Join("%", pieces) + "%";
    }

    private static bool IsGap(char ch)
        => ch is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9')
           or ' ' or '　' or '\t' or '·' or '・' or '.' or '-' or '_';

    private static string Escape(string key)
        => key.Replace("[", "[[]", StringComparison.Ordinal)
            .Replace("%", "[%]", StringComparison.Ordinal)
            .Replace("_", "[_]", StringComparison.Ordinal);

    private static Regex LikeRegex(string pattern)
    {
        var sb = new StringBuilder("^");
        for (var i = 0; i < pattern.Length; i++)
        {
            var ch = pattern[i];
            if (ch == '%') { sb.Append(".*"); continue; }
            if (ch == '_') { sb.Append('.'); continue; }
            if (ch == '[' && i + 2 < pattern.Length && pattern[i + 2] == ']')
            {
                sb.Append(Regex.Escape(pattern[i + 1].ToString()));
                i += 2;
                continue;
            }
            sb.Append(Regex.Escape(ch.ToString()));
        }
        sb.Append('$');
        return new Regex(sb.ToString(), RegexOptions.CultureInvariant | RegexOptions.Singleline);
    }
}
