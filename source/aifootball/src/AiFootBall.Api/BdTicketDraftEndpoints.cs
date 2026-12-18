using AiFootBall.Core.Models;
using AiFootBall.Data;
using AiFootBall.Sources;

namespace AiFootBall.Api;

/// <summary>
/// 北单草稿 HTTP：Program 与 TestServer 共用同一实现，避免测试副本绕过 PreferUsable/VOID 排除。
/// </summary>
public static class BdTicketDraftEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/bd/ticket-draft", async (BdSpfPickService svc, RecommendationService rec, [Microsoft.AspNetCore.Mvc.FromServices] BdSpfPickRepository picks, CancellationToken ct) =>
        {
            var day = await svc.BuildAsync(ct);
            var draft = day is null ? null : BdTicketBuilder.BuildFromSteady(day.Steady, DateTime.Today);
            var steadyCount = day?.Steady.Count ?? 0;
            var usableLegCount = BdTicketBuilder.CountUsableLegs(day?.Steady);
            string? noTicketReason = null;
            string? noTicketMessage = null;
            if (draft is null)
            {
                var explain = BdTicketNoTicketExplain.FromSteady(day?.Steady);
                noTicketReason = explain.Reason;
                noTicketMessage = explain.Message;
                steadyCount = explain.SteadyCount;
                usableLegCount = explain.UsableLegCount;
            }

            var live = await picks.GetDualProbLiveStatsAsync(ct);
            var switchStatus = BdTicketSwitch.StatusWithLive(live);
            var prior = rec.LastBdHistoryPrior;
            return Results.Ok(new
            {
                switchStatus,
                acceptance = new
                {
                    passed = BdTicketAcceptance.Current.Passed,
                    dualProbSettledSamples = live.DualProbSettledSamples,
                    minRequired = BdTicketAcceptance.MinDualProbSettledSamples,
                    openingSpCoverageRatio = live.OpeningSpCoverageRatio,
                    legacy55 = BdTicketAcceptance.Legacy55Conclusion
                },
                historyPrior = prior is null ? null : new { prior.SampleCount, prior.BucketCount },
                draftStatus = switchStatus.Enabled ? "issued-blocked-while-dev-gate" : "draft-preview-only",
                writesDatabase = false,
                steadyCount,
                strongRecommendCount = day?.Steady.Count(p => p.IsStrong) ?? 0,
                usableLegCount,
                maxSerialPicks = BdSpfPickService.MaxSerialPicks,
                minTicketLegs = BdTicketRules.MinTicketLegs,
                noTicketReason,
                noTicketMessage,
                ticket = draft is null ? null : new
                {
                    draft.Board,
                    draft.PassType,
                    draft.LegCount,
                    draft.BetCount,
                    draft.Multiple,
                    draft.BetAmount,
                    unitStake = BdTicketRules.UnitStake,
                    play = BdTicketRules.PlayName,
                    note = "预览草稿：GET 不写库。保存请用 POST /api/bd/ticket-draft/save（关开关只写 AiFootBall_BdTicketDev）。",
                    legs = draft.Legs.Select(l => new
                    {
                        l.Seq, l.MatchNo, l.HomeTeam, l.AwayTeam, l.Handicap,
                        side = l.PickSide, option = l.PickOption, l.Odds,
                        model = l.ModelProbability, market = l.MarketProbability,
                        isStrong = day!.Steady.FirstOrDefault(p => p.MatchNo == l.MatchNo)?.IsStrong == true
                    })
                },
                reverseExcluded = day?.Reverse.Count ?? 0
            });
        });

        app.MapPost("/api/bd/ticket-draft/save", async (
            BdSpfPickService svc, SqlConnectionFactory db, CancellationToken ct) =>
        {
            if (BdTicketSwitch.Enabled)
                return Results.Conflict(new { error = "出票开关已开：本接口只服务关开关草稿落独立库，拒绝保存。" });

            var day = await svc.BuildAsync(ct);
            var draft = day is null ? null : BdTicketBuilder.BuildFromSteady(day.Steady, DateTime.Today);
            if (draft is null)
            {
                var explain = BdTicketNoTicketExplain.FromSteady(day?.Steady);
                return Results.Ok(new
                {
                    saved = false,
                    reason = explain.Reason,
                    message = explain.Message,
                    steadyCount = explain.SteadyCount,
                    usableLegCount = explain.UsableLegCount,
                    minTicketLegs = explain.MinTicketLegs
                });
            }

            await BdTicketDraftDb.EnsureDatabaseAndSchemaAsync(db.ConnectionString, ct);
            var draftFactory = BdTicketDraftDb.CreateFactory(db.ConnectionString);
            BdTicketDraftDb.GuardWriteTarget(draftFactory, switchEnabled: false);
            var store = new BdTicketSqlStore(draftFactory);
            var ticketId = await store.UpsertAsync(draft, ct);
            await store.WriteDraftEvidenceAsync(ticketId, draft, "explicit-save-via-POST", ct);
            var readBack = BdTicketSavedRead.PreferUsable(await store.GetAsync(ticketId, ct));
            var evidence = await store.GetLatestDraftEvidenceAsync(draft.PlanDate, ct);

            return Results.Ok(new
            {
                saved = true,
                database = BdTicketDraftDb.DatabaseName,
                ticketId,
                mode = "draft-only",
                evidence,
                ticket = readBack is null ? null : new
                {
                    readBack.TicketId,
                    readBack.Board,
                    readBack.PassType,
                    readBack.LegCount,
                    readBack.BetCount,
                    readBack.Multiple,
                    readBack.BetAmount,
                    readBack.Status,
                    legs = readBack.Legs.Select(l => new
                    {
                        l.Seq, l.MatchNo, l.HomeTeam, l.AwayTeam, l.Handicap, l.PickSide, l.Odds
                    })
                }
            });
        });

        app.MapGet("/api/bd/ticket-draft/saved", HandleSavedAsync);
    }

    /// <summary>真实 GET saved（与 Program 同一方法）。TestServer 可只挂这一条。</summary>
    public static async Task<IResult> HandleSavedAsync(
        SqlConnectionFactory db, long? ticketId, string? date, CancellationToken ct)
    {
        await BdTicketDraftDb.EnsureDatabaseAndSchemaAsync(db.ConnectionString, ct);
        var draftFactory = BdTicketDraftDb.CreateFactory(db.ConnectionString);
        var store = new BdTicketSqlStore(draftFactory);

        TicketRecord? ticket = null;
        if (ticketId is long id)
        {
            ticket = BdTicketSavedRead.PreferUsable(await store.GetAsync(id, ct));
        }
        else
        {
            var day = DateTime.TryParse(date, out var d) ? d.Date : DateTime.Today;
            var evidence = await store.GetLatestDraftEvidenceAsync(day, ct);
            if (evidence is not null)
            {
                var evId = (long)((dynamic)evidence).TicketId;
                ticket = BdTicketSavedRead.PreferUsable(await store.GetAsync(evId, ct));
            }
            if (ticket is null)
                ticket = await BdTicketSavedRead.ResolveByPassFallbackAsync(store, day, ct);
        }

        var latestEv = await store.GetLatestDraftEvidenceAsync(
            ticket?.PlanDate ?? (DateTime.TryParse(date, out var dd) ? dd.Date : DateTime.Today), ct);

        return Results.Ok(new
        {
            database = BdTicketDraftDb.DatabaseName,
            evidence = latestEv,
            ticket = ticket is null ? null : new
            {
                ticket.TicketId,
                ticket.Board,
                ticket.PassType,
                ticket.LegCount,
                ticket.BetCount,
                ticket.Multiple,
                ticket.BetAmount,
                ticket.Status,
                legs = ticket.Legs.Select(l => new
                {
                    l.Seq, l.MatchNo, l.HomeTeam, l.AwayTeam, l.Handicap, l.PickSide, l.Odds
                })
            }
        });
    }
}
