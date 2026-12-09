using System.Globalization;
using AiFootBall.Core.Models.Candidate;

var path = args[0];
if (args.Length == 2 && args[1] == "replay")
{
    Console.Write(new AppendOnlyTicketLog(path).Replay().Count.ToString(CultureInfo.InvariantCulture));
    return 0;
}
var id = args[1];
var odds = decimal.Parse(args[2], CultureInfo.InvariantCulture);
var receipt = new AppendOnlyTicketLog(path).Append(new TicketRecord
{
    Id = id,
    Play = "JQ",
    Option = "2",
    MatchId = 1,
    Odds = odds,
    Stake = 1m,
    Lane = "research",
    DecisionAt = new DateTime(2026, 11, 19, 8, 0, 0),
    Kickoff = new DateTime(2026, 11, 20, 8, 0, 0),
    Probability = 0.25,
    Handicap = 0m,
    ModelVersion = "m",
    CodeHash = "c",
    RuleVersion = "r",
    EvidenceId = "e"
});
Console.Write(receipt.Status);
return 0;
