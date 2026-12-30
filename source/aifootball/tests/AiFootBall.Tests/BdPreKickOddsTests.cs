using AiFootBall.Core.Models;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public sealed class BdPreKickOddsTests
{
    private const string LiveRowHtml = """
            <table><tr class="vs_lines" value="{index:'157',scheduleDate:'261031',endTime:'2026-10-31 22:40',rangqiuNum:'-2',disabled:'no'}" fid="1421080">
            <td><span class="sp_w35 eng pjoz">1.20</span><span class="sp_w35 eng pjoz">5.99</span><span class="sp_w35 eng pjoz">10.35</span></td>
            <td class="h_br"><label><input type="checkbox" value="胜" /><span class="sp_value eng">9.55</span></label></td>
            <td class="h_br"><label><input type="checkbox" value="平" /><span class="sp_value eng">14.70</span></label></td>
            <td class="h_br"><label><input type="checkbox" value="负" /><span class="sp_value eng">1.20</span></label></td>
            </tr></table>
            """;

    [Fact]
    public void ParseBdSpfSnapshots_StoresThreeSpValues_NotPjoz()
    {
        var cap = new DateTime(2026, 10, 31, 20, 15, 42);
        var snaps = BettingCardSource.ParseBdSpfSnapshots(LiveRowHtml, cap);
        Assert.Single(snaps);
        var s = snaps[0];
        Assert.Equal((1421080L, "157", -2m), (s.MatchId, s.MatchNo, s.Handicap!.Value));
        Assert.Equal((9.55m, 14.70m, 1.20m), (s.SpHome, s.SpDraw, s.SpAway));
        Assert.Equal(new DateTime(2026, 10, 31, 20, 15, 0), s.CapturedAt);
        Assert.Equal(new DateTime(2026, 10, 31, 22, 40, 0), s.EndTime);
        Assert.NotEqual(1.20m, s.SpDraw);
        Assert.NotEqual(5.99m, s.SpDraw);
    }

    [Fact]
    public void ShouldPersist_RejectsPostKickoffSnapshot()
    {
        var kickoff = new DateTime(2026, 10, 31, 22, 40, 0);
        var after = kickoff.AddMinutes(5);
        Assert.False(BdSpfOddsSnapshotRules.ShouldPersist(after, kickoff, 9.55m, 14.70m, 1.20m));
        Assert.True(BdSpfOddsSnapshotRules.ShouldPersist(kickoff.AddMinutes(-10), kickoff, 9.55m, 14.70m, 1.20m));
    }

    [Fact]
    public void ParseBdHistory_ResultSp_IsNotUsedAsPreMatchSpSnapshot()
    {
        const string settledHtml = """
            <table>
            <tr value="{index:'1',endTime:'2026-10-27 17:50',rangqiuNum:'0',disabled:'yes'}" fid="1473992">
            <td><span class="pjoz">2.27</span><span class="pjoz">3.31</span><span class="pjoz">2.88</span></td>
            <td><a class="red eng">0:1</a></td>
            <td><label><input value="负" /><span class="sp_value eng red">2.69</span></label></td>
            </tr></table>
            """;
        var rows = BettingCardSource.ParseBdHistory(settledHtml, 26108);
        Assert.Single(rows);
        Assert.Equal(2.69m, rows[0].ResultSp);

        var cap = new DateTime(2026, 10, 27, 16, 0, 0);
        var snaps = BettingCardSource.ParseBdSpfSnapshots(settledHtml, cap);
        Assert.Empty(snaps);
    }

    [Fact]
    public void IsAtOrBeforeSaleEnd_FlagsCutoffForValidation()
    {
        var end = new DateTime(2026, 10, 31, 22, 40, 0);
        Assert.True(BdSpfOddsSnapshotRules.IsAtOrBeforeSaleEnd(end.AddMinutes(-1), end));
        Assert.True(BdSpfOddsSnapshotRules.IsAtOrBeforeSaleEnd(end, end));
        Assert.False(BdSpfOddsSnapshotRules.IsAtOrBeforeSaleEnd(end.AddMinutes(1), end));
    }
}