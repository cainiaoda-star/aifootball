using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>出票开关实时样本展示 + 硬门禁（2026-12-17）。无库。</summary>
public class BdTicketSwitchLiveTests
{
    public BdTicketSwitchLiveTests()
    {
        BdTicketSwitch.ResetForTests();
        BdTicketAcceptance.ReplaceEvidence(BdTicketAcceptance.WinSev25Data_20261214);
    }

    [Fact]
    public void FrozenEvidence_Still69_AndNotPassed()
    {
        Assert.Equal(69, BdTicketAcceptance.Current.DualProbSettledSamples);
        Assert.False(BdTicketAcceptance.Current.Passed);
        Assert.False(BdTicketSwitch.Enabled);
    }

    [Fact]
    public void StatusWithLive_ShowsLiveSampleCount_ButKeepsGateClosed()
    {
        var live = new BdDualProbLiveStats
        {
            DualProbSettledSamples = 77,
            Hits = 40,
            HitsWithOpeningSp = 40
        };
        var status = BdTicketSwitch.StatusWithLive(live);
        Assert.Equal(77, status.DualProbSettledSamples);
        Assert.True(status.LiveStats);
        Assert.Equal(1m, status.OpeningSpCoverageRatio);
        Assert.False(status.AcceptancePassed);
        Assert.False(status.Enabled);
        Assert.Contains("77", status.BlockReason);
        Assert.Contains("200", status.BlockReason);
    }

    [Fact]
    public void StatusWithLive_EvenAt200_DoesNotAutoEnable()
    {
        var live = new BdDualProbLiveStats
        {
            DualProbSettledSamples = 200,
            Hits = 100,
            HitsWithOpeningSp = 95
        };
        var status = BdTicketSwitch.StatusWithLive(live);
        Assert.Equal(200, status.DualProbSettledSamples);
        Assert.False(status.AcceptancePassed);
        Assert.False(status.Enabled);
        Assert.False(BdTicketSwitch.TryEnable(out var reason));
        Assert.False(string.IsNullOrEmpty(reason));
        Assert.False(BdTicketSwitch.Enabled);
    }

    [Fact]
    public void StatusWithoutLive_FallsBackToFrozenEvidence()
    {
        var status = BdTicketSwitch.StatusWithLive(null);
        Assert.Equal(69, status.DualProbSettledSamples);
        Assert.False(status.LiveStats);
        Assert.Null(status.OpeningSpCoverageRatio);
    }
}
