using System.Globalization;
using System.Text.RegularExpressions;
using AiFootBall.Core.Models;
using HtmlAgilityPack;

namespace AiFootBall.Sources;

/// <summary>
/// 500.com 官方受注场次采集：竞彩(jczq)、北单(bjdc)、胜负彩(sfc)。
/// 三个板块页面均为 GBK 服务端渲染，无需登录即可读取受注场次、让球、赔率。
/// 解析基于 HTML data-* 属性（竞彩/北单）与行结构（胜负彩）。
/// </summary>
public sealed class BettingCardSource
{
    private static readonly Regex FidRegex = new(@"shuju-(\d+)\.shtml", RegexOptions.Compiled);
    private static readonly Regex NumRegex = new(@"-?\d+(?:\.\d+)?", RegexOptions.Compiled);
    private static readonly Regex ExpectRegex = new(@"expect=(\d+)", RegexOptions.Compiled);

    private readonly HttpClient _http;

    public BettingCardSource(HttpClient http) => _http = http;

    public async Task<List<BettingCardRecord>> FetchJcAsync(CancellationToken ct = default)
        => (await FetchJcDetailedAsync(ct)).Records.ToList();

    public async Task<List<BettingCardRecord>> FetchBdAsync(CancellationToken ct = default)
        => (await FetchBdDetailedAsync(ct)).Records.ToList();

    public async Task<List<BettingCardRecord>> FetchSfcAsync(CancellationToken ct = default)
        => (await FetchSfcDetailedAsync(ct)).Records.ToList();

    /// <summary>竞彩受注三态。容器依据 <see cref="ParseJc"/> 的 XPath 反推；无法确认 → FetchFailed，不猜 NoSale。</summary>
    public async Task<BoardFetchResult> FetchJcDetailedAsync(CancellationToken ct = default)
    {
        var (html, reason) = await GetGbkDetailedAsync(
            "https://trade.500.com/jczq/", "https://trade.500.com/", ct);
        return ClassifyJc(html, reason);
    }

    public async Task<BoardFetchResult> FetchBdDetailedAsync(CancellationToken ct = default)
    {
        var (html, reason) = await GetGbkDetailedAsync(
            "https://trade.500.com/bjdc/", "https://trade.500.com/", ct);
        return ClassifyBd(html, reason);
    }

    public async Task<BoardFetchResult> FetchSfcDetailedAsync(CancellationToken ct = default)
    {
        var (html, reason) = await GetGbkDetailedAsync(
            "https://trade.500.com/sfc/", "https://trade.500.com/", ct);
        return ClassifySfc(html, reason);
    }

    /// <summary>本地 HTML 样本可测：竞彩容器 = 解析行 XPath 或同页投注壳（td-betbtn / betbtn-row）。</summary>
    public static bool HasJcContainer(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return false;
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        if (doc.DocumentNode.SelectSingleNode("//tr[@data-matchnum]") is not null) return true;
        // 空在售日：行不在，但投注表壳仍在（与 JcCardParseTests 样本同一套 class）
        return doc.DocumentNode.SelectSingleNode(
                   "//*[contains(@class,'td-betbtn') or contains(@class,'betbtn-row') or contains(@class,'bet-tb')]")
               is not null;
    }

    /// <summary>北单容器 = <c>tr[@fid]</c>（与 <see cref="ParseBd"/> 一致）或空表壳。</summary>
    public static bool HasBdContainer(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return false;
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        if (doc.DocumentNode.SelectSingleNode("//tr[@fid]") is not null) return true;
        return doc.DocumentNode.SelectSingleNode(
                   "//*[contains(@class,'bet-tb') or contains(@class,'td-betbtn') or contains(@id,'bjdc')]")
               is not null;
    }

    /// <summary>胜负彩容器 = <c>tr[@data-cid]</c>（与 ParseSfc 一致）或 expect 壳。</summary>
    public static bool HasSfcContainer(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return false;
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        if (doc.DocumentNode.SelectSingleNode("//tr[@data-cid]") is not null) return true;
        if (ExpectRegex.IsMatch(html)) return true;
        return doc.DocumentNode.SelectSingleNode(
                   "//*[contains(@class,'bet-tb') or contains(@class,'td-no')]")
               is not null;
    }

    public static BoardFetchResult ClassifyJc(string? html, string reason = "")
    {
        if (string.IsNullOrWhiteSpace(html))
            return BoardFetchResult.Failed(string.IsNullOrWhiteSpace(reason) ? "empty-html" : reason);
        var container = HasJcContainer(html);
        var rows = ParseJc(html);
        if (rows.Count > 0) return BoardFetchResult.Ok(rows, $"jc={rows.Count}");
        if (container) return BoardFetchResult.NoSale("jc-container-empty");
        return BoardFetchResult.Failed(string.IsNullOrWhiteSpace(reason) ? "no-jc-container" : reason);
    }

    public static BoardFetchResult ClassifyBd(string? html, string reason = "")
    {
        if (string.IsNullOrWhiteSpace(html))
            return BoardFetchResult.Failed(string.IsNullOrWhiteSpace(reason) ? "empty-html" : reason);
        var container = HasBdContainer(html);
        var rows = ParseBd(html);
        if (rows.Count > 0) return BoardFetchResult.Ok(rows, $"bd={rows.Count}");
        if (container) return BoardFetchResult.NoSale("bd-container-empty");
        return BoardFetchResult.Failed(string.IsNullOrWhiteSpace(reason) ? "no-bd-container" : reason);
    }

    public static BoardFetchResult ClassifySfc(string? html, string reason = "")
    {
        if (string.IsNullOrWhiteSpace(html))
            return BoardFetchResult.Failed(string.IsNullOrWhiteSpace(reason) ? "empty-html" : reason);
        var container = HasSfcContainer(html);
        var rows = ParseSfc(html, out _);
        if (rows.Count > 0) return BoardFetchResult.Ok(rows, $"sfc={rows.Count}");
        if (container) return BoardFetchResult.NoSale("sfc-container-empty");
        return BoardFetchResult.Failed(string.IsNullOrWhiteSpace(reason) ? "no-sfc-container" : reason);
    }

    /// <summary>胜负彩开奖页。打不开或还没开出 14 个 3/1/0 时返回 null，不猜奖金。</summary>
    public async Task<SfcDraw?> FetchSfcDrawAsync(string expect, CancellationToken ct = default)
    {
        var issue = (expect ?? "").Trim();
        if (issue.Length == 0 || issue.Any(c => !char.IsDigit(c))) return null;
        var html = await GetGbkAsync(
            $"https://kaijiang.500.com/shtml/sfc/{issue}.shtml",
            "https://kaijiang.500.com/",
            ct);
        return SfcDrawParser.Parse(html, issue);
    }

    /// <summary>北单胜平负、比分、半全场的开奖 SP。完场后未中选项会变成空，只留下开出的那一项。</summary>
    public async Task<Dictionary<long, BdMarketOdds>> FetchBdMarketOddsAsync(CancellationToken ct = default)
    {
        var map = new Dictionary<long, BdMarketOdds>();
        var referer = "https://trade.500.com/bjdc/";
        try
        {
            ParseBdSpf(await GetGbkAsync("https://trade.500.com/bjdc/", "https://trade.500.com/", ct), map);
            await Task.Delay(400, ct);
            ParseBdScores(await GetGbkAsync("https://trade.500.com/bjdc/project_fq_bf.php", referer, ct), map);
            await Task.Delay(400, ct);
            ParseBdHalf(await GetGbkAsync("https://trade.500.com/bjdc/project_fq_bq.php", referer, ct), map);
        }
        catch (OperationCanceledException) { throw; }
        catch { /* 页面打不开时沿用已经解析到的部分 */ }
        return map;
    }

    /// <summary>北单受注页 HTML（SP 快照解析用，与 <see cref="FetchBdSpfAsync"/> 同源）。</summary>
    public Task<string> FetchBdSpfHtmlAsync(CancellationToken ct = default)
        => GetGbkAsync("https://trade.500.com/bjdc/", "https://trade.500.com/", ct);

    /// <summary>北单让球胜平负 SP（页面上的胜/平/负就是按 rangqiuNum 让球后的结果）。</summary>
    public async Task<Dictionary<long, BdMarketOdds>> FetchBdSpfAsync(CancellationToken ct = default)
    {
        var map = new Dictionary<long, BdMarketOdds>();
        ParseBdSpf(await FetchBdSpfHtmlAsync(ct), map);
        return map;
    }

    /// <summary>北单某一期（expect 如 26108）的开奖页。不存在的期号返回空列表。</summary>
    public async Task<List<BdHistoryRow>> FetchBdIssueAsync(int expect, CancellationToken ct = default)
    {
        var html = await GetGbkAsync($"https://trade.500.com/bjdc/?expect={expect}", "https://trade.500.com/bjdc/", ct);
        return ParseBdHistory(html, expect);
    }

    /// <summary>
    /// 开奖页每行：value 里有序号、截止时间、让球数；pjoz 是平均欧赔；a.red.eng 是比分；
    /// 只有开出的那个选项带 sp_value。延期/取消的场次没有比分，结果留空。
    /// </summary>
    public static List<BdHistoryRow> ParseBdHistory(string? html, int expect)
    {
        var list = new List<BdHistoryRow>();
        foreach (var tr in RowsWithFid(html))
        {
            var value = tr.GetAttributeValue("value", "");
            if (!int.TryParse(JsVal(value, "index"), out var no)) continue;

            var row = new BdHistoryRow
            {
                Expect = expect,
                MatchNo = no,
                MatchId = AttrLong(tr, "fid"),
                LeagueName = JsVal(value, "leagueName"),
                HomeTeam = JsVal(value, "homeTeam"),
                AwayTeam = JsVal(value, "guestTeam"),
                Handicap = JsValDecimal(value, "rangqiuNum"),
                EndTime = DateTime.TryParse(JsVal(value, "endTime"), out var end) ? end : null,
                AsianHand = tr.SelectSingleNode(".//span[contains(@class,'asianhand')]")?.InnerText.Trim()
            };

            var avg = (tr.SelectNodes(".//span[contains(@class,'pjoz')]") ?? Enumerable.Empty<HtmlNode>())
                .Select(s => ParseNum(s.InnerText)).ToList();
            if (avg.Count >= 3) { row.AvgHome = avg[0]; row.AvgDraw = avg[1]; row.AvgAway = avg[2]; }

            var score = Regex.Match(tr.SelectSingleNode(".//a[contains(@class,'red') and contains(@class,'eng')]")?.InnerText ?? "",
                @"(\d+)\s*:\s*(\d+)");
            if (score.Success)
            {
                row.HomeScore = int.Parse(score.Groups[1].Value);
                row.AwayScore = int.Parse(score.Groups[2].Value);
            }

            // 在售场次三个选项都挂着即时 SP，只有开奖后才只剩开出的那一个
            var priced = Inputs(tr)
                .Select(i => (Label: i.GetAttributeValue("value", ""),
                              Sp: ParseNum(i.ParentNode?.SelectSingleNode(".//span[contains(@class,'sp_value')]")?.InnerText)))
                .Where(x => x.Label is "胜" or "平" or "负" && x.Sp is not null)
                .ToList();
            if (score.Success && priced.Count == 1)
            {
                row.ResultCode = priced[0].Label == "胜" ? "3" : priced[0].Label == "平" ? "1" : "0";
                row.ResultSp = priced[0].Sp;
            }
            list.Add(row);
        }
        return list;
    }

    public static void ParseBdSpf(string? html, Dictionary<long, BdMarketOdds> map)
    {
        foreach (var tr in RowsWithFid(html))
        {
            var row = Row(map, tr);
            foreach (var input in Inputs(tr))
            {
                var label = input.GetAttributeValue("value", "");
                if (label is not ("胜" or "平" or "负")) continue;
                var span = input.ParentNode?.SelectSingleNode(".//span[contains(@class,'sp_value')]");
                var n = ParseNum(span?.InnerText) ?? ParseNum(input.ParentNode?.InnerText);
                if (n is not > 1) continue;
                if (label == "胜") row.Home = n;
                else if (label == "平") row.Draw = n;
                else row.Away = n;
            }
        }
    }

    /// <summary>从受注页解析让球胜平负三项 SP 及行元数据（不含 pjoz 平均欧赔）。</summary>
    public static List<BdSpfOddsSnapshot> ParseBdSpfSnapshots(string? html, DateTime capturedAt)
    {
        var minuteAt = new DateTime(capturedAt.Year, capturedAt.Month, capturedAt.Day,
            capturedAt.Hour, capturedAt.Minute, 0);
        var list = new List<BdSpfOddsSnapshot>();
        foreach (var tr in RowsWithFid(html))
        {
            var value = tr.GetAttributeValue("value", "");
            if (string.Equals(JsVal(value, "disabled"), "yes", StringComparison.OrdinalIgnoreCase)) continue;

            var fid = AttrLong(tr, "fid");
            if (fid is not > 0) continue;

            decimal? spWin = null, spDraw = null, spLoss = null;
            foreach (var input in Inputs(tr))
            {
                var label = input.GetAttributeValue("value", "");
                if (label is not ("胜" or "平" or "负")) continue;
                var span = input.ParentNode?.SelectSingleNode(".//span[contains(@class,'sp_value')]");
                var n = ParseNum(span?.InnerText) ?? ParseNum(input.ParentNode?.InnerText);
                if (n is not > 1) continue;
                if (label == "胜") spWin = n;
                else if (label == "平") spDraw = n;
                else spLoss = n;
            }

            if (!BdSpfOddsSnapshotRules.HasFullHandicapSp(spWin, spDraw, spLoss)) continue;

            DateTime? endTime = DateTime.TryParse(JsVal(value, "endTime"), out var end) ? end : null;

            list.Add(new BdSpfOddsSnapshot
            {
                MatchId = fid.Value,
                Expect = NullIfEmpty(JsVal(value, "scheduleDate")),
                MatchNo = JsVal(value, "index"),
                Handicap = JsValDecimal(value, "rangqiuNum"),
                SpHome = spWin!.Value,
                SpDraw = spDraw!.Value,
                SpAway = spLoss!.Value,
                CapturedAt = minuteAt,
                EndTime = endTime
            });
        }

        return list;
    }

    public static void ParseBdScores(string? html, Dictionary<long, BdMarketOdds> map)
    {
        foreach (var tr in RowsWithFid(html))
        {
            var row = Row(map, tr);
            var next = tr.NextSibling;
            while (next is not null && next.NodeType != HtmlNodeType.Element) next = next.NextSibling;
            if (next is null || !next.GetAttributeValue("class", "").Contains("hide_b")) continue;
            foreach (var input in Inputs(next))
            {
                var code = input.GetAttributeValue("value", "");
                if (!Regex.IsMatch(code, @"^\d+:\d+$")) continue;
                var span = input.ParentNode?.SelectSingleNode(".//span[contains(@class,'sp_value')]");
                var n = ParseNum(span?.InnerText);
                if (n is > 1) row.Scores[code] = n.Value;
            }
        }
    }

    public static void ParseBdHalf(string? html, Dictionary<long, BdMarketOdds> map)
    {
        foreach (var tr in RowsWithFid(html))
        {
            var row = Row(map, tr);
            foreach (var input in Inputs(tr))
            {
                var code = input.GetAttributeValue("value", "");
                if (!Regex.IsMatch(code, @"^[胜平负][-/][胜平负]$")) continue;
                var n = ParseNum(input.ParentNode?.InnerText);
                if (n is not > 1) continue;
                row.HalfFull[code.Replace('-', '/')] = n.Value;
            }
        }
    }

    private static IEnumerable<HtmlNode> RowsWithFid(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) yield break;
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        foreach (var tr in doc.DocumentNode.SelectNodes("//tr[@fid]") ?? Enumerable.Empty<HtmlNode>())
            yield return tr;
    }

    private static BdMarketOdds Row(Dictionary<long, BdMarketOdds> map, HtmlNode tr)
    {
        var id = AttrLong(tr, "fid") ?? 0;
        if (!map.TryGetValue(id, out var row)) map[id] = row = new BdMarketOdds();
        return row;
    }

    private static IEnumerable<HtmlNode> Inputs(HtmlNode node) =>
        node.SelectNodes(".//input[@value]") ?? Enumerable.Empty<HtmlNode>();

    /* ---------------- 竞彩四类玩法（固定奖金） ---------------- */

    /// <summary>
    /// 抓取竞彩四类玩法赔率（固定奖金），返回每场含四类玩法赔率的卡片。
    ///   · 默认页 trade.500.com/jczq/ → 让球胜平负(nspf) + 胜平负(spf)
    ///   · playid=271 → 全场比分(bf)
    ///   · playid=270 → 总进球(jqs)
    ///   · playid=272 → 半全场(bqc)
    /// </summary>
    /// <param name="date">取某天的历史页（只保留最近约 30 天，再早会退回当天在售页）。null 为当前在售。</param>
    public async Task<List<JcMatchCard>> FetchJcAllPlaysAsync(CancellationToken ct = default, DateOnly? date = null)
    {
        var baseUrl = "https://trade.500.com/jczq/";
        var referer = "https://trade.500.com/";
        var day = date is { } d ? $"date={d:yyyy-MM-dd}" : null;
        string Url(string? play) =>
            baseUrl + (play, day) switch
            {
                (null, null) => "",
                (null, _) => "?" + day,
                (_, null) => "?" + play,
                _ => "?" + play + "&" + day
            };

        // 逐个请求并加延迟，避免 500.com 对连续请求限流导致页面返回空
        var main = await GetGbkAsync(Url(null), referer, ct);
        await Task.Delay(500, ct);

        // 比分页单独重试（偶发被限流返回空）
        var bf = await GetGbkAsync(Url("playid=271&g=2"), baseUrl, ct);
        if (bf is null) { await Task.Delay(800, ct); bf = await GetGbkAsync(Url("playid=271&g=2"), baseUrl, ct); }
        await Task.Delay(500, ct);

        var jq = await GetGbkAsync(Url("playid=270&g=2"), baseUrl, ct);
        await Task.Delay(500, ct);
        var bq = await GetGbkAsync(Url("playid=272&g=2"), baseUrl, ct);

        // 以默认页为主，建立每场的卡片
        var cards = ParseJcCards(main);

        // 合并三种玩法的选项
        MergePlayOptions(cards, ParsePlayOptions(bf, "bf"), JcPlayTypes.Bf);
        MergePlayOptions(cards, ParsePlayOptions(jq, "jqs"), JcPlayTypes.Jq);
        MergePlayOptions(cards, ParsePlayOptions(bq, "bqc"), JcPlayTypes.Bq);

        return cards;
    }

    /// <summary>解析默认页为 JcMatchCard（含让球胜平负 + 胜平负）</summary>
    public static List<JcMatchCard> ParseJcCards(string? html)
    {
        var list = new List<JcMatchCard>();
        if (html is null) return list;

        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        var rows = doc.DocumentNode.SelectNodes("//tr[@data-matchnum]") ?? Enumerable.Empty<HtmlNode>();
        foreach (var tr in rows)
        {
            var fid = AttrLong(tr, "data-fixtureid");
            var no = Attr(tr, "data-matchnum");
            if (fid is null || no.Length == 0) continue;

            var card = new JcMatchCard
            {
                MatchId = fid,
                MatchNo = no,
                HomeTeam = Attr(tr, "data-homesxname"),
                AwayTeam = Attr(tr, "data-awaysxname"),
                Handicap = AttrDecimal(tr, "data-rangqiu"),
                IsEnd = Attr(tr, "data-isend") == "1",
                BuyEndTime = DateTime.TryParse(Attr(tr, "data-buyendtime"), out var buyEnd) ? buyEnd : null
            };

            // 500 页面的命名和玩法相反：data-type="nspf" 是不让球（itm-rangA1「0」），
            // data-type="spf" 才是让球（itm-rangA2，盘口见 data-rangqiu）。
            var plain = tr.SelectNodes(".//p[@data-type='nspf']") ?? Enumerable.Empty<HtmlNode>();
            var pv = plain.Select(p => AttrDecimal(p, "data-sp")).Where(v => v is not null).ToList();
            if (pv.Count >= 3) { card.SpfWin = pv[0]; card.SpfDraw = pv[1]; card.SpfLoss = pv[2]; }

            var handicapRow = tr.SelectNodes(".//p[@data-type='spf']") ?? Enumerable.Empty<HtmlNode>();
            var hv = handicapRow.Select(p => AttrDecimal(p, "data-sp")).Where(v => v is not null).ToList();
            if (hv.Count >= 3) { card.NspfWin = hv[0]; card.NspfDraw = hv[1]; card.NspfLoss = hv[2]; }

            list.Add(card);
        }
        return list;
    }

    /// <summary>解析玩法页（bf/jqs/bqc）为 场次号 -> 选项字典。
    /// 注意：比分页(bf)的选项在平行的展开行 tr.bet-more-wrap 里（不在 tr[data-matchnum] 内），
    /// 需按顺序与主行配对；总进球/半全场选项直接在主行内。</summary>
    private static Dictionary<string, List<(string Code, decimal Odds)>> ParsePlayOptions(string? html, string playType)
    {
        var result = new Dictionary<string, List<(string, decimal)>>();
        if (html is null) return result;

        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var rows = doc.DocumentNode.SelectNodes("//tr[@data-matchnum]") ?? Enumerable.Empty<HtmlNode>();
        foreach (var tr in rows)
        {
            var no = Attr(tr, "data-matchnum");
            if (no.Length == 0) continue;

            var opts = new List<(string, decimal)>();
            // 先找主行内的选项
            foreach (var p in tr.SelectNodes($".//p[@data-type='{playType}']") ?? Enumerable.Empty<HtmlNode>())
            {
                var code = p.GetAttributeValue("data-value", "");
                var sp = AttrDecimal(p, "data-sp");
                if (code.Length > 0 && sp is not null) opts.Add((code, sp.Value));
            }

            // 比分等玩法：选项在紧随其后的展开行 tr.bet-more-wrap 里
            if (opts.Count == 0)
            {
                var more = tr.SelectSingleNode("following-sibling::tr[contains(@class,'bet-more-wrap')][1]");
                foreach (var p in more?.SelectNodes($".//p[@data-type='{playType}']") ?? Enumerable.Empty<HtmlNode>())
                {
                    var code = p.GetAttributeValue("data-value", "");
                    var sp = AttrDecimal(p, "data-sp");
                    if (code.Length > 0 && sp is not null) opts.Add((code, sp.Value));
                }
            }

            if (opts.Count > 0) result[no] = opts;
        }
        return result;
    }

    private static void MergePlayOptions(List<JcMatchCard> cards,
        Dictionary<string, List<(string Code, decimal Odds)>> options, string playType)
    {
        foreach (var card in cards)
        {
            if (!options.TryGetValue(card.MatchNo, out var opts)) continue;
            var dict = opts.ToDictionary(o => o.Code, o => o.Odds);
            switch (playType)
            {
                case JcPlayTypes.Bf: card.BfOdds = dict; break;
                case JcPlayTypes.Jq: card.JqOdds = dict; break;
                case JcPlayTypes.Bq: card.BqOdds = dict; break;
            }
        }
    }

    /// <summary>把四类玩法的卡片转成历史采样点（含中文显示名）。</summary>
    public static List<JcOddsSnapshot> ToSnapshots(IEnumerable<JcMatchCard> cards)
    {
        var result = new List<JcOddsSnapshot>();
        foreach (var c in cards)
        {
            var opts = new List<JcOddsHistoryPoint>();
            void Add(string play, string code, string name, decimal? odds)
            {
                if (odds is null) return;
                opts.Add(new JcOddsHistoryPoint
                {
                    MatchId = c.MatchId, MatchNo = c.MatchNo, PlayType = play,
                    OptionCode = code, OptionName = name, Odds = odds.Value
                });
            }

            // 让球胜平负
            Add(JcPlayTypes.Nspf, "3", "让胜", c.NspfWin);
            Add(JcPlayTypes.Nspf, "1", "让平", c.NspfDraw);
            Add(JcPlayTypes.Nspf, "0", "让负", c.NspfLoss);
            // 胜平负
            Add(JcPlayTypes.Spf, "3", "胜", c.SpfWin);
            Add(JcPlayTypes.Spf, "1", "平", c.SpfDraw);
            Add(JcPlayTypes.Spf, "0", "负", c.SpfLoss);
            // 全场比分
            foreach (var (code, odds) in c.BfOdds)
                Add(JcPlayTypes.Bf, code, code, odds);
            // 总进球
            foreach (var (code, odds) in c.JqOdds)
                Add(JcPlayTypes.Jq, code, JqLabel(code), odds);
            // 半全场
            foreach (var (code, odds) in c.BqOdds)
                Add(JcPlayTypes.Bq, code, BqLabel(code), odds);

            if (opts.Count > 0)
                result.Add(new JcOddsSnapshot { MatchId = c.MatchId, MatchNo = c.MatchNo, Options = opts });
        }
        return result;
    }

    /// <summary>总进球选项代码 → 显示名（0~6，7 表示 7+）</summary>
    private static string JqLabel(string code) => code switch
    {
        "7" => "7+球",
        _ => code + "球"
    };

    /// <summary>半全场选项代码 "半-全"（3=胜 1=平 0=负）→ 显示名</summary>
    private static string BqLabel(string code)
    {
        var parts = code.Split('-');
        if (parts.Length != 2) return code;
        string Half(char c) => c switch { '3' => "胜", '1' => "平", '0' => "负", _ => c.ToString() };
        string Full(char c) => c switch { '3' => "胜", '1' => "平", '0' => "负", _ => c.ToString() };
        return Half(parts[0][0]) + Full(parts[1][0]);
    }

    /* ---------------- 竞彩：data-* 属性解析 ---------------- */

    public static List<BettingCardRecord> ParseJc(string html)
    {
        var list = new List<BettingCardRecord>();
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var rows = doc.DocumentNode.SelectNodes("//tr[@data-matchnum]") ?? Enumerable.Empty<HtmlNode>();
        foreach (var tr in rows)
        {
            var fid = AttrLong(tr, "data-fixtureid");
            if (fid is null) continue;

            var rec = new BettingCardRecord
            {
                Board = Boards.Jc,
                // ★ 受注日进 MERGE 键（2026-11-10 修）。
                //
                // 原来 jc/bd 的 Expect 从来不填，只有 sfc 填，于是 MERGE 键
                // (Board, Expect, MatchNo) 退化成 (Board, MatchNo)，而「周二001」每周都重号——
                // 下周二同一编号的卡片会把上周二那行**原地覆盖**，历史卡片凭空消失
                // （2026-11-05 回测 11-04 六场欧冠只剩一场，就是这么丢的）。
                //
                // 页面给了现成的受注日：data-processdate="2026-11-10"。
                // 实测该页 8 行，(processdate, matchnum) 8 个组合全不重复、无缺失；
                // 北单同理（scheduleDate + index，31 行 31 个组合）。
                //
                // 附带效果：BettingCard 上那条 UQ_BettingCard(Board, Expect, MatchNo)
                // 以前因为 Expect 全是 NULL 而形同虚设（SQL Server 认为多个 NULL 互不相同），
                // 现在才真正开始拦重复。
                Expect = NullIfEmpty(Attr(tr, "data-processdate")),
                MatchNo = Attr(tr, "data-matchnum"),
                MatchId = fid,
                HomeTeam = Attr(tr, "data-homesxname"),
                AwayTeam = Attr(tr, "data-awaysxname"),
                LeagueName = Attr(tr, "data-simpleleague"),
                Handicap = AttrDecimal(tr, "data-rangqiu"),
                CapturedAt = DateTime.Now
            };

            var date = Attr(tr, "data-matchdate");
            var time = Attr(tr, "data-matchtime");
            if (date.Length > 0 && time.Length > 0 &&
                DateTime.TryParse($"{date} {time}", out var dt)) rec.MatchTime = dt;

            // 胜平负（不让球）在 data-type="nspf" 那一行。data-type="spf" 是让球，不能写进这里。
            var plain = tr.SelectNodes(".//p[@data-type='nspf']") ?? Enumerable.Empty<HtmlNode>();
            var plainVals = plain.Select(p => AttrDecimal(p, "data-sp")).Where(v => v is not null).ToList();
            if (plainVals.Count >= 3)
            {
                rec.SpfHome = plainVals[0];
                rec.SpfDraw = plainVals[1];
                rec.SpfAway = plainVals[2];
            }

            // 单关：data-kdg 或 data-subactive 含单关标记
            rec.IsSingle = tr.GetAttributeValue("data-kdg", "").Contains("单") ||
                           tr.GetAttributeValue("data-subactive", "").Contains("dg:1");

            list.Add(rec);
        }
        return list;
    }

    /* ---------------- 北单：value JS 对象 + fid 属性解析 ---------------- */

    /// <summary>北单受注页解析。公开是为了单测能锁住 Expect（受注日）这条 MERGE 键。</summary>
    public static List<BettingCardRecord> ParseBd(string html)
    {
        var list = new List<BettingCardRecord>();
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var rows = doc.DocumentNode.SelectNodes("//tr[@fid]") ?? Enumerable.Empty<HtmlNode>();
        foreach (var tr in rows)
        {
            var fid = AttrLong(tr, "fid");
            if (fid is null) continue;

            var value = tr.GetAttributeValue("value", "");

            // 跳过已停售/已开赛的旧场次（disabled='yes'，通常是昨天或更早的场次）
            if (string.Equals(JsVal(value, "disabled"), "yes", StringComparison.OrdinalIgnoreCase)) continue;

            var rec = new BettingCardRecord
            {
                Board = Boards.Bd,
                // 受注日进 MERGE 键，理由同 ParseJc（2026-11-10 修）。
                // 北单没有 data-processdate，用 value 里的 scheduleDate（排期/受注日），
                // 它与 MatchNo 一起实测 31 行 31 个组合、无一重复、无缺失。
                Expect = NullIfEmpty(JsVal(value, "scheduleDate")),
                MatchId = fid,
                MatchNo = JsVal(value, "index"),
                LeagueName = JsVal(value, "leagueName"),
                HomeTeam = JsVal(value, "homeTeam"),
                AwayTeam = JsVal(value, "guestTeam"),
                Handicap = JsValDecimal(value, "rangqiuNum"),
                CapturedAt = DateTime.Now
            };

            // 比赛时间：优先用 endTime（精确到分钟），退而用 scheduleDate
            var endTime = JsVal(value, "endTime");
            var date = JsVal(value, "scheduleDate");
            if (endTime.Length > 0 && DateTime.TryParse(endTime, out var dt)) rec.MatchTime = dt;
            else if (date.Length > 0 && DateTime.TryParse(date, out dt)) rec.MatchTime = dt;

            // 赔率：北单行的平均欧赔在 class=pjoz 的三个 span
            var pjoz = tr.SelectNodes(".//span[contains(@class,'pjoz')]") ?? Enumerable.Empty<HtmlNode>();
            var vals = pjoz.Select(s => ParseNum(s.InnerText)).Where(v => v is not null).Select(v => v!.Value).ToList();
            if (vals.Count >= 3) { rec.SpfHome = vals[0]; rec.SpfDraw = vals[1]; rec.SpfAway = vals[2]; }

            if (!string.IsNullOrEmpty(rec.HomeTeam) || !string.IsNullOrEmpty(rec.AwayTeam))
                list.Add(rec);
        }
        return list;
    }

    private static string JsVal(string js, string key)
    {
        var m = Regex.Match(js, $@"{key}\s*:\s*'([^']*)'");
        if (m.Success) return m.Groups[1].Value;
        m = Regex.Match(js, $@"{key}\s*:\s*([^,}}]+)");
        return m.Success ? m.Groups[1].Value.Trim() : "";
    }

    private static decimal? JsValDecimal(string js, string key)
    {
        var v = JsVal(js, key);
        return decimal.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out var r) ? r : null;
    }

    /* ---------------- 胜负彩：data-bjpl + team-l/team-r 解析 ---------------- */

    private static List<BettingCardRecord> ParseSfc(string html, out string? expect)
    {
        expect = null;
        var em = ExpectRegex.Match(html);
        if (em.Success) expect = em.Groups[1].Value;

        var list = new List<BettingCardRecord>();
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var rows = doc.DocumentNode.SelectNodes("//tr[@data-cid]") ?? Enumerable.Empty<HtmlNode>();
        foreach (var tr in rows)
        {
            var noNode = tr.SelectSingleNode(".//td[contains(@class,'td-no')]");
            var no = CleanText(noNode?.InnerText ?? "");
            if (no.Length == 0 || !int.TryParse(no, out var noInt) || noInt < 1 || noInt > 20) continue;

            var fid = ExtractFid(tr.InnerHtml);

            var home = ExtractTeamByClass(tr, "team-l");
            var away = ExtractTeamByClass(tr, "team-r");
            var league = CleanText(tr.SelectSingleNode(".//td[contains(@class,'td-evt')]")?.InnerText ?? "");

            var rec = new BettingCardRecord
            {
                Board = Boards.Sfc,
                Expect = expect,
                MatchNo = no,
                MatchId = fid,
                HomeTeam = home,
                AwayTeam = away,
                LeagueName = league,
                CapturedAt = DateTime.Now
            };

            // 赔率在 data-bjpl="胜,平,负"
            var bjpl = tr.GetAttributeValue("data-bjpl", "");
            var parts = bjpl.Split(',');
            if (parts.Length >= 3)
            {
                rec.SpfHome = ParseNum(parts[0]);
                rec.SpfDraw = ParseNum(parts[1]);
                rec.SpfAway = ParseNum(parts[2]);
            }

            list.Add(rec);
        }
        return list;
    }

    private static string? ExtractTeamByClass(HtmlNode tr, string cls)
    {
        var a = tr.SelectSingleNode($".//a[contains(@class,'{cls}')]");
        if (a is null) return null;
        var name = CleanText(a.InnerText);
        return name.Length > 0 ? name : null;
    }

    /* ---------------- 工具 ---------------- */

    private static long? ExtractFid(string innerHtml)
    {
        var m = FidRegex.Match(innerHtml);
        return m.Success && long.TryParse(m.Groups[1].Value, out var fid) ? fid : null;
    }

    private static string Attr(HtmlNode n, string name) => n.GetAttributeValue(name, "")?.Trim() ?? "";

    /// <summary>
    /// 空串归一成 null（2026-11-10 加）。MERGE 的 ON 里用的是 ISNULL(Expect,'')，
    /// 空串和 NULL 在那里等价；但唯一索引 UQ_BettingCard 不这么看——NULL 互不相同、空串会互撞。
    /// 两种写法混用会让「同一张卡」在索引层面变成两种东西，所以统一成 NULL。
    /// </summary>
    private static string? NullIfEmpty(string? s)
        => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static long? AttrLong(HtmlNode n, string name)
    {
        var v = Attr(n, name);
        return long.TryParse(v, out var r) ? r : null;
    }

    private static decimal? AttrDecimal(HtmlNode n, string name)
    {
        var v = Attr(n, name);
        return decimal.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out var r) ? r : null;
    }

    private static decimal? ParseNum(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = NumRegex.Match(text);
        return m.Success && decimal.TryParse(m.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    private static string? ExtractTeam(HtmlNode tr, string cls)
    {
        var selector = cls.Length > 0 ? $".//a[contains(@class,'{cls}')]" : ".//a[contains(@href,'team')]";
        foreach (var a in tr.SelectNodes(selector) ?? Enumerable.Empty<HtmlNode>())
        {
            var title = a.GetAttributeValue("title", "");
            var name = title.Length > 0 ? CleanText(title) : CleanText(a.InnerText);
            if (name.Length > 0) return name;
        }
        return null;
    }

    private static List<decimal> ExtractPrices(string text)
    {
        var result = new List<decimal>();
        foreach (Match m in NumRegex.Matches(text))
        {
            if (decimal.TryParse(m.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var v))
                result.Add(v);
        }
        return result;
    }

    private static string CleanText(string? html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        var text = HtmlEntity.DeEntitize(html);
        text = Regex.Replace(text, @"<[^>]+>", " ");
        text = text.Replace("&nbsp;", " ").Replace("\u00a0", " ");
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    private async Task<string?> GetGbkAsync(string url, string referer, CancellationToken ct)
    {
        var (html, _) = await GetGbkDetailedAsync(url, referer, ct);
        return html;
    }

    private async Task<(string? Html, string Reason)> GetGbkDetailedAsync(
        string url, string referer, CancellationToken ct)
    {
        // 复用 OddsHttp 的反爬通道：自动处理 428/429 限流与 TencentEdgeOne JS 挑战页
        // reason 不再丢弃——三态判定要把「打不开」和「真空」分开。
        return await OddsHttp.GetAsync(_http, url, referer, ct);
    }
}
