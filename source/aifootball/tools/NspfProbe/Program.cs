using System.Collections.Generic;
using System.Linq;
using AiFootBall.Core.Models;
using AiFootBall.Sources;

var samples = new List<ScoreSample>();
for (var i = 0; i < 20; i++)
{
    samples.Add(new ScoreSample { LeagueName = "英超", HomeTeam = "主队", AwayTeam = "客" + i, HomeScore = 2, AwayScore = 1 });
    samples.Add(new ScoreSample { LeagueName = "英超", HomeTeam = "客队", AwayTeam = "主" + i, HomeScore = 1, AwayScore = 2 });
}
var model = ScorelineModel.Fit(samples);
var rec = new MatchRecommendation { MatchId = 1, MatchNo = "周三001", LeagueName = "英超", HomeTeam = "主队", AwayTeam = "客队", Board = Boards.Jc, MatchTime = System.DateTime.Today.AddHours(20), TotalLine = 2.5m, Handicap = 1m };
var odds = new List<JcOddsHistoryPoint> {
  new() { MatchId=1, PlayType=JcPlayTypes.Nspf, OptionCode="3", Odds=4.5m, OptionName="3" },
  new() { MatchId=1, PlayType=JcPlayTypes.Nspf, OptionCode="1", Odds=4.5m, OptionName="1" },
  new() { MatchId=1, PlayType=JcPlayTypes.Nspf, OptionCode="0", Odds=4.5m, OptionName="0" },
  new() { MatchId=1, PlayType=JcPlayTypes.Spf, OptionCode="3", Odds=1.4m, OptionName="3" },
  new() { MatchId=1, PlayType=JcPlayTypes.Spf, OptionCode="1", Odds=4.2m, OptionName="1" },
  new() { MatchId=1, PlayType=JcPlayTypes.Spf, OptionCode="0", Odds=7m, OptionName="0" },
};
var picks = MilkPickEngine.Build(new[]{rec}, new Dictionary<long,List<JcOddsHistoryPoint>>{{1,odds}}, model);
foreach (var p in picks.Where(x=>x.PlayType==JcPlayTypes.Nspf)) System.Console.WriteLine(p.OptionCode);
