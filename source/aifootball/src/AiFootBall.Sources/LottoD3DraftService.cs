using AiFootBall.Core.Models.LottoD3;
using AiFootBall.Data;

namespace AiFootBall.Sources;

public sealed class LottoD3DraftExpandResult
{
    public int TicketRowsWritten { get; init; }
    public int ExpandRowsSynced { get; init; }
    public int LinksRepaired { get; init; }
    public string DraftStatus { get; init; } = "";
}

public sealed class LottoD3DraftService
{
    private readonly LottoD3Repository _d3;
    private readonly LottoUserTicketRepository _tickets;

    public LottoD3DraftService(LottoD3Repository d3, LottoUserTicketRepository tickets)
    {
        _d3 = d3;
        _tickets = tickets;
    }

    public async Task<bool> LockDraftAsync(long draftId, CancellationToken ct = default) =>
        await _d3.UpdateDraftStatusAsync(draftId, LottoD3DraftStatus.Locked, ct);

    /// <summary>将草稿展开行写入 LottoUserTicket（单式），并标记草稿已出票。</summary>
    public async Task<LottoD3DraftExpandResult> ExpandToUserTicketsAsync(long draftId, CancellationToken ct = default)
    {
        var draft = await _d3.GetTicketDraftAsync(draftId, ct)
                    ?? throw new InvalidOperationException($"草稿 #{draftId} 不存在");

        if (draft.Status is LottoD3DraftStatus.Editing)
            throw new InvalidOperationException("请先锁定草稿后再展开写用户票");

        var synced = await _d3.EnsureDraftExpandsFromBetsAsync(draftId, ct);
        var repaired = await _d3.RepairExpandUserTicketLinksAsync(draftId, ct);

        var expands = await _d3.ListDraftExpandsAsync(draftId, ct);
        if (expands.Count == 0)
            throw new InvalidOperationException("草稿无展开行：当前仅支持从单式直选注单（NumberCsv）生成展开");

        var code = expands[0].LotteryCode;
        var issue = expands[0].TargetIssue;
        var toWrite = expands.Where(NeedsUserTicket).ToList();
        var batch = toWrite.Select(e => new LottoUserTicketIn
        {
            Reds = [e.DigitH, e.DigitT, e.DigitU],
            PlayType = e.PlayType,
            Source = "d3draft",
            BetAmount = e.Amount
        }).ToList();

        var recDate = DateOnly.FromDateTime(DateTime.Now);
        var written = 0;
        if (batch.Count > 0)
        {
            written = await _tickets.SaveAsync(code, issue, recDate, batch, ct);
            if (written < batch.Count) written = batch.Count;

            var recent = await _tickets.GetRecentAsync(code, 1, ct);
            foreach (var e in toWrite)
            {
                var redCsv = LottoD3DirectNumber.ToRedNumbersCsv(e.DigitH, e.DigitT, e.DigitU);
                var match = recent.FirstOrDefault(t =>
                    t.TargetIssue == issue &&
                    string.Equals(t.RedNumbers, redCsv, StringComparison.Ordinal) &&
                    string.Equals(t.Source, "d3draft", StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                    await _d3.LinkExpandUserTicketAsync(e.ExpandId, match.TicketId, ct);
            }
        }

        await _d3.UpdateDraftStatusAsync(draftId, LottoD3DraftStatus.Printed, ct);
        return new LottoD3DraftExpandResult
        {
            TicketRowsWritten = written,
            ExpandRowsSynced = synced,
            LinksRepaired = repaired,
            DraftStatus = LottoD3DraftStatus.Printed
        };
    }

    private static bool NeedsUserTicket(LottoD3ExpandRow e) =>
        e.UserTicketId is null or <= 0;
}