using AiFootBall.Core.Models;
using AiFootBall.SaveChain;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// A–F 合成场次的时钟边界。调用产品在售规则，不连接数据库。
/// </summary>
public class SlateClockTests
{
    [Theory]
    [InlineData(16, 0, true)]
    [InlineData(20, 46, true)]
    [InlineData(21, 27, true)]
    [InlineData(21, 59, false)]
    [InlineData(22, 22, false)]
    [InlineData(23, 50, false)]
    public void Wednesday_Four_Hour_Kick_Stops_Being_Sellable_After_Close(int hour, int minute, bool sellable)
    {
        var clock = new DateTime(2026, 11, 18, hour, minute, hour == 22 ? 47 : 0);
        Assert.Equal(sellable, AnySellable(clock, clock.AddHours(4)));
    }

    [Fact]
    public void Before_Twenty_And_Before_Close_Keep_The_Four_Hour_Kick()
    {
        AssertKeepsOffset(new DateTime(2026, 11, 18, 16, 0, 0));
        AssertKeepsOffset(new DateTime(2026, 11, 18, 20, 46, 0));
        var at2127 = new DateTime(2026, 11, 18, 21, 27, 0);
        var slate = AssertKeepsOffset(at2127);
        Assert.Equal(new DateTime(2026, 11, 18), slate.Sales.Date);
        Assert.Equal(new DateTime(2026, 11, 19, 1, 27, 0), slate.Kick);
        Assert.NotEqual(slate.Sales.Date, slate.Kick.Date);
    }

    [Fact]
    public void After_Weekday_Close_Around_Twenty_Two_And_Midnight_Still_Makes_A_Sellable_Slate()
    {
        AssertMovesPastOffset(new DateTime(2026, 11, 18, 21, 59, 0));
        var at2222 = AssertMovesPastOffset(new DateTime(2026, 11, 18, 22, 22, 47));
        Assert.NotEqual(at2222.Sales.Date, at2222.Kick.Date);
        AssertMovesPastOffset(new DateTime(2026, 11, 18, 23, 50, 0));
        var afterMidnight = AssertMovesPastOffset(new DateTime(2026, 11, 19, 0, 10, 0));
        Assert.NotEqual(afterMidnight.Sales.Date, afterMidnight.Kick.Date);
    }

    [Fact]
    public void Weekend_Close_Uses_The_Later_Stop_Then_Moves_The_Kick()
    {
        AssertKeepsOffset(new DateTime(2026, 11, 21, 22, 30, 0));
        var after = AssertMovesPastOffset(new DateTime(2026, 11, 22, 23, 10, 0));
        Assert.Equal(after.Sales.Date, after.Kick.Date);
    }

    [Fact]
    public void Same_Evening_Kick_Can_Share_The_Sales_Date()
    {
        var slate = AssertKeepsOffset(new DateTime(2026, 11, 18, 16, 0, 0));
        Assert.Equal(slate.Sales.Date, slate.Kick.Date);
    }

    private static SaveChainRunner.Slate AssertKeepsOffset(DateTime clock)
    {
        var slate = SaveChainRunner.ChooseSlate(clock);
        AssertSlate(clock, slate);
        Assert.Equal(clock.AddHours(4), slate.Kick);
        return slate;
    }

    private static SaveChainRunner.Slate AssertMovesPastOffset(DateTime clock)
    {
        Assert.False(AnySellable(clock, clock.AddHours(4)));
        var slate = SaveChainRunner.ChooseSlate(clock);
        AssertSlate(clock, slate);
        Assert.NotEqual(clock.AddHours(4), slate.Kick);
        return slate;
    }

    private static void AssertSlate(DateTime clock, SaveChainRunner.Slate slate)
    {
        Assert.True(slate.Kick > clock);
        Assert.True(RecommendationSelection.JcSaleHours.Sellable(slate.Prefix + "001", slate.Kick, clock));
        Assert.Equal(
            SteadyPickRules.SalesDate(slate.Prefix + "001", slate.Kick, clock.Date),
            slate.Sales);
    }

    private static bool AnySellable(DateTime clock, DateTime kick)
    {
        foreach (var name in SaveChainRunner.IssueNames)
        {
            if (RecommendationSelection.JcSaleHours.Sellable(name + "001", kick, clock))
                return true;
        }
        return false;
    }
}
