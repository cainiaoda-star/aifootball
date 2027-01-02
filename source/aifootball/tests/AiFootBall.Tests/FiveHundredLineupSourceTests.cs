using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public sealed class FiveHundredLineupSourceTests
{
    private const string SampleHtml = @"
<!--预计阵容-->
<div class=""M_box starting"" id=""shuju-lineup"">
  <div class=""M_content"">
    <div class=""team_a"">
      <div class=""M_sub_title""><div class=""team_name"">阿森纳阵型:&nbsp;4-2-3-1</div></div>
      <table class=""pub_table"">
        <tr><th class=""th_one"">首发</th><th>替补</th></tr>
        <tr class=""shuju-lineup-starters"">
          <td class=""td_one"">
            <div class=""shuju-lineup-player"" data-player-id=""56925"">
              <span class=""td_sp3"">29</span>
              <span class=""shuju-lineup-details"">
                <span class=""shuju-lineup-name"" title=""凯·哈弗茨"">凯·哈弗茨</span>
                <span class=""shuju-lineup-position"">前锋</span>
              </span>
            </div>
          </td>
          <td>
            <div class=""shuju-lineup-player"" data-player-id=""60321"">
              <span class=""td_sp3"">14</span>
              <span class=""shuju-lineup-details"">
                <span class=""shuju-lineup-name"" title=""维克托·哲凯赖什"">维克托·哲凯赖什</span>
                <span class=""shuju-lineup-position"">前锋</span>
              </span>
            </div>
          </td>
        </tr>
        <tr class=""shuju-lineup-missing-title""><th colspan=""2"">伤停阵容</th></tr>
        <tr class=""shuju-lineup-missing""><td colspan=""2"" class=""shuju-lineup-missing-merged shuju-lineup-missing-empty"">&#26242;&#26080;&#20260;&#20572;&#20154;&#21592;</td></tr>
      </table>
    </div>
    <div class=""team_b"">
      <div class=""M_sub_title""><div class=""team_name"">伊普斯维奇阵型:&nbsp;4-4-2</div></div>
      <table class=""pub_table"">
        <tr><th class=""th_one"">首发</th><th>替补</th></tr>
        <tr class=""shuju-lineup-starters"">
          <td class=""td_one"">
            <div class=""shuju-lineup-player"" data-player-id=""36919"">
              <span class=""td_sp3"">29</span>
              <span class=""shuju-lineup-details"">
                <span class=""shuju-lineup-name"" title=""门将A"">门将A</span>
                <span class=""shuju-lineup-position"">守门员</span>
              </span>
            </div>
          </td>
          <td>&nbsp;</td>
        </tr>
        <tr class=""shuju-lineup-missing-title""><th colspan=""2"">伤停阵容</th></tr>
        <tr class=""shuju-lineup-missing"">
          <td>
            <div class=""shuju-lineup-player"" data-player-id=""99001"">
              <span class=""td_sp3"">7</span>
              <span class=""shuju-lineup-details"">
                <span class=""shuju-lineup-name"">主力边锋B</span>
                <span class=""shuju-lineup-position"">中场</span>
                <span class=""shuju-lineup-reason"">&#33181;&#30422;&#21463;&#20260;</span>
              </span>
            </div>
          </td>
          <td>&nbsp;</td>
        </tr>
      </table>
    </div>
  </div>
</div>
<!--下一模块-->";

    [Fact]
    public void Parse_ExtractsFormationsStartersSubsAndMissing_SkipsEmptyMissing()
    {
        var res = FiveHundredLineupSource.Parse(1420621, SampleHtml);
        Assert.True(res.Found);
        Assert.Equal("4-2-3-1", res.HomeFormation);
        Assert.Equal("4-4-2", res.AwayFormation);
        Assert.Equal(2, res.StarterCount);
        Assert.Equal(1, res.SubCount);
        Assert.Equal(1, res.MissingCount);

        var homeStarter = res.Players.Single(p => p.Side == 'H' && p.Role == "starter");
        Assert.Equal(56925, homeStarter.PlayerId);
        Assert.Equal("29", homeStarter.ShirtNo);
        Assert.Equal("凯·哈弗茨", homeStarter.PlayerName);
        Assert.Equal("前锋", homeStarter.Position);

        var awayMissing = res.Players.Single(p => p.Side == 'A' && p.Role == "missing");
        Assert.Equal(99001, awayMissing.PlayerId);
        Assert.Equal("主力边锋B", awayMissing.PlayerName);
        Assert.Equal("膝盖受伤", awayMissing.Reason);
    }

    [Fact]
    public void Parse_ReturnsNotFound_WhenLineupBlockMissing()
    {
        var res = FiveHundredLineupSource.Parse(1, "<html><body>empty</body></html>");
        Assert.False(res.Found);
        Assert.Empty(res.Players);
    }
}
