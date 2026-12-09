using AiFootBall.Core.Models;
using AiFootBall.Data;
using AiFootBall.SaveChain;
using Xunit;

namespace AiFootBall.Tests;

public class OverlayCanonicalTests
{
    [Fact]
    public void Chain_Alias_Uses_The_Same_Name_For_Resolve_History_And_Identity()
    {
        try
        {
            var report = TeamAliases.LoadOverlayText("memory", """
                应急甲=应急乙
                应急乙=应急丙
                布拉干蒂诺RB=布拉干蒂诺RB青年队
                循环甲=循环乙
                循环乙=循环甲
                坏格式
                """);
            Assert.Contains(report.Accepted, x => x.StartsWith("应急甲=应急乙", StringComparison.Ordinal));
            Assert.Contains(report.Accepted, x => x.StartsWith("应急乙=应急丙", StringComparison.Ordinal));
            Assert.Contains(report.Rejected, x => x.Contains("梯队层次不同", StringComparison.Ordinal));
            Assert.Contains(report.Rejected, x => x.Contains("会形成循环", StringComparison.Ordinal));
            Assert.Contains(report.Rejected, x => x.Contains("格式不是", StringComparison.Ordinal));
            Assert.Equal("应急丙", TeamAliases.Canonical("应急甲"));
            Assert.Equal("巴甘蒂诺", TeamAliases.Canonical("布拉干蒂诺RB"));
            Assert.Equal(TeamNames.CoreKey("应急丙"), TeamNames.CoreKey("应急甲"));
            Assert.True(TeamNames.SameIdentity("应急甲", "应急丙"));

            var samples = new List<ScoreSample>
            {
                new()
                {
                    MatchId = 1, LeagueName = "验收联赛", HomeTeam = "应急丙", AwayTeam = "陪练甲",
                    HomeScore = 1, AwayScore = 0, MatchTime = new DateTime(2026, 11, 1)
                }
            };
            for (var i = 0; i < 29; i++)
            {
                samples.Add(new ScoreSample
                {
                    MatchId = 100 + i, LeagueName = "验收联赛", HomeTeam = "陪练甲", AwayTeam = "陪练乙",
                    HomeScore = 1, AwayScore = 0, MatchTime = new DateTime(2026, 10, 1).AddDays(i)
                });
            }
            var model = ScorelineModel.Fit(samples);
            Assert.True(model.Ready);
            Assert.Equal("应急丙", model.Resolve("验收联赛", "应急甲"));

            var rows = new (string Name, int N)[] { ("应急丙", 4), ("应急甲", 1), ("应急丙青年队", 9) };
            Assert.Equal(5, TeamHistoryProbe.Count("应急甲", rows));
            Assert.Equal(0, TeamHistoryProbe.Count("应急甲", new[] { ("应急丙青年队", 9) }));
        }
        finally
        {
            TeamAliases.ResetOverlay();
            Assert.Equal("应急甲", TeamAliases.Canonical("应急甲"));
            Assert.Equal("巴甘蒂诺", TeamAliases.Canonical("布拉干蒂诺RB"));
        }
    }
}
