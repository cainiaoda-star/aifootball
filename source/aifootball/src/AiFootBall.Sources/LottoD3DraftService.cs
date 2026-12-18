using AiFootBall.Core.Models;
using AiFootBall.Core.Models.LottoD3;
using AiFootBall.Data;

namespace AiFootBall.Sources;

public sealed class LottoD3DraftExpandResult
{
    public int TicketRowsWritten { get; init; }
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
        var expands = await _d3.ListDraftExpandsAsync(draftId, ct);
        if (expands.Count == 0) throw new InvalidOperationException("草稿无展开行");

        var code = expands[0].LotteryCode;
        var issue = expands[0].TargetIssue;
        var toWrite = expands.Where(e => e.UserTicketId is null).ToList();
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
            // UserTicketId 回填：按插入顺序近似关联（同批仅主推单式）
            var recent = await _tickets.GetRecentAsync(code, 1, ct);
            foreach (var e in toWrite)
            {
                var match = recent.FirstOrDefault(t =>
                    t.TargetIssue == issue &&
                    t.RedNumbers.Contains(e.DigitH.ToString("D2")));
                if (match is not null)
                    await _d3.LinkExpandUserTicketAsync(e.ExpandId, match.TicketId, ct);
            }
        }

        await _d3.UpdateDraftStatusAsync(draftId, LottoD3DraftStatus.Printed, ct);
        return new LottoD3DraftExpandResult { TicketRowsWritten = written, DraftStatus = LottoD3DraftStatus.Printed };
    }
}