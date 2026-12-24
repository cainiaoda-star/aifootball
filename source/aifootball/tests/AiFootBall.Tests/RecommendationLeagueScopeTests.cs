using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public sealed class RecommendationLeagueScopeTests
{
    [Theory]
    [InlineData("\u82f1\u8d85")]
    [InlineData("\u82f1\u51a0")]
    [InlineData("\u5fb7\u7532")]
    [InlineData("\u5fb7\u4e59")]
    [InlineData("\u6cd5\u7532")]
    [InlineData("\u6cd5\u4e59")]
    [InlineData("\u610f\u7532")]
    [InlineData("\u610f\u4e59")]
    [InlineData("\u897f\u7532")]
    [InlineData("\u897f\u4e59")]
    [InlineData("\u8377\u7532")]
    [InlineData("\u8377\u4e59")]
    [InlineData("\u745e\u5178\u8d85")]
    [InlineData("\u5df4\u7532")]
    [InlineData("\u632a\u8d85")]
    [InlineData("\u8461\u8d85")]
    [InlineData("\u6bd4\u7532")]
    [InlineData("\u82cf\u8d85")]
    [InlineData("\u4e39\u8d85")]
    [InlineData("\u745e\u58eb\u8d85")]
    [InlineData("\u5965\u7532")]
    public void Allowed_TwentyOneLeagues(string name)
        => Assert.True(RecommendationLeagueScope.IsAllowed(name));

    [Theory]
    [InlineData("\u5df4\u897f\u7532")]
    [InlineData("\u5df4\u7532")]
    [InlineData("\u745e\u8d85")]
    [InlineData("\u745e\u5178\u8d85")]
    public void Allowed_LeagueAliases(string name)
        => Assert.True(RecommendationLeagueScope.IsAllowed(name));

    [Theory]
    [InlineData("\u82f1\u8054\u676f")]
    [InlineData("\u82f1\u8db3\u603b\u676f")]
    [InlineData("\u793e\u533a\u76fe")]
    [InlineData("\u5fb7\u56fd\u676f")]
    [InlineData("\u5fb7\u8d85\u676f")]
    [InlineData("\u6cd5\u56fd\u676f")]
    [InlineData("\u6cd5\u8d85\u676f")]
    [InlineData("\u897f\u73ed\u7259\u676f")]
    [InlineData("\u897f\u8d85\u676f")]
    [InlineData("\u610f\u676f")]
    [InlineData("\u610f\u8d85\u676f")]
    [InlineData("\u82f1\u8054\u8d5b\u676f")]
    [InlineData("\u56fd\u738b\u676f")]
    [InlineData("\u610f\u5927\u5229\u676f")]
    public void Allowed_BigFiveCups(string name)
        => Assert.True(RecommendationLeagueScope.IsAllowed(name));

    [Theory]
    [InlineData("\u5e0c\u814a\u8d85")]
    [InlineData("\u5e0c\u814a\u676f")]
    [InlineData("\u82cf\u51a0")]
    [InlineData("\u65e5\u804c")]
    [InlineData("\u97e9\u804c")]
    [InlineData("\u6fb3\u8d85")]
    [InlineData("\u82f1\u7532")]
    [InlineData("\u8461\u7532")]
    [InlineData("\u745e\u58eb\u7532")]
    [InlineData("\u82cf\u8054\u8d5b\u676f")]
    [InlineData("\u82cf\u8db3\u603b\u676f")]
    [InlineData("\u82f1\u6311\u676f")]
    [InlineData("\u82f1\u5973\u676f")]
    [InlineData("\u571f\u676f")]
    [InlineData("\u65e5\u5929\u7687\u676f")]
    public void Blocked_OutOfScope(string name)
        => Assert.False(RecommendationLeagueScope.IsAllowed(name));

    [Fact]
    public void SuChaoAllowed_SuGuanBlocked()
    {
        Assert.True(RecommendationLeagueScope.IsAllowed("\u82cf\u8d85"));
        Assert.False(RecommendationLeagueScope.IsAllowed("\u82cf\u51a0"));
    }

    [Fact]
    public void FilterMilk_AllowsYiYiHeErYi()
    {
        var source = new[]
        {
            new MilkCuratedInput(JcPlayTypes.Jq, "\u8377\u4e59", false, 4m, null, null, 60m),
            new MilkCuratedInput(JcPlayTypes.Jq, "\u610f\u4e59", false, 4m, null, null, 60m),
        };
        var result = BoardCuratedDisplay.FilterMilk(source);
        Assert.Equal(2, result.Shown.Count);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "league");
    }

    [Fact]
    public void FilterBd_AllowsHeYiWhenOtherRulesPass()
    {
        var pick = new BdSpfPick
        {
            MatchNo = "1",
            LeagueName = "\u8377\u4e59",
            Handicap = 0m,
            HandicapModelProb = 40m,
            HandicapMarketProb = 38m,
            HandicapProbability = 55m
        };
        Assert.Single(BoardCuratedDisplay.FilterBdSteady(new[] { pick }).Shown);
    }
}