using System.Globalization;
using System.Text.Json;
using AiFootBall.Core.Models;

namespace AiFootBall.Sources;

/// <summary>Official long history for fc3d (CWL) and pl3 (sporttery webapi).</summary>
public sealed class OfficialDigitLotterySource
{
    private const string CwlUrl =
        "https://www.cwl.gov.cn/cwl_admin/front/cwlkj/search/kjxx/findDrawNotice?name=3d&issueCount=";

    private const string SportteryTpl =
        "https://webapi.sporttery.cn/gateway/lottery/getHistoryPageListV1.qry?gameNo=35&provinceId=0&pageSize={0}&isVerify=1&pageNo={1}";

    private readonly HttpClient _http;

    public OfficialDigitLotterySource(HttpClient http) => _http = http;

    public string Name => "official";

    public static bool Supports(string code) =>
        code.Equals(LottoCodes.Fc3d, StringComparison.OrdinalIgnoreCase)
        || code.Equals(LottoCodes.Pl3, StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyList<LotteryDrawRecord>> FetchAsync(LotteryTypeInfo lottery, int pageDelayMs,
        CancellationToken ct = default)
    {
        return lottery.Code.Equals(LottoCodes.Fc3d, StringComparison.OrdinalIgnoreCase)
            ? await FetchFc3dAsync(ct)
            : await FetchPl3Async(pageDelayMs, ct);
    }

    private async Task<IReadOnlyList<LotteryDrawRecord>> FetchFc3dAsync(CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, CwlUrl);
        req.Headers.Referrer = new Uri("https://www.cwl.gov.cn/");
        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        if (!doc.RootElement.TryGetProperty("result", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return Array.Empty<LotteryDrawRecord>();

        var list = new List<LotteryDrawRecord>(arr.GetArrayLength());
        foreach (var row in arr.EnumerateArray())
        {
            var issue = row.GetProperty("code").GetString();
            var red = row.GetProperty("red").GetString();
            if (string.IsNullOrWhiteSpace(issue) || string.IsNullOrWhiteSpace(red)) continue;
            var digits = ParseDigitsCsv(red);
            if (digits.Count != 3) continue;
            var dateRaw = row.GetProperty("date").GetString() ?? "";
            if (!TryParseDrawDate(dateRaw, out var drawDate)) continue;
            list.Add(new LotteryDrawRecord
            {
                LotteryCode = LottoCodes.Fc3d,
                Issue = issue.Trim(),
                DrawDate = drawDate,
                Reds = digits,
                Blues = Array.Empty<int>(),
                Source = "cwl"
            });
        }

        return list;
    }

    private async Task<IReadOnlyList<LotteryDrawRecord>> FetchPl3Async(int pageDelayMs, CancellationToken ct)
    {
        const int pageSize = 100;
        var list = new List<LotteryDrawRecord>(8000);
        var pageNo = 1;
        var total = int.MaxValue;

        while (list.Count < total)
        {
            ct.ThrowIfCancellationRequested();
            var url = string.Format(CultureInfo.InvariantCulture, SportteryTpl, pageSize, pageNo);
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Referrer = new Uri("https://www.sporttery.cn/");
            req.Headers.TryAddWithoutValidation("Origin", "https://www.sporttery.cn");
            using var resp = await _http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode || body.Contains("EdgeOne", StringComparison.OrdinalIgnoreCase))
                throw new HttpRequestException(
                    "sporttery pl3 blocked (HTTP " + (int)resp.StatusCode + "); set Referer https://www.sporttery.cn/");

            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.GetProperty("success").GetBoolean())
                throw new InvalidOperationException("sporttery pl3 success=false");

            var value = doc.RootElement.GetProperty("value");
            if (pageNo == 1)
                total = value.GetProperty("total").GetInt32();

            if (!value.TryGetProperty("list", out var rows) || rows.ValueKind != JsonValueKind.Array
                || rows.GetArrayLength() == 0)
                break;

            foreach (var row in rows.EnumerateArray())
            {
                var issueRaw = row.GetProperty("lotteryDrawNum").GetString();
                var result = row.GetProperty("lotteryDrawResult").GetString();
                var time = row.GetProperty("lotteryDrawTime").GetString();
                if (string.IsNullOrWhiteSpace(issueRaw) || string.IsNullOrWhiteSpace(result)) continue;
                var digits = ParseDigitsSpaced(result);
                if (digits.Count != 3) continue;
                if (!DateOnly.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.None, out var drawDate))
                    continue;

                long? sales = null;
                if (row.TryGetProperty("totalSaleAmount", out var sa))
                {
                    var cleaned = (sa.GetString() ?? "").Replace(",", "", StringComparison.Ordinal);
                    if (long.TryParse(cleaned, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
                        sales = v;
                }

                list.Add(new LotteryDrawRecord
                {
                    LotteryCode = LottoCodes.Pl3,
                    Issue = NormalizeSportteryIssue(issueRaw),
                    DrawDate = drawDate,
                    Reds = digits,
                    Blues = Array.Empty<int>(),
                    SalesAmount = sales,
                    Source = "sporttery"
                });
            }

            if (rows.GetArrayLength() < pageSize) break;
            pageNo++;
            if (pageDelayMs > 0)
                await Task.Delay(pageDelayMs, ct);
        }

        return list;
    }

    private static string NormalizeSportteryIssue(string raw)
    {
        raw = raw.Trim();
        return raw.Length switch
        {
            5 => "20" + raw,
            7 => raw,
            _ => raw
        };
    }

    private static List<int> ParseDigitsCsv(string csv) =>
        csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var v) ? v : -1)
            .Where(v => v >= 0 && v <= 9)
            .Take(3)
            .ToList();

    private static List<int> ParseDigitsSpaced(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var v) ? v : -1)
            .Where(v => v >= 0 && v <= 9)
            .Take(3)
            .ToList();

    private static bool TryParseDrawDate(string raw, out DateOnly drawDate)
    {
        drawDate = default;
        if (raw.Length >= 10 && DateOnly.TryParse(raw.AsSpan(0, 10), CultureInfo.InvariantCulture, out drawDate))
            return true;
        return DateOnly.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out drawDate);
    }
}