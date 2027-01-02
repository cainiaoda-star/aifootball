namespace AiFootBall.Core.Models;

/// <summary>单场预计阵容 / 首发 / 替补 / 伤停条目（500 shuju-{MatchId}.shtml #shuju-lineup）。</summary>
public sealed class MatchLineupPlayer
{
    public long MatchId { get; set; }
    /// <summary>H=主队, A=客队。</summary>
    public char Side { get; set; }
    /// <summary>starter=首发, sub=替补, missing=伤停/停赛。</summary>
    public string Role { get; set; } = "";
    public int? PlayerId { get; set; }
    public string PlayerName { get; set; } = "";
    public string? ShirtNo { get; set; }
    public string? Position { get; set; }
    /// <summary>伤停或停赛原因（仅 missing 行有值）。</summary>
    public string? Reason { get; set; }
    public string? Formation { get; set; }
    public DateTime CapturedAt { get; set; }
}

/// <summary>单场阵容抓取与解析结果。</summary>
public sealed class MatchLineupResult
{
    public long MatchId { get; set; }
    public bool Found { get; set; }
    public string? HomeFormation { get; set; }
    public string? AwayFormation { get; set; }
    public List<MatchLineupPlayer> Players { get; set; } = new();
    public string? Error { get; set; }

    public int StarterCount => Players.Count(p => p.Role == "starter");
    public int SubCount => Players.Count(p => p.Role == "sub");
    public int MissingCount => Players.Count(p => p.Role == "missing");
}
