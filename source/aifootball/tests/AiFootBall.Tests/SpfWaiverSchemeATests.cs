using AiFootBall.Core.Models;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public sealed class SpfWaiverSchemeATests
{
    private static readonly DateTime Fresh = new(2026, 12, 21, 8, 40, 0);

    private static List<string> FullKeys()
        => JcPlayDomain.Plays
            .SelectMany(p => JcPlayDomain.Of(p)!.Select(c => $"{p}|{c}"))
            .ToList();

    private static List<string> KeysWithoutSpf()
        => FullKeys().Where(k => !k.StartsWith("SPF|", StringComparison.Ordinal)).ToList();

    private static MilkSourceMatch Src(long id, IEnumerable<string> keys) =>
        new()
        {
            MatchId = id,
            MatchNo = "\u5468\u4e00002",
            LeagueName = "\u8461\u8d85",
            HomeTeam = "HomeA",
            AwayTeam = "AwayB",
            MatchTime = Fresh.AddHours(12),
            SalesDate = Fresh.Date,
            LastSampleAt = Fresh.AddMinutes(-2),
            OptionKeys = keys.ToList()
        };

    private static MilkInputMatch InputForKeys(long id, IReadOnlyList<string> keys, string? waiver = null)
    {
        var options = keys.Select(k =>
        {
            var bar = k.IndexOf('|');
            return new MilkInputOption { PlayType = k[..bar], OptionCode = k[(bar + 1)..], Odds = 2m };
        }).ToList();
        return new MilkInputMatch
        {
            MatchId = id,
            MatchNo = "\u5468\u4e00002",
            Options = options,
            BookWaiverEvidence = waiver
        };
    }

    [Fact]
    public void WholeSpfMissing_OtherFourComplete_QualifiesForWaiver()
    {
        var keys = KeysWithoutSpf();
        Assert.True(JcPlayDomain.QualifiesForSpfWholePlayWaiver(keys));
        Assert.False(JcPlayDomain.ShouldParkIncompleteBook(keys));
    }

    [Fact]
    public void PartialSpfMissing_StillParks()
    {
        var keys = KeysWithoutSpf();
        keys.Add("SPF|3");
        Assert.False(JcPlayDomain.QualifiesForSpfWholePlayWaiver(keys));
        Assert.True(JcPlayDomain.ShouldParkIncompleteBook(keys));
    }

    [Fact]
    public void JqMissing_WithOrWithoutSpf_StillParks()
    {
        var keys = FullKeys();
        keys.Remove("JQ|7");
        Assert.True(JcPlayDomain.ShouldParkIncompleteBook(keys));

        var noSpf = KeysWithoutSpf();
        noSpf.Remove("JQ|3");
        Assert.False(JcPlayDomain.QualifiesForSpfWholePlayWaiver(noSpf));
        Assert.True(JcPlayDomain.ShouldParkIncompleteBook(noSpf));
    }

    [Fact]
    public void ParkIncompleteBooks_Waiver_KeepsJqSnapshotsAndMarksInput()
    {
        var keys = KeysWithoutSpf();
        var source = new[] { Src(1438258, keys) };
        var build = new MilkBuildResult
        {
            Inputs = { new MilkInputMatch { MatchId = 1438258, MatchNo = "\u5468\u4e00002" } },
            ProbSnapshots =
            {
                new MilkProbSnapshot { MatchId = 1438258, PlayType = JcPlayTypes.Jq, OptionCode = "3" },
                new MilkProbSnapshot { MatchId = 1438258, PlayType = JcPlayTypes.Jq, OptionCode = "7" }
            },
            Picks = { new MilkPick { MatchId = 1438258, PlayType = JcPlayTypes.Jq, OptionCode = "3", Odds = 3.9m } }
        };

        MilkSourceSlate.ParkIncompleteBooks(build, source);

        Assert.Equal(2, build.ProbSnapshots.Count);
        Assert.Single(build.Inputs);
        Assert.Equal(JcPlayDomain.SpfWaiverEvidence, build.Inputs[0].BookWaiverEvidence);
        Assert.Empty(build.Rejections);
        Assert.False(build.Picks[0].JcSpfBooked);
    }

    [Fact]
    public void ParkIncompleteBooks_PartialSpf_RemovesSnapshots()
    {
        var keys = KeysWithoutSpf();
        keys.Add("SPF|3");
        var source = new[] { Src(2, keys) };
        var build = new MilkBuildResult
        {
            Inputs = { new MilkInputMatch { MatchId = 2 } },
            ProbSnapshots = { new MilkProbSnapshot { MatchId = 2, PlayType = JcPlayTypes.Jq, OptionCode = "2" } },
            Picks = { new MilkPick { MatchId = 2, PlayType = JcPlayTypes.Jq, OptionCode = "2" } }
        };

        MilkSourceSlate.ParkIncompleteBooks(build, source);

        Assert.Empty(build.ProbSnapshots);
        Assert.Empty(build.Inputs);
        Assert.Empty(build.Picks);
        Assert.Equal(MilkInputRejection.ReasonIncompleteOdds, Assert.Single(build.Rejections).Reason);
    }

    [Fact]
    public void Verify_WaivedComputedMatch_DoesNotBlockOnSpfGap()
    {
        var keys = KeysWithoutSpf();
        var report = MilkSourceSlate.Verify(
            new[] { Src(1438258, keys) },
            new[] { InputForKeys(1438258, keys, JcPlayDomain.SpfWaiverEvidence) },
            Array.Empty<MilkInputRejection>(),
            Fresh);

        Assert.True(report.Ok, report.Detail);
        Assert.DoesNotContain(report.Issues, i => i.Kind == "source-option-gap" && i.Key.Contains("SPF"));
    }

    [Fact]
    public void Curated_IncludesNoSpfJq_CompetesOnSameRules()
    {
        var withSpf = new MilkCuratedInput(JcPlayTypes.Jq, "\u82f1\u8d85", false, 4m, null, null, 50m, true, false);
        var noSpf = new MilkCuratedInput(JcPlayTypes.Jq, "\u82f1\u8d85", false, 4m, null, null, 99m, false, false);
        var result = BoardCuratedDisplay.FilterMilk(new[] { noSpf, withSpf });
        Assert.Equal(2, result.Shown.Count);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "no-spf");
    }

    [Fact]
    public void FullBook_WithSpf_StillParksWhenBfMissing()
    {
        var keys = FullKeys();
        keys.Remove("BF|1:0");
        Assert.True(JcPlayDomain.ShouldParkIncompleteBook(keys));
    }

    [Fact]
    public void Match1438258_Replay_BuildParkCurated_EndToEnd()
    {
        const long mid = 1438258;
        var rec = new MatchRecommendation
        {
            Board = Boards.Jc,
            MatchId = mid,
            MatchNo = "\u5468\u4e00002",
            LeagueName = "\u8461\u8d85",
            HomeTeam = "RioAve",
            AwayTeam = "Benfica",
            MatchTime = Fresh.AddHours(12),
            Handicap = 2m
        };

        var points = RioAveBenficaPoints(mid);
        var odds = new Dictionary<long, List<JcOddsHistoryPoint>> { [mid] = points };
        var build = MilkPickEngine.BuildDetailed(new[] { rec }, odds, TestModel());

        Assert.NotEmpty(build.ProbSnapshots.Where(s => s.MatchId == mid && s.PlayType == JcPlayTypes.Jq));
        Assert.True(build.ProbSnapshots.Where(s => s.MatchId == mid && s.PlayType == JcPlayTypes.Jq)
            .All(s => s.ModelPctPure is > 0m));

        var source = new[] { Src(mid, KeysFromPoints(points)) };
        MilkSourceSlate.ParkIncompleteBooks(build, source);

        Assert.NotEmpty(build.ProbSnapshots.Where(s => s.MatchId == mid && s.PlayType == JcPlayTypes.Jq));
        Assert.Equal(JcPlayDomain.SpfWaiverEvidence,
            build.Inputs.First(i => i.MatchId == mid).BookWaiverEvidence);

        var jqPicks = build.Picks.Where(p => p.MatchId == mid && p.PlayType == JcPlayTypes.Jq).ToList();
        Assert.NotEmpty(jqPicks);
        Assert.All(jqPicks, p => Assert.False(p.JcSpfBooked));

        var curated = BoardCuratedDisplay.FilterMilkPicks(jqPicks);
        Assert.NotEmpty(curated.Shown);
        Assert.DoesNotContain(curated.Excluded, e => e.ReasonCode == "no-spf");
        Assert.All(curated.Shown, p => Assert.False(p.JcSpfBooked));
    }

    private static List<string> KeysFromPoints(IEnumerable<JcOddsHistoryPoint> points)
        => points
            .Where(p => p.Odds > 1m)
            .Select(p => $"{p.PlayType}|{p.OptionCode}")
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static List<JcOddsHistoryPoint> RioAveBenficaPoints(long mid)
    {
        var list = new List<JcOddsHistoryPoint>();
        void Add(string play, string code, decimal odds) => list.Add(new JcOddsHistoryPoint
        {
            MatchId = mid, PlayType = play, OptionCode = code, OptionName = code, Odds = odds
        });

        foreach (var code in JcPlayDomain.Jq)
        {
            var odds = code switch
            {
                "0" => 45m, "1" => 13m, "2" => 6.7m, "3" => 3.9m, "4" => 3.9m,
                "5" => 5.0m, "6" => 7.2m, "7" => 6.5m, _ => 10m
            };
            Add(JcPlayTypes.Jq, code, odds);
        }

        Add(JcPlayTypes.Nspf, "3", 3.67m);
        Add(JcPlayTypes.Nspf, "1", 3.63m);
        Add(JcPlayTypes.Nspf, "0", 1.69m);

        foreach (var code in JcPlayDomain.Bf)
            Add(JcPlayTypes.Bf, code, code.Contains('\u5176') ? 5.5m : 8m);

        foreach (var code in JcPlayDomain.Bq)
            Add(JcPlayTypes.Bq, code, 12m);

        return list;
    }

    private static ScorelineModel TestModel()
    {
        var samples = new List<ScoreSample>();
        for (var i = 0; i < 30; i++)
        {
            samples.Add(new ScoreSample
            {
                LeagueName = "\u8461\u8d85", HomeTeam = "RioAve", AwayTeam = "Opp" + i,
                HomeScore = 1, AwayScore = 2
            });
            samples.Add(new ScoreSample
            {
                LeagueName = "\u8461\u8d85", HomeTeam = "Benfica", AwayTeam = "Opp" + i,
                HomeScore = 3, AwayScore = 0
            });
        }
        return ScorelineModel.Fit(samples);
    }
}