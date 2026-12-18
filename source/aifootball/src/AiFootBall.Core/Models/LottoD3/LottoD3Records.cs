namespace AiFootBall.Core.Models.LottoD3;

public sealed class LottoD3AnalysisRunRecord
{
    public long RunId { get; set; }
    public string LotteryCode { get; set; } = "";
    public int LotteryId { get; set; }
    public string TargetIssue { get; set; } = "";
    public string? BasedOnIssue { get; set; }
    public int RunVersion { get; set; } = 1;
    public string Status { get; set; } = LottoD3RunStatus.Draft;
    public string MethodCode { get; set; } = LottoD3MethodCodes.WuxingPdfV1;
    public DateTime RecDate { get; set; }
    public string? Note { get; set; }
}

public sealed class LottoD3CandidateRecord
{
    public long CandidateId { get; set; }
    public long RunId { get; set; }
    public string PlayType { get; set; } = "直选";
    public int DigitH { get; set; }
    public int DigitT { get; set; }
    public int DigitU { get; set; }
    public string NumberKey { get; set; } = "";
    public decimal Score { get; set; }
    public bool IsPrimaryDirect { get; set; }
    public string? SignalDesc { get; set; }
}

public sealed class LottoD3TicketDraftRecord
{
    public long DraftId { get; set; }
    public long? RunId { get; set; }
    public string LotteryCode { get; set; } = "";
    public string TargetIssue { get; set; } = "";
    public string Status { get; set; } = LottoD3DraftStatus.Editing;
    public int TotalBetCount { get; set; }
    public decimal TotalAmount { get; set; }
}