using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AiFootBall.Core.Models;

namespace AiFootBall.Sources;

/// <summary>
/// 500.com 预计阵容 / 首发 / 替补 / 伤停解析器（免 Cookie）。
/// 页面：https://odds.500.com/fenxi/shuju-{MatchId}.shtml （GB18030，#shuju-lineup 模块）。
/// 仅采集结构化赛前阵容与伤停数据用于攒样本验证，不改动正式推荐权重。
/// </summary>
public sealed class FiveHundredLineupSource
{
    private const string UrlTemplate = "https://odds.500.com/fenxi/shuju-{0}.shtml";
    private const string DefaultUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private static readonly Regex FormationRx = new(
        @"阵型:\s*(?:&nbsp;|\u00a0|\s)*([0-9]+(?:-[0-9]+)+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex StarterRowRx = new(
        @"<tr[^>]*class\s*=\s*""[^""]*shuju-lineup-starters[^""]*""[^>]*>(.*?)</tr>",
        RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

    private static readonly Regex MissingRowRx = new(
        @"<tr[^>]*class\s*=\s*""[^""]*shuju-lineup-missing(?![^""]*title)[^""]*""[^>]*>(.*?)</tr>",
        RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

    private static readonly Regex TdRx = new(
        @"<td[^>]*>(.*?)</td>",
        RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

    private static readonly Regex PlayerBlockRx = new(
        @"<div[^>]*class\s*=\s*""[^""]*shuju-lineup-player[^""]*""([^>]*)>(.*?)</div>",
        RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

    private static readonly Regex PlayerIdRx = new(
        @"data-player-id\s*=\s*""(\d+)""",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ShirtNoRx = new(
        @"<span[^>]*class\s*=\s*""[^""]*td_sp3[^""]*""[^>]*>(.*?)</span>",
        RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

    private static readonly Regex NameRx = new(
        @"<span[^>]*class\s*=\s*""[^""]*shuju-lineup-name[^""]*""[^>]*>(.*?)</span>",
        RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

    private static readonly Regex PosRx = new(
        @"<span[^>]*class\s*=\s*""[^""]*shuju-lineup-position[^""]*""[^>]*>(.*?)</span>",
        RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

    private static readonly Regex ReasonRx = new(
        @"<span[^>]*class\s*=\s*""[^""]*shuju-lineup-(?:reason|status|injury|desc)[^""]*""[^>]*>(.*?)</span>",
        RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

    private static readonly Regex TagRx = new(@"<[^>]+>", RegexOptions.Compiled);

    private readonly HttpClient _http;

    public FiveHundredLineupSource(HttpClient http) => _http = http;

    public async Task<MatchLineupResult> FetchAsync(long matchId, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, string.Format(UrlTemplate, matchId));
            req.Headers.TryAddWithoutValidation("User-Agent", DefaultUserAgent);
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
                return new MatchLineupResult { MatchId = matchId, Error = $"HTTP {(int)resp.StatusCode}" };

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
            var html = Encoding.GetEncoding("GB18030").GetString(bytes);
            return Parse(matchId, html);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new MatchLineupResult { MatchId = matchId, Error = ex.Message };
        }
    }

    public static MatchLineupResult Parse(long matchId, string html)
    {
        var result = new MatchLineupResult { MatchId = matchId };
        if (string.IsNullOrEmpty(html)) return result;

        var startIdx = html.IndexOf("id=\"shuju-lineup\"", StringComparison.OrdinalIgnoreCase);
        if (startIdx < 0)
            startIdx = html.IndexOf("<!--预计阵容-->", StringComparison.Ordinal);
        if (startIdx < 0) return result;

        var teamAIdx = html.IndexOf("class=\"team_a\"", startIdx, StringComparison.OrdinalIgnoreCase);
        var teamBIdx = html.IndexOf("class=\"team_b\"", startIdx, StringComparison.OrdinalIgnoreCase);
        if (teamAIdx < 0) return result;

        var homeEnd = teamBIdx > teamAIdx ? teamBIdx : Math.Min(html.Length, teamAIdx + 20000);
        var homeSlice = html.Substring(teamAIdx, homeEnd - teamAIdx);
        result.HomeFormation = ParseFormation(homeSlice);
        ParseTeamBlock(matchId, 'H', result.HomeFormation, homeSlice, result.Players);

        if (teamBIdx > teamAIdx)
        {
            var nextComment = html.IndexOf("<!--", teamBIdx + 12, StringComparison.Ordinal);
            var awayEnd = nextComment > teamBIdx && nextComment - teamBIdx < 30000
                ? nextComment
                : Math.Min(html.Length, teamBIdx + 20000);
            var awaySlice = html.Substring(teamBIdx, awayEnd - teamBIdx);
            result.AwayFormation = ParseFormation(awaySlice);
            ParseTeamBlock(matchId, 'A', result.AwayFormation, awaySlice, result.Players);
        }

        result.Found = result.Players.Count > 0;
        return result;
    }

    private static string? ParseFormation(string slice)
    {
        var m = FormationRx.Match(slice);
        return m.Success ? m.Groups[1].Value.Trim() : null;
    }

    private static void ParseTeamBlock(
        long matchId, char side, string? formation, string slice, List<MatchLineupPlayer> target)
    {
        foreach (Match row in StarterRowRx.Matches(slice))
        {
            var tds = TdRx.Matches(row.Groups[1].Value);
            if (tds.Count >= 1)
                AddPlayerFromCell(matchId, side, "starter", formation, tds[0].Groups[1].Value, target);
            if (tds.Count >= 2)
                AddPlayerFromCell(matchId, side, "sub", formation, tds[1].Groups[1].Value, target);
        }

        foreach (Match row in MissingRowRx.Matches(slice))
        {
            var rowHtml = row.Value;
            if (rowHtml.Contains("shuju-lineup-missing-empty", StringComparison.OrdinalIgnoreCase))
                continue;

            var tds = TdRx.Matches(row.Groups[1].Value);
            foreach (Match td in tds)
            {
                var cell = td.Groups[1].Value;
                var decodedCell = CleanText(cell);
                if (string.IsNullOrEmpty(decodedCell) || decodedCell.Contains("暂无伤停", StringComparison.Ordinal))
                    continue;

                var players = PlayerBlockRx.Matches(cell);
                if (players.Count > 0)
                {
                    AddPlayerFromCell(matchId, side, "missing", formation, cell, target);
                }
                else
                {
                    // 兜底：无标准球员卡片但有非空文本（如纯文字伤停）
                    target.Add(new MatchLineupPlayer
                    {
                        MatchId = matchId,
                        Side = side,
                        Role = "missing",
                        PlayerName = Truncate(decodedCell, 80),
                        Reason = Truncate(decodedCell, 120),
                        Formation = formation
                    });
                }
            }
        }
    }

    private static void AddPlayerFromCell(
        long matchId, char side, string role, string? formation, string cellHtml, List<MatchLineupPlayer> target)
    {
        foreach (Match pm in PlayerBlockRx.Matches(cellHtml))
        {
            var attrs = pm.Groups[1].Value;
            var body = pm.Groups[2].Value;
            var name = MatchClean(NameRx, body);
            if (string.IsNullOrEmpty(name)) continue;

            int? playerId = null;
            var idm = PlayerIdRx.Match(attrs);
            if (idm.Success && int.TryParse(idm.Groups[1].Value, out var pid)) playerId = pid;

            var shirtNo = MatchClean(ShirtNoRx, body);
            var position = MatchClean(PosRx, body);
            string? reason = null;
            if (role == "missing")
            {
                reason = MatchClean(ReasonRx, body);
                if (string.IsNullOrEmpty(reason))
                {
                    var fullText = CleanText(cellHtml);
                    if (!string.IsNullOrEmpty(fullText) && fullText != name)
                        reason = Truncate(fullText, 120);
                }
            }

            target.Add(new MatchLineupPlayer
            {
                MatchId = matchId,
                Side = side,
                Role = role,
                PlayerId = playerId,
                PlayerName = Truncate(name, 80),
                ShirtNo = string.IsNullOrEmpty(shirtNo) ? null : Truncate(shirtNo, 16),
                Position = string.IsNullOrEmpty(position) ? null : Truncate(position, 32),
                Reason = string.IsNullOrEmpty(reason) ? null : Truncate(reason, 120),
                Formation = formation
            });
        }
    }

    private static string MatchClean(Regex rx, string input)
    {
        var m = rx.Match(input);
        return m.Success ? CleanText(m.Groups[1].Value) : "";
    }

    private static string CleanText(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        var stripped = TagRx.Replace(html, " ");
        var decoded = WebUtility.HtmlDecode(stripped).Replace('\u00a0', ' ');
        return Regex.Replace(decoded, @"\s+", " ").Trim();
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
