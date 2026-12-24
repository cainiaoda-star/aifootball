using System.Globalization;
using System.Text.Json;
using AiFootBall.Core.Models;
using AiFootBall.Core.Models.Candidate;
using AiFootBall.Data;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public class JingcaiOfficialPathTests
{
    static readonly DateTime Sales = new(2026, 11, 20);

    [Fact]
    public void Three_entries_name_the_same_execute()
    {
        Assert.Contains("JingcaiOfficialSave.Execute", JingcaiOfficialChain.SharedSave, StringComparison.Ordinal);
        Assert.Contains("save-recommendations", JingcaiOfficialChain.SharedSave, StringComparison.Ordinal);
        Assert.Contains("/api/isolate/jingcai-chains", JingcaiOfficialChain.SharedSave, StringComparison.Ordinal);
        Assert.Equal(JingcaiOfficialChain.SharedSave, JingcaiOfficialChain.Milk.Save);
        Assert.Equal(JingcaiOfficialChain.SharedSave, JingcaiOfficialChain.Spf.Save);
        Assert.Equal(JingcaiOfficialChain.SharedSave, JingcaiOfficialChain.Nspf.Save);
        Assert.Equal("JingcaiOfficialSave.Select", JingcaiOfficialChain.Spf.Decision);
        Assert.False(CandidateTickets.Enabled);
    }

    [Fact]
    public void Selector_keeps_the_first_tie_and_skips_non_positive_ev()
    {
        var tie = JingcaiOfficialSave.Select(new[]
        {
            Quote("SPF", "3", 3m, 0.40),
            Quote("SPF", "1", 3m, 0.40),
            Quote("NSPF", "1", 3m, 0.40, true, -1m),
            Quote("BF", "胜其它", 20m, 0.20),
            Quote("BF", "1:0", 1.05m, 0.90),
            Quote("JQ", "7", 8m, 0.20),
            Quote("JQ", "1", 1.20m, 0.80)
        });
        Assert.Equal("3", One(tie, "SPF").Option);
        Assert.Equal("胜其它", One(tie, "BF").Option);
        Assert.Equal("7", One(tie, "JQ").Option);
        var goals = JingcaiOfficialSave.Select(new[]
        {
            Quote("JQ", "2", 8m, 0.90),
            Quote("JQ", "5", 3.20m, 0.40),
            Quote("JQ", "7", 15m, 0.20)
        });
        // 总进球 0–7 八档均为候选；正期望里取模型概率最高 → "2"（0.90），不再排除 2 球。
        Assert.Equal("2", One(goals, "JQ").Option);
        Assert.Equal(8m, One(goals, "JQ").Odds);
        Assert.Empty(JingcaiOfficialSave.Select(new[]
        {
            Quote("JQ", "5", 3.20m, 0.10),
            Quote("JQ", "7", 15m, 0.05)
        }));
        Assert.Equal(-1m, One(tie, "NSPF").Handicap);
        var none = JingcaiOfficialSave.Select(new[]
        {
            Quote("SPF", "3", 1.20m, 0.50),
            Quote("NSPF", "3", 1.20m, 0.50, true, 1m),
            Quote("BF", "1:0", 1.20m, 0.50),
            Quote("JQ", "2", 1.20m, 0.50)
        });
        Assert.Empty(none);
    }

    [Fact]
    public async Task Shared_path_saves_four_plays_and_refuses_the_public_adapter()
    {
        var board = new JingcaiMemoryBoard();
        var closed = await JingcaiOfficialSave.Execute(JingcaiOfficialSave.Public(Sales), JingcaiClosedBoard.Instance);
        Assert.Equal("blocked:public-save-closed", closed.Status);
        var text = await JingcaiOfficialSave.RunAcceptance(Sales, null, board, "model-under-test");
        Assert.Contains("spf=", text, StringComparison.Ordinal);
        Assert.Contains("candidate=off", text, StringComparison.Ordinal);
        Assert.Contains("modelEv=p_model*odds-1", text, StringComparison.Ordinal);
        Assert.Contains("evidence=retrospective-not-unseen", text, StringComparison.Ordinal);
        Assert.Contains("published=yes", text, StringComparison.Ordinal);
        var saved = await board.ReadAsync(Sales, "isolate-chain-20261120");
        Assert.Equal(4, saved.Rows.Count);
        Assert.True(saved.Published);
        var spf = saved.Rows.Single(r => r.Play == "SPF");
        Assert.Equal(JingcaiOfficialSave.ModelEv(spf.Probability, spf.Odds), spf.ModelEv);
        Assert.Equal(spf.ModelEv, spf.Ev);
        Assert.Equal("absent", spf.HandicapSource);
        var nspf = saved.Rows.Single(r => r.Play == "NSPF");
        Assert.Equal(-1m, nspf.Handicap);
        Assert.Equal("captured-at", nspf.HandicapSource);
        Assert.Equal(Sales, spf.SalesDate);
        Assert.Equal(new DateTime(2026, 11, 21, 3, 30, 0), spf.Kickoff);
        Assert.Equal("model-under-test", spf.ModelVersion);
        Assert.Equal("retrospective-not-unseen", spf.EvidenceId);
    }

    [Fact]
    public async Task Acceptance_cases_cover_duplicate_conflict_interrupt_empty_and_settle()
    {
        var board = new JingcaiMemoryBoard();
        Assert.Equal("blocked:public-save-closed", await JingcaiOfficialSave.RunAcceptance(Sales, "public", board, "m"));
        var duplicate = await JingcaiOfficialSave.RunAcceptance(Sales, "duplicate", board, "m");
        Assert.Contains("first=published", duplicate, StringComparison.Ordinal);
        Assert.Contains("second=idempotent", duplicate, StringComparison.Ordinal);
        Assert.Contains("rows=4", duplicate, StringComparison.Ordinal);
        var conflict = await JingcaiOfficialSave.RunAcceptance(Sales, "conflict", board, "m");
        Assert.Contains("second=blocked:duplicate-content", conflict, StringComparison.Ordinal);
        Assert.Contains("kept=", conflict, StringComparison.Ordinal);
        var interrupt = await JingcaiOfficialSave.RunAcceptance(Sales, "interrupt", board, "m");
        Assert.Contains("first=blocked:save-interrupted", interrupt, StringComparison.Ordinal);
        Assert.Contains("hiddenPublished=no", interrupt, StringComparison.Ordinal);
        Assert.Contains("second=published", interrupt, StringComparison.Ordinal);
        Assert.Contains("rows=4", interrupt, StringComparison.Ordinal);
        var empty = await JingcaiOfficialSave.RunAcceptance(Sales, "empty", board, "m");
        Assert.Contains("status=empty-board-success", empty, StringComparison.Ordinal);
        Assert.Contains("rows=0", empty, StringComparison.Ordinal);
        Assert.Contains("published=yes", empty, StringComparison.Ordinal);
        Assert.Equal("blocked:market-missing", await JingcaiOfficialSave.RunAcceptance(Sales, "missing-market", board, "m"));
        Assert.Equal("blocked:future-input", await JingcaiOfficialSave.RunAcceptance(Sales, "future", board, "m"));
        Assert.Equal("blocked:already-kicked-off", await JingcaiOfficialSave.RunAcceptance(Sales, "kicked-off", board, "m"));
        Assert.Equal("blocked:handicap-missing", await JingcaiOfficialSave.RunAcceptance(Sales, "missing-k", board, "m"));
        var cross = await JingcaiOfficialSave.RunAcceptance(Sales, "cross-day", board, "m");
        Assert.Contains("day1=4", cross, StringComparison.Ordinal);
        Assert.Contains("still=4", cross, StringComparison.Ordinal);
        var settle = await JingcaiOfficialSave.RunAcceptance(Sales, "settle", board, "m");
        Assert.Equal("divergence-note", Value(settle, "kSource"));
        Assert.Equal("-1", Value(settle, "readK"));
        foreach (var play in new[] { "SPF", "NSPF", "BF", "JQ" })
        {
            var face = Value(settle, "face" + play).Split('|');
            Assert.Equal(5, face.Length);
            Assert.Equal(face[3], face[2]);
            Assert.Equal("duplicate-settle:" + face[2], face[4]);
        }
        Assert.Equal("hit", Value(settle, "nspfDrawMinus"));
        Assert.Equal("miss", Value(settle, "nspfWinMinus"));
        Assert.Equal("miss", Value(settle, "nspfLoseMinus"));
        Assert.Equal("hit", Value(settle, "nspfWinPlus"));
        Assert.Equal("miss", Value(settle, "nspfDrawPlus"));
        Assert.Equal("hit", Value(settle, "nspfLosePlus"));
    }

    [Fact]
    public async Task Concurrent_same_content_keeps_one_board_and_a_pre_write_fault_keeps_none()
    {
        var board = new JingcaiMemoryBoard();
        var input = JingcaiOfficialSave.Acceptance(Sales, JingcaiChainProbe.Quotes(), "isolate-chain-race", "m");
        var tasks = Enumerable.Range(0, 8).Select(_ => JingcaiOfficialSave.Execute(input, board)).ToArray();
        var results = await Task.WhenAll(tasks);
        var view = await board.ReadAsync(Sales, "isolate-chain-race");
        Assert.True(view.Published);
        Assert.Equal(4, view.Rows.Count);
        Assert.Equal(1, results.Count(r => r.Status == "published"));
        Assert.Equal(7, results.Count(r => r.Status == "idempotent"));

        var faulted = new JingcaiMemoryBoard();
        var blocked = JingcaiOfficialSave.Acceptance(Sales, JingcaiChainProbe.Quotes(), "isolate-chain-none", "m", "before-commit");
        await Assert.ThrowsAsync<JingcaiSaveInterruptException>(() => JingcaiOfficialSave.Execute(blocked, faulted));
        var hidden = await faulted.ReadAsync(Sales, "isolate-chain-none");
        Assert.False(hidden.Published);
        Assert.Empty(hidden.Rows);
    }

    [Fact]
    public async Task Official_market_is_decided_and_not_written_while_closed()
    {
        var kickoff = Sales.AddDays(1).AddHours(3).AddMinutes(30);
        var snaps = new List<MilkProbSnapshot>
        {
            Snap("SPF", "3", 2.10m, 48m),
            Snap("SPF", "1", 3.40m, 28m),
            Snap("SPF", "0", 3.60m, 24m),
            Snap("NSPF", "3", 1.70m, 40m),
            Snap("NSPF", "1", 3.80m, 30m),
            Snap("NSPF", "0", 4.20m, 30m),
            Snap("BF", "1:0", 6.50m, 18m),
            Snap("BF", "胜其它", 21m, 8m),
            Snap("JQ", "3", 5.00m, 24m),
            Snap("JQ", "7", 12m, 6m),
            Snap("BQ", "33", 8m, 12m)
        };
        var inputs = JingcaiOfficialSave.FromMarket(
            snaps,
            new[] { new JingcaiOfficialSave.MarketMatch(880001, "周四001", kickoff, -1m) },
            Sales.AddHours(10), "run-official", "model-v", DecisionDelivery.ApprovedEvidence);
        Assert.Single(inputs);
        Assert.DoesNotContain(inputs[0].Quotes!, q => q.Play == "BQ");
        var board = new JingcaiMemoryBoard();
        var closed = await JingcaiOfficialSave.Execute(inputs[0], board);
        Assert.Equal("blocked:public-save-closed", closed.Status);
        Assert.False(closed.View.Published);
        var spf = closed.View.Rows.Single(r => r.Play == "SPF");
        var nspf = closed.View.Rows.Single(r => r.Play == "NSPF");
        Assert.Equal("3", spf.Option);
        Assert.Equal(2.10m, spf.Odds);
        Assert.Equal(0.48, spf.Probability, 6);
        Assert.Equal("1", nspf.Option);
        Assert.Equal(3.80m, nspf.Odds);
        Assert.Equal(0.30, nspf.Probability, 6);
        Assert.Equal(-1m, nspf.Handicap);
        Assert.NotEqual(spf.Odds, nspf.Odds);
        Assert.NotEqual(spf.Probability, nspf.Probability);
        var stored = await board.ReadAsync(Sales, "run-official");
        Assert.Empty(stored.Rows);

        var opened = inputs[0] with { IsolateWhitelist = true };
        var saved = await JingcaiOfficialSave.Execute(opened, board);
        Assert.Equal("published", saved.Status);
        var savedNspf = saved.View.Rows.Single(r => r.Play == "NSPF");
        var savedSpf = saved.View.Rows.Single(r => r.Play == "SPF");
        Assert.Equal(nspf.Odds, savedNspf.Odds);
        Assert.Equal(nspf.Probability, savedNspf.Probability);
        Assert.Equal(spf.Odds, savedSpf.Odds);
        Assert.Equal(-1m, savedNspf.Handicap);
        Assert.Equal("captured-at", savedNspf.HandicapSource);
        Assert.Equal("absent", savedSpf.HandicapSource);
        Assert.Equal(DecisionDelivery.ApprovedEvidence, savedNspf.EvidenceId);
        Assert.Equal("model-v", savedNspf.ModelVersion);
        Assert.Equal(4, saved.View.Rows.Count);
        Assert.Equal(savedNspf.ModelEv, JingcaiOfficialSave.ModelEv(savedNspf.Probability, savedNspf.Odds));
    }

    [Fact]
    public async Task Same_option_with_different_odds_is_not_idempotent()
    {
        var board = new JingcaiMemoryBoard();
        var first = JingcaiOfficialSave.Acceptance(Sales, JingcaiChainProbe.Quotes(), "isolate-odds", "m");
        var saved = await JingcaiOfficialSave.Execute(first, board);
        Assert.Equal("published", saved.Status);
        var changed = first with
        {
            Quotes = first.Quotes!.Select(q => q.Play == "SPF" && q.Option == saved.View.Rows.Single(r => r.Play == "SPF").Option
                ? q with { Odds = q.Odds + 1m } : q).ToArray()
        };
        var second = await JingcaiOfficialSave.Execute(changed, board);
        Assert.Equal("blocked:duplicate-content", second.Status);
        Assert.Equal(saved.View.Rows.Single(r => r.Play == "SPF").Odds, second.View.Rows.Single(r => r.Play == "SPF").Odds);
    }

    [Fact]
    public void Sql_read_keeps_each_play_and_does_not_use_a_fixed_match()
    {
        var sales = Sales;
        var spf = SqlJingcaiBoard.Map(new SqlJingcaiBoard.MilkFace
        {
            PlayType = "SPF", OptionCode = "3", Odds = 2.10m, ModelProbability = 48m, Ev = 0.008m,
            MatchId = 880001, MatchTime = sales.AddDays(1), ModelVersion = "model-v",
            DivergenceNote = "k=absent;k-source=absent;evidence=retrospective-not-unseen",
            StartedAt = sales.AddHours(10)
        }, "run-1", sales);
        var nspf = SqlJingcaiBoard.Map(new SqlJingcaiBoard.MilkFace
        {
            PlayType = "NSPF", OptionCode = "1", Odds = 3.80m, ModelProbability = 30m, Ev = 0.140m,
            MatchId = 880001, MatchTime = sales.AddDays(1), ModelVersion = "model-v",
            DivergenceNote = "k=-1;k-source=captured-at;evidence=retrospective-not-unseen",
            StartedAt = sales.AddHours(10)
        }, "run-1", sales);
        Assert.Equal(880001, nspf.MatchId);
        Assert.NotEqual(spf.Odds, nspf.Odds);
        Assert.NotEqual(spf.Probability, nspf.Probability);
        Assert.Equal(-1m, nspf.Handicap);
        Assert.Null(spf.Handicap);
        Assert.Equal("captured-at", nspf.HandicapSource);
        Assert.Equal("absent", spf.HandicapSource);
        Assert.Equal("retrospective-not-unseen", nspf.EvidenceId);
        Assert.Equal(sales.AddHours(10), nspf.DecisionAt);
        Assert.False(JingcaiOfficialSave.SameContent(spf, new JingcaiSavedRow
        {
            Play = spf.Play, Option = spf.Option, Odds = 9m, Probability = spf.Probability,
            ModelEv = spf.ModelEv, Handicap = spf.Handicap, HandicapSource = spf.HandicapSource
        }));
    }

    [Fact]
    public async Task Saved_k_is_read_from_the_note_and_each_play_is_checked()
    {
        var minus = SqlJingcaiBoard.Map(Face("k=-1;k-source=captured-at;evidence=retrospective-not-unseen"), "run-a", Sales);
        var plus = SqlJingcaiBoard.Map(Face("k=1;k-source=captured-at;evidence=retrospective-not-unseen"), "run-a", Sales);
        Assert.Equal(-1m, minus.Handicap);
        Assert.Equal(1m, plus.Handicap);
        Assert.Equal("captured-at", minus.HandicapSource);
        Assert.Equal(
            JingcaiOfficialChain.Score("NSPF", minus.Option, 1, 0, minus.Handicap),
            JingcaiOfficialChain.Score("NSPF", minus.Option, 1, 0, SqlJingcaiBoard.ParseNote("k=-1").Handicap));

        var seed = await JingcaiOfficialSave.RunAcceptance(Sales, null, new JingcaiMemoryBoard(), "model-under-test");
        var json = PicksJson(seed);
        var check = JingcaiPicksReadCheck.Compare(seed, json, "2026-11-20");
        Assert.Equal("read-fields-ok", check.Detail);
        Assert.True(check.Ok);
        var fabricated = json.Replace("\"currentOdds\":null", "\"currentOdds\":1.23", StringComparison.Ordinal);
        Assert.Contains("fabricated-odds-history", JingcaiPicksReadCheck.Compare(seed, fabricated, "2026-11-20").Detail, StringComparison.Ordinal);
        var columnFilled = json.Replace("\"handicap\":null", "\"handicap\":-1", StringComparison.Ordinal);
        Assert.Equal("nspf-handicap-column", JingcaiPicksReadCheck.Compare(seed, columnFilled, "2026-11-20").Detail);
    }

    [Fact]
    public void Stored_rounding_is_still_the_same_ticket_and_a_different_option_is_not()
    {
        var original = new JingcaiSavedRow
        {
            Play = "NSPF",
            Option = "1",
            Odds = 8m,
            Probability = 0.241666,
            ModelEv = 0.933328m,
            Handicap = -1m,
            HandicapSource = "captured-at"
        };
        var stored = new JingcaiSavedRow
        {
            Play = "NSPF",
            Option = "1",
            Odds = 8.00m,
            Probability = (double)(OfficialTicketFace.Percent(original.Probability) / 100m),
            ModelEv = decimal.Round(original.ModelEv, 3, MidpointRounding.AwayFromZero),
            Handicap = -1m,
            HandicapSource = "captured-at"
        };
        Assert.True(JingcaiOfficialSave.SameContent(original, stored));
        Assert.False(JingcaiOfficialSave.SameContent(original, new JingcaiSavedRow
        {
            Play = original.Play,
            Option = "3",
            Odds = original.Odds,
            Probability = original.Probability,
            ModelEv = original.ModelEv,
            Handicap = original.Handicap,
            HandicapSource = original.HandicapSource
        }));
    }

    [Fact]
    public void Handicap_settlement_uses_only_the_note_and_draw_at_zero_hits()
    {
        var note = "k=-1;k-source=captured-at;evidence=retrospective-not-unseen";
        var draw = OfficialTicketFace.Settle("NSPF", "1", note, 1, 0, null, null);
        Assert.Equal(true, draw.Hit);
        Assert.Null(draw.HandicapColumn);
        Assert.Equal("hit", JingcaiOfficialChain.Score("NSPF", "1", 1, 0, -1m));
        Assert.Equal("miss", JingcaiOfficialChain.Score("NSPF", "3", 1, 0, -1m));
        Assert.Equal("miss", JingcaiOfficialChain.Score("NSPF", "0", 1, 0, -1m));
        Assert.Equal("hit", JingcaiOfficialChain.Score("NSPF", "3", 1, 0, 1m));
        Assert.Equal("miss", JingcaiOfficialChain.Score("NSPF", "1", 1, 0, 1m));
        Assert.Equal("hit", JingcaiOfficialChain.Score("NSPF", "0", 0, 2, 1m));
        var other = OfficialTicketFace.Settle("SPF", "3", "k=absent;k-source=absent;evidence=x", 1, 0, null, null);
        Assert.Equal(true, other.Hit);
        Assert.Null(other.HandicapColumn);
        Assert.Null(OfficialTicketFace.Settle("NSPF", "1", "k=absent;k-source=absent;evidence=x", 1, 0, null, null).Hit);
        Assert.DoesNotContain("COALESCE(p.Handicap", MilkPickRepository.SettlePendingSql, StringComparison.Ordinal);
        Assert.DoesNotContain("Handicap=", MilkPickRepository.SettleUpdateSql, StringComparison.Ordinal);
        Assert.Contains("DivergenceNote", MilkPickRepository.SettlePendingSql, StringComparison.Ordinal);
        Assert.Equal(JingcaiOfficialChain.OfficialRead, JingcaiOfficialChain.Spf.Read);
        Assert.Equal(JingcaiOfficialChain.OfficialRead, JingcaiOfficialChain.Nspf.Read);
        Assert.Contains("Recommendation", JingcaiOfficialChain.OldHistory, StringComparison.Ordinal);
    }

    static SqlJingcaiBoard.MilkFace Face(string note) => new()
    {
        PlayType = "NSPF",
        OptionCode = "3",
        Odds = 3.80m,
        ModelProbability = 30m,
        Ev = 0.14m,
        MatchId = JingcaiChainProbe.MatchId,
        ModelVersion = "model-under-test",
        DivergenceNote = note
    };

    static string PicksJson(string seed)
    {
        var rows = new[] { "SPF", "NSPF", "BF", "JQ" }.Select(play =>
        {
            var key = play.ToLowerInvariant();
            decimal.TryParse(Value(seed, "handicap"), NumberStyles.Number, CultureInfo.InvariantCulture, out var handicap);
            return new
            {
                playType = play,
                optionCode = Value(seed, key),
                odds = decimal.Parse(Value(seed, key + "Odds"), CultureInfo.InvariantCulture),
                modelProbability = decimal.Parse(Value(seed, key + "P"), CultureInfo.InvariantCulture) * 100m,
                ev = decimal.Parse(Value(seed, key + "Ev"), CultureInfo.InvariantCulture),
                matchId = long.Parse(Value(seed, "matchId"), CultureInfo.InvariantCulture),
                runId = Value(seed, "runId"),
                pickDate = "2026-11-20T00:00:00",
                modelVersion = "model-under-test",
                divergenceNote = play == "NSPF" ? "k=" + Value(seed, "handicap") + ";k-source=captured-at" : "",
                officialK = play == "NSPF" ? (decimal?)handicap : null,
                handicap = (decimal?)null,
                currentOdds = (decimal?)null
            };
        });
        return JsonSerializer.Serialize(rows);
    }

    [Fact]
    public void Real_probe_rows_match_after_the_table_rounds_them()
    {
        foreach (var line in JingcaiOfficialSave.Select(JingcaiChainProbe.Quotes()))
        {
            var original = FaceOf(line);
            var percent = decimal.Round((decimal)original.Probability * 100m, 2, MidpointRounding.AwayFromZero);
            var stored = new JingcaiSavedRow
            {
                Play = original.Play,
                Option = original.Option,
                Odds = decimal.Round(original.Odds, 2, MidpointRounding.AwayFromZero),
                Probability = (double)(percent / 100m),
                ModelEv = decimal.Round(original.ModelEv, 3, MidpointRounding.AwayFromZero),
                Handicap = original.Handicap,
                HandicapSource = original.HandicapSource
            };
            Assert.True(JingcaiOfficialSave.SameContent(original, stored), line.Play + " " + line.Option);
        }
        var nspf = FaceOf(JingcaiOfficialSave.Select(JingcaiChainProbe.Quotes()).Single(x => x.Play == "NSPF"));
        var other = new JingcaiSavedRow
        {
            Play = nspf.Play,
            Option = nspf.Option == "1" ? "3" : "1",
            Odds = nspf.Odds,
            Probability = nspf.Probability,
            ModelEv = nspf.ModelEv,
            Handicap = nspf.Handicap,
            HandicapSource = nspf.HandicapSource
        };
        Assert.False(JingcaiOfficialSave.SameContent(nspf, other));
    }

    [Fact]
    public void One_nil_with_k_minus_one_hits_the_code_the_domain_names_draw()
    {
        string Named(string name)
        {
            foreach (var code in new[] { "3", "1", "0" })
                if (MilkPickMath.HcpName(code) == name) return code;
            return "";
        }
        var draw = Named("让平");
        var win = Named("让胜");
        var lose = Named("让负");
        Assert.Equal("1", draw);
        Assert.Equal("3", win);
        Assert.Equal("0", lose);
        Assert.Equal(draw, MilkPickMath.HandicapCode(1, 0, -1m));
        Assert.Equal("hit", JingcaiOfficialChain.Score("NSPF", draw, 1, 0, -1m));
        Assert.Equal("miss", JingcaiOfficialChain.Score("NSPF", win, 1, 0, -1m));
        Assert.Equal("miss", JingcaiOfficialChain.Score("NSPF", lose, 1, 0, -1m));
        Assert.Equal(win, MilkPickMath.HandicapCode(1, 0, 1m));
        Assert.Equal("hit", JingcaiOfficialChain.Score("NSPF", win, 1, 0, 1m));
        Assert.Equal(lose, MilkPickMath.HandicapCode(0, 2, 1m));
        Assert.Equal("hit", JingcaiOfficialChain.Score("NSPF", lose, 0, 2, 1m));
        var settled = OfficialTicketFace.Settle("NSPF", draw, "k=-1;k-source=captured-at;evidence=x", 1, 0, null, null);
        Assert.Equal(true, settled.Hit);
        Assert.Null(settled.HandicapColumn);
    }

    [Fact]
    public async Task Saved_draw_option_reads_official_k_and_settles_hit()
    {
        var draw = "";
        foreach (var code in new[] { "3", "1", "0" })
            if (MilkPickMath.HcpName(code) == "让平") draw = code;
        Assert.Equal("1", draw);
        var quotes = JingcaiChainProbe.Quotes().Select(q => q.Play == "NSPF"
            ? q with { Probability = q.Option == draw ? 0.50 : 0.05 }
            : q).ToArray();
        var clock = JingcaiOfficialSave.Frozen(Sales);
        var input = new JingcaiOfficialSave.Input(
            Sales, clock.DecisionAt, clock.Kickoff, clock.SettleAt,
            "draw-roundtrip", JingcaiChainProbe.MatchId, JingcaiChainProbe.MatchNo,
            false, true, false, Array.Empty<JingcaiOfficialSave.Line>(), quotes,
            clock.DecisionAt, clock.DecisionAt, "model-under-test", "evidence-draw");
        var board = new JingcaiMemoryBoard();
        var saved = await JingcaiOfficialSave.Execute(input, board);
        Assert.Equal("published", saved.Status);
        var prepared = JingcaiOfficialSave.Prepare(
            input with { Lines = JingcaiOfficialSave.Select(quotes) }, "model-under-test", "evidence-draw");
        var milk = prepared.Milk.Single(p => p.PlayType == "NSPF");
        Assert.Equal(draw, milk.OptionCode);
        Assert.Contains("k=-1;", milk.DivergenceNote, StringComparison.Ordinal);
        var mapped = SqlJingcaiBoard.Map(new SqlJingcaiBoard.MilkFace
        {
            PlayType = milk.PlayType,
            OptionCode = milk.OptionCode,
            Odds = milk.Odds,
            ModelProbability = milk.ModelProbability,
            Ev = milk.Ev,
            MatchId = milk.MatchId ?? 0,
            ModelVersion = milk.ModelVersion,
            DivergenceNote = milk.DivergenceNote
        }, "draw-roundtrip", Sales);
        Assert.Equal(draw, mapped.Option);
        Assert.Equal(-1m, mapped.Handicap);
        var read = await board.ReadAsync(Sales, "draw-roundtrip");
        Assert.Equal(draw, read.Rows.Single(r => r.Play == "NSPF").Option);
        var decision = OfficialTicketFace.Settle(milk.PlayType, milk.OptionCode, milk.DivergenceNote, 1, 0, null, null);
        Assert.Equal(true, decision.Hit);
        Assert.Null(decision.HandicapColumn);
        var actual = await board.SettleAsync(new JingcaiSettle
        {
            SalesDate = Sales,
            RunId = "draw-roundtrip",
            Play = "NSPF",
            Home = 1,
            Away = 0,
            State = "final"
        }, CancellationToken.None);
        Assert.Equal("hit", actual);
    }

    static JingcaiSavedRow FaceOf(JingcaiOfficialSave.Line line) => new()
    {
        Play = line.Play,
        Option = line.Option,
        Odds = line.Odds,
        Probability = line.Probability,
        ModelEv = JingcaiOfficialSave.ModelEv(line.Probability, line.Odds),
        Handicap = line.Play == "NSPF" ? line.Handicap : null,
        HandicapSource = line.Play == "NSPF" ? "captured-at" : "absent"
    };

    static MilkProbSnapshot Snap(string play, string option, decimal odds, decimal percent) => new()
    {
        SnapshotDate = Sales,
        MatchId = 880001,
        MatchNo = "周四001",
        PlayType = play,
        OptionCode = option,
        Odds = odds,
        ModelPctPure = percent,
        ModelVersion = "model-v"
    };

    static JingcaiOfficialSave.Quote Quote(string play, string option, decimal odds, double probability, bool official = false, decimal handicap = 0m)
        => new(play, option, odds, probability, official, handicap, "captured-at");

    static JingcaiOfficialSave.Line One(IReadOnlyList<JingcaiOfficialSave.Line> lines, string play)
        => lines.Single(x => x.Play == play);

    static string Value(string text, string key)
    {
        var token = key + "=";
        var at = text.IndexOf(token, StringComparison.Ordinal);
        Assert.True(at >= 0, key);
        return text[(at + token.Length)..].Split('\n')[0].Trim();
    }
}
