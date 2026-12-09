using AiFootBall.Core.Models;
using AiFootBall.Data;
using Xunit;

namespace AiFootBall.Tests;

public class TeamHistoryProbeTests
{
    private static readonly (string Name, int N)[] Fixture =
    {
        ("维多利亚", 4),
        ("巴甘蒂诺", 4),
        ("布拉干蒂诺RB青年队", 2),
        ("布拉干蒂诺女足", 2),
        ("布拉干萨", 2)
    };

    [Fact]
    public void Youth_Pattern_Finds_Two_And_Does_Not_Merge_Into_Senior()
    {
        Assert.Equal("布拉干蒂诺RB青年队", TeamAliases.Canonical("布拉干蒂诺RB青年队"));
        Assert.NotEqual(TeamNames.CoreKey("巴甘蒂诺"), TeamNames.CoreKey("布拉干蒂诺RB青年队"));

        var youthPatterns = TeamHistoryProbe.LikePatterns("布拉干蒂诺RB青年队");
        Assert.Contains(youthPatterns, p => TeamHistoryProbe.Matches("布拉干蒂诺RB青年队", p));
        Assert.DoesNotContain(youthPatterns, p => TeamHistoryProbe.Matches("巴甘蒂诺", p) && p.Contains("巴甘蒂诺", StringComparison.Ordinal));

        Assert.Equal(4, TeamHistoryProbe.Count("维多利亚", Fixture));
        Assert.Equal(4, TeamHistoryProbe.Count("布拉干蒂诺RB", Fixture));
        Assert.Equal(4, TeamHistoryProbe.Count("巴甘蒂诺", Fixture));
        Assert.Equal(2, TeamHistoryProbe.Count("布拉干蒂诺RB青年队", Fixture));
        Assert.Equal(2, TeamHistoryProbe.Count("布拉干蒂诺女足", Fixture));
        Assert.Equal(2, TeamHistoryProbe.Count("布拉干萨", Fixture));
    }

    [Fact]
    public void Existing_Aliases_Do_Not_Absorb_Reserve_Or_Other_Clubs()
    {
        var rows = new (string Name, int N)[]
        {
            ("大宫松鼠", 39),
            ("大宫松鼠青年队", 3),
            ("云达不莱梅", 58),
            ("云达不莱梅青年队", 52),
            ("不莱梅港", 48),
            ("谢菲尔德星期三", 74),
            ("谢周三U21", 31)
        };
        Assert.Equal(39, TeamHistoryProbe.Count("大宫松鼠RB", rows));
        Assert.Equal(58, TeamHistoryProbe.Count("不来梅", rows));
        Assert.Equal(52, TeamHistoryProbe.Count("云达不莱梅青年队", rows));
        Assert.Equal(74, TeamHistoryProbe.Count("谢周三", rows));
        Assert.Equal(31, TeamHistoryProbe.Count("谢周三U21", rows));
        Assert.Equal(0, TeamHistoryProbe.Count("不来梅", new[] { ("不莱梅港", 48) }));
    }
}
