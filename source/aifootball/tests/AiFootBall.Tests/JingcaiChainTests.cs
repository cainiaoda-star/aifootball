using AiFootBall.Core.Models;
using AiFootBall.Core.Models.Candidate;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public class JingcaiChainTests
{
    [Fact]
    public void Three_chains_are_jingcai_and_leave_beidan_health_and_database_tests_out()
    {
        Assert.Equal(3, JingcaiOfficialChain.All.Length);
        Assert.Equal("竞彩大奶", JingcaiOfficialChain.Milk.Name);
        Assert.Contains("BF", JingcaiOfficialChain.Milk.Plays, StringComparison.Ordinal);
        Assert.Contains("JQ", JingcaiOfficialChain.Milk.Plays, StringComparison.Ordinal);
        Assert.Equal("竞彩胜平负", JingcaiOfficialChain.Spf.Name);
        Assert.Equal("竞彩让球胜平负", JingcaiOfficialChain.Nspf.Name);
        Assert.Contains("Handicap", JingcaiOfficialChain.Nspf.Settle, StringComparison.Ordinal);
        foreach (var chain in JingcaiOfficialChain.All)
        {
            Assert.DoesNotContain("/api/bd/", chain.Save, StringComparison.Ordinal);
            Assert.DoesNotContain("/api/health", chain.Read, StringComparison.Ordinal);
            Assert.DoesNotContain("FitTrace", chain.Settle, StringComparison.Ordinal);
            Assert.DoesNotContain("StakeLimit", chain.Save, StringComparison.Ordinal);
        }
        Assert.Contains("GET /api/health", JingcaiOfficialChain.NotThisRound);
        Assert.Contains("FitTraceDbTests", JingcaiOfficialChain.NotThisRound);
        Assert.Contains("POST /api/bd/spf-picks", JingcaiOfficialChain.NotThisRound);
        Assert.Equal("official-save-does-not-read-stake-limits", JingcaiOfficialChain.SaveFundCoupling);
        Assert.False(CandidateTickets.Enabled);
    }

    [Fact]
    public void Probe_selects_four_jingcai_plays_and_does_not_open_the_candidate()
    {
        var decision = JingcaiChainProbe.Decide();
        Assert.False(decision.CandidateEnabled);
        Assert.False(string.IsNullOrEmpty(decision.Spf.Option));
        Assert.False(string.IsNullOrEmpty(decision.Nspf.Option));
        Assert.False(string.IsNullOrEmpty(decision.Bf.Option));
        Assert.False(string.IsNullOrEmpty(decision.Jq.Option));
        Assert.Equal(-1m, decision.Nspf.Handicap);
        Assert.DoesNotContain("BQ", new[] { decision.Spf.Play, decision.Nspf.Play, decision.Bf.Play, decision.Jq.Play });
    }

    [Fact]
    public void Proposed_database_stays_closed_until_the_same_name_is_authorized()
    {
        Assert.Equal("AiFootBall_Accept_20261121v10", AcceptDatabase.Proposed);
        Assert.True(AcceptDatabase.Forbidden("AiFootBall_Accept_20261120v9"));
        Assert.True(AcceptDatabase.Forbidden("AiFootBall_Accept_20261120v8"));
        Assert.True(AcceptDatabase.Forbidden("AiFootBall_Accept_20261120v7"));
        Assert.True(AcceptDatabase.Forbidden("AiFootBall_Accept_20261120v6"));
        Assert.True(AcceptDatabase.Forbidden("AiFootBall_Accept_20261120v5"));
        Assert.True(AcceptDatabase.Forbidden("AiFootBall_Accept_20261120v4"));
        Assert.True(AcceptDatabase.Forbidden("AiFootBall_Accept_20261120v3"));
        Assert.True(AcceptDatabase.Forbidden("AiFootBall_Accept_20261119v2"));
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_AUTHORIZED")))
            Assert.False(AcceptDatabase.Authorized(AcceptDatabase.Proposed));
    }

    [Fact]
    public void Frozen_clock_keeps_the_decision_before_kickoff()
    {
        var sales = new DateTime(2026, 11, 20);
        var clock = JingcaiOfficialSave.Frozen(sales);
        Assert.Equal("clock-ok", JingcaiOfficialSave.ClockStatus(clock.DecisionAt, clock.Kickoff, clock.SettleAt));
        Assert.True(clock.DecisionAt < clock.Kickoff);
        Assert.True(clock.SettleAt >= clock.Kickoff);
        Assert.Equal(new DateTime(2026, 11, 21, 3, 30, 0), clock.Kickoff);
        Assert.Equal("blocked:decision-after-kickoff", JingcaiOfficialSave.ClockStatus(sales.AddHours(10), sales.AddHours(3.5), sales.AddHours(12)));
    }

    [Fact]
    public void Prepared_save_refuses_the_public_path_and_names_model_ev()
    {
        var ready = Ready();
        var prepared = JingcaiOfficialSave.Prepare(ready, "model");
        Assert.Equal("ready", prepared.Status);
        Assert.NotNull(prepared.Recommendation);
        Assert.Equal(4, prepared.Milk.Count);
        var spfMilk = prepared.Milk.Single(x => x.PlayType == "SPF");
        var nspfMilk = prepared.Milk.Single(x => x.PlayType == "NSPF");
        Assert.NotEqual(spfMilk.ModelProbability, nspfMilk.ModelProbability);
        Assert.Contains("k=-1", nspfMilk.DivergenceNote, StringComparison.Ordinal);
        Assert.Contains("k=absent", spfMilk.DivergenceNote, StringComparison.Ordinal);
        Assert.Equal(JingcaiOfficialSave.ModelEvName, "modelEv=p_model*odds-1");
        var bfMilk = prepared.Milk.Single(x => x.PlayType == "BF");
        Assert.Equal(bfMilk.Ev, JingcaiOfficialSave.ModelEv(ready.Lines.First(x => x.Play == "BF").Probability, bfMilk.Odds));
        Assert.True(prepared.Recommendation!.Confidence is > 0m and <= 1m);
        Assert.Equal(bfMilk.ModelProbability, (decimal)ready.Lines.First(x => x.Play == "BF").Probability * 100m);
        Assert.Equal(-1m, prepared.Recommendation.Handicap);
        Assert.Equal("blocked:public-save-closed", JingcaiOfficialSave.Gate(ready with { IsolateWhitelist = false }));
        Assert.Equal("blocked:candidate-enabled", JingcaiOfficialSave.Gate(ready with { CandidateEnabled = true }));
        Assert.Equal("blocked:collect-called", JingcaiOfficialSave.Gate(ready with { CollectCalled = true }));
        Assert.Equal("empty-board", JingcaiOfficialSave.Gate(ready with { Lines = Array.Empty<JingcaiOfficialSave.Line>() }));
        Assert.Equal("no-qualified-input", JingcaiOfficialSave.Gate(ready with { Lines = ready.Lines.Select(x => x with { Option = "" }).ToArray() }));
        Assert.Equal("blocked:handicap-missing", JingcaiOfficialSave.Gate(ready with
        {
            Lines = ready.Lines.Select(x => x.Play == "NSPF" ? x with { HasHandicap = false } : x).ToArray()
        }));
        Assert.Equal("blocked:duplicate-content", JingcaiOfficialSave.Gate(ready with
        {
            Lines = ready.Lines.Concat(new[] { ready.Lines[0] with { Option = "9" } }).ToArray()
        }));
        Assert.Equal("blocked:run-id-missing", JingcaiOfficialSave.Gate(ready with { RunId = "" }));
        Assert.Null(JingcaiOfficialSave.Prepare(ready with { IsolateWhitelist = false }, "model").Recommendation);
    }

    [Fact]
    public void Settlement_keeps_seven_plus_direction_handicap_sign_and_draw()
    {
        Assert.Equal("hit", CandidateTickets.Settle("JQ", "7", 4, 3, null));
        Assert.Equal("hit", CandidateTickets.Settle("JQ", "7", 8, 0, null));
        Assert.Equal("miss", CandidateTickets.Settle("JQ", "7", 3, 3, null));
        Assert.Equal("hit", CandidateTickets.Settle("SPF", "3", 2, 0, null));
        Assert.Equal("miss", CandidateTickets.Settle("SPF", "0", 2, 0, null));
        Assert.Equal("hit", CandidateTickets.Settle("SPF", "1", 1, 1, null));
        Assert.Equal("hit", CandidateTickets.Settle("NSPF", "1", 1, 0, -1m));
        Assert.Equal("hit", CandidateTickets.Settle("NSPF", "3", 1, 0, 1m));
        Assert.Equal("miss", CandidateTickets.Settle("NSPF", "3", 1, 0, -1m));
        Assert.Equal("void:half-full-joint-missing", CandidateTickets.Settle("BQ", "33", 1, 0, null));
    }

    static JingcaiOfficialSave.Input Ready()
    {
        var sales = new DateTime(2026, 11, 20);
        var clock = JingcaiOfficialSave.Frozen(sales);
        var decision = JingcaiChainProbe.Decide();
        JingcaiOfficialSave.Line Of(JingcaiChainProbe.Chosen chosen, bool official) => new(
            chosen.Play, chosen.Option, chosen.Odds, chosen.Probability, official, chosen.Handicap);
        return new JingcaiOfficialSave.Input(
            sales, clock.DecisionAt, clock.Kickoff, clock.SettleAt, "isolate-chain-20261120",
            JingcaiChainProbe.MatchId, JingcaiChainProbe.MatchNo,
            false, true, false,
            new[] { Of(decision.Spf, false), Of(decision.Nspf, true), Of(decision.Bf, false), Of(decision.Jq, false) });
    }

    [Fact]
    public void Missing_time_or_official_handicap_is_refused_and_0230_cutoff_replays()
    {
        var kick = new DateTime(2026, 11, 8, 2, 30, 0);
        var cutoff = DecisionDelivery.TrainingCutoff(kick);
        Assert.Equal("2026-11-07 23:59:59.9999999", cutoff.ToString("yyyy-MM-dd HH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(new DateTime(2026, 11, 7, 18, 30, 0, DateTimeKind.Utc), DecisionDelivery.ShanghaiToUtc(kick));
        var odds = "7\tNSPF\t3\t2.000\n7\tNSPF\t1\t3.000\n7\tNSPF\t0\t4.000\n";
        var history = "7\t德甲\t主\t客\t2026-11-08 02:30:00\t1\t0\n";
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["runId"] = DecisionDelivery.DecisionRunId,
            ["play"] = "NSPF",
            ["matchId"] = "7",
            ["asOf"] = "2026-11-08 00:00:00",
            ["handicap"] = "-1.000",
            ["trainCutoff"] = cutoff.ToString("yyyy-MM-dd HH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture),
            ["oddsSnapshot"] = "3=2.000;1=3.000;0=4.000"
        };
        Assert.Equal("blocked:time-missing", DecisionDelivery.Bind(fields,
            "7\t2026-11-08 02:30:00\t1\t0\tNSPF\t\t-1\t\teligible\n", odds, history));
        Assert.Equal("blocked:handicap-missing", DecisionDelivery.Bind(fields,
            "7\t2026-11-08 02:30:00\t1\t0\tNSPF\t2026-11-08 00:00:00\t\t\teligible\n", odds, history));
        Assert.Equal("blocked:source-row-duplicate", DecisionDelivery.Bind(fields,
            "7\t2026-11-08 02:30:00\t1\t0\tNSPF\t2026-11-08 00:00:00\t-1\t\teligible\n"
            + "7\t2026-11-08 02:30:00\t1\t0\tNSPF\t2026-11-08 00:00:00\t-1\t\teligible\n", odds, history));
        Assert.Null(DecisionDelivery.Bind(fields,
            "7\t2026-11-08 02:30:00\t1\t0\tNSPF\t2026-11-08 00:00:00\t-1\t\teligible\n", odds, history));
    }
}
