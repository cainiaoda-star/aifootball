using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public sealed class RecommendationLeagueScopeTests
{
    [Theory]
    [InlineData("英超")]
    [InlineData("英冠")]
    [InlineData("德甲")]
    [InlineData("德乙")]
    [InlineData("法甲")]
    [InlineData("法乙")]
    [InlineData("意甲")]
    [InlineData("意乙")]
    [InlineData("西甲")]
    [InlineData("西乙")]
    [InlineData("荷甲")]
    [InlineData("荷乙")]
    [InlineData("瑞典超")]
    [InlineData("巴甲")]
    [InlineData("挪超")]
    [InlineData("葡超")]
    [InlineData("比甲")]
    [InlineData("苏超")]
    [InlineData("丹超")]
    [InlineData("瑞士超")]
    [InlineData("奥甲")]
    public void Allowed_TwentyOneLeagues(string name)
        => Assert.True(RecommendationLeagueScope.IsAllowed(name));

    [Theory]
    [InlineData("巴西甲")]
    [InlineData("巴甲")]
    [InlineData("瑞超")]
    [InlineData("瑞典超")]
    public void Allowed_LeagueAliases(string name)
        => Assert.True(RecommendationLeagueScope.IsAllowed(name));

    [Theory]
    [InlineData("英联杯")]
    [InlineData("英足总杯")]
    [InlineData("社区盾")]
    [InlineData("德国杯")]
    [InlineData("德超杯")]
    [InlineData("法国杯")]
    [InlineData("法超杯")]
    [InlineData("西班牙杯")]
    [InlineData("西超杯")]
    [InlineData("意杯")]
    [InlineData("意超杯")]
    [InlineData("英联赛杯")]
    [InlineData("国王杯")]
    [InlineData("意大利杯")]
    public void Allowed_BigFiveCups(string name)
        => Assert.True(RecommendationLeagueScope.IsAllowed(name));

    [Theory]
    [InlineData("希腊超")]
    [InlineData("希腊杯")]
    [InlineData("苏冠")]
    [InlineData("日职")]
    [InlineData("韩职")]
    [InlineData("澳超")]
    [InlineData("英甲")]
    [InlineData("葡甲")]
    [InlineData("瑞士甲")]
    [InlineData("苏联赛杯")]
    [InlineData("苏足总杯")]
    [InlineData("英挑杯")]
    [InlineData("英女杯")]
    [InlineData("土杯")]
    [InlineData("日天皇杯")]
    public void Blocked_OutOfScope(string name)
        => Assert.False(RecommendationLeagueScope.IsAllowed(name));

    [Fact]
    public void SuChaoAllowed_SuGuanBlocked()
    {
        Assert.True(RecommendationLeagueScope.IsAllowed("苏超"));
        Assert.False(RecommendationLeagueScope.IsAllowed("苏冠"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blocked_EmptyLeagueNameForRecommendation(string? league)
    {
        Assert.False(RecommendationLeagueScope.IsAllowed(league));
        Assert.True(RecommendationLeagueScope.IsBlockedForRecommendation(league));
        var input = new MilkCuratedInput(JcPlayTypes.Jq, league, false, 4m, null, null, 60m);
        var result = BoardCuratedDisplay.FilterMilk(new[] { input });
        Assert.Empty(result.Shown);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "league");
    }

    [Fact]
    public void FilterMilk_AllowsYiYiHeErYi()
    {
        var source = new[]
        {
            new MilkCuratedInput(JcPlayTypes.Jq, "荷乙", false, 4m, null, null, 60m),
            new MilkCuratedInput(JcPlayTypes.Jq, "意乙", false, 4m, null, null, 60m),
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
            LeagueName = "荷乙",
            Handicap = 0m,
            HandicapModelProb = 40m,
            HandicapMarketProb = 38m,
            HandicapProbability = 55m
        };
        Assert.Single(BoardCuratedDisplay.FilterBdSteady(new[] { pick }).Shown);
    }
}