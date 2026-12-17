using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>必发/500.com 上游夜间降级窗口与熔断分钟（2026-12-17）。无网络。</summary>
public class TokenUpstreamGuardTests
{
    [Theory]
    [InlineData(22, true)]
    [InlineData(23, true)]
    [InlineData(0, true)]
    [InlineData(7, true)]
    [InlineData(8, false)]
    [InlineData(12, false)]
    [InlineData(21, false)]
    public void NightWindow_22to08(int hour, bool expected)
    {
        var t = new DateTime(2026, 12, 17, hour, 30, 0);
        Assert.Equal(expected, TokenUpstreamGuard.IsLikelyUpstreamDegradedWindow(t));
    }

    [Fact]
    public void Daytime_FirstCircuit_Is30Minutes()
    {
        var day = new DateTime(2026, 12, 17, 10, 0, 0);
        Assert.Equal(30, TokenUpstreamGuard.ComputeCircuitMinutes(1, day));
        Assert.Equal(60, TokenUpstreamGuard.ComputeCircuitMinutes(2, day));
        Assert.Equal(120, TokenUpstreamGuard.ComputeCircuitMinutes(3, day));
    }

    [Fact]
    public void NightWindow_ForcesMaxCircuit()
    {
        var night = new DateTime(2026, 12, 17, 23, 0, 0);
        Assert.Equal(120, TokenUpstreamGuard.ComputeCircuitMinutes(1, night));
        Assert.Equal(120, TokenUpstreamGuard.ComputeCircuitMinutes(2, night));
    }

    [Fact]
    public void FailureClassHint_NightIneffective()
    {
        var night = new DateTime(2026, 12, 18, 1, 0, 0);
        Assert.Equal(
            "likely-upstream-teo-captcha-night-window",
            TokenUpstreamGuard.FailureClassHint(night, refreshProvenIneffective: true));
        Assert.Equal(
            "refresh-proven-ineffective",
            TokenUpstreamGuard.FailureClassHint(new DateTime(2026, 12, 17, 15, 0, 0), true));
    }

    [Fact]
    public void RefreshProvenIneffective_StillWorks()
    {
        Assert.False(TokenRefresher.RefreshProvenIneffective(DateTime.MinValue, 100, 0, 30));
        Assert.True(TokenRefresher.RefreshProvenIneffective(
            new DateTime(2026, 12, 17, 22, 0, 0), 80, 40, 30));
    }
}
