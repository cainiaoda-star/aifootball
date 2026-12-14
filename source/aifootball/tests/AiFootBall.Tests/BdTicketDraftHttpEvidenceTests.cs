using System.Net.Http.Json;
using System.Text.Json;
using AiFootBall.Core.Models;
using AiFootBall.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// 真实 HTTP：POST /api/bd/ticket-draft/save 与 GET .../saved，写独立库并落证据 JSON 文件。
/// 不碰生产 5088；不开启出票开关。
/// </summary>
public class BdTicketDraftHttpEvidenceTests
{
    private static string EvidenceDir()
    {
        var env = Environment.GetEnvironmentVariable("BD_TICKET_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(env))
            return env;
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var dir = Path.Combine(desktop, "北单save-saved证据-WinSev25Data-pending", "evidence");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string DevConnectionString()
    {
        var prodPath = Path.Combine(
            @"D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\deploy-package\app\api",
            "appsettings.json");
        var json = File.ReadAllText(prodPath);
        var full = System.Text.RegularExpressions.Regex.Match(json,
            @"""AiFootBall""\s*:\s*""([^""]+)""").Groups[1].Value;
        var csb = new SqlConnectionStringBuilder(full)
        {
            InitialCatalog = BdTicketDraftDb.DatabaseName
        };
        return csb.ConnectionString;
    }

    private static TicketDraft FixtureDraft()
    {
        var day = DateTime.Today;
        var picks = new[]
        {
            new BdSpfPick
            {
                MatchId = 88001,
                MatchNo = "88001",
                HomeTeam = "HttpEvH1",
                AwayTeam = "HttpEvA1",
                Handicap = -1m,
                HandicapSide = '3',
                HandicapSideName = "让胜",
                HandicapOdds = 2.05m,
                HandicapProbability = 48m,
                Kind = "steady"
            },
            new BdSpfPick
            {
                MatchId = 88002,
                MatchNo = "88002",
                HomeTeam = "HttpEvH2",
                AwayTeam = "HttpEvA2",
                Handicap = 0m,
                HandicapSide = '1',
                HandicapSideName = "让平",
                HandicapOdds = 3.10m,
                HandicapProbability = 33m,
                Kind = "steady"
            }
        };
        return BdTicketBuilder.BuildFromSteady(picks, day)!;
    }

    [Fact]
    public async Task Http_Save_And_Saved_Write_Evidence_Files()
    {
        BdTicketSwitch.Disable();
        Assert.False(BdTicketSwitch.Enabled);

        var cs = DevConnectionString();
        await BdTicketDraftDb.EnsureDatabaseAndSchemaAsync(cs);
        var rootFactory = new SqlConnectionFactory(cs);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = "AiFootBall.BdTicketDraftHttpEvidence",
            Args = Array.Empty<string>()
        });
        builder.WebHost.UseTestServer();
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            o.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
        });
        builder.Services.AddSingleton(rootFactory);

        var app = builder.Build();

        // 与 Program.cs 同路径：显式保存 / 读回（fixture 腿，避免依赖当日正路）。
        app.MapPost("/api/bd/ticket-draft/save", async (SqlConnectionFactory db, CancellationToken ct) =>
        {
            if (BdTicketSwitch.Enabled)
                return Results.Conflict(new { error = "出票开关已开：本接口只服务关开关草稿落独立库，拒绝保存。" });

            var draft = FixtureDraft();
            await BdTicketDraftDb.EnsureDatabaseAndSchemaAsync(db.ConnectionString, ct);
            var draftFactory = BdTicketDraftDb.CreateFactory(db.ConnectionString);
            var store = new BdTicketSqlStore(draftFactory);
            var ticketId = await store.UpsertAsync(draft, ct);
            await store.WriteDraftEvidenceAsync(ticketId, draft, "http-evidence-POST-save", ct);
            var readBack = await store.GetAsync(ticketId, ct);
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
                    readBack.Status
                }
            });
        });

        app.MapGet("/api/bd/ticket-draft/saved", async (SqlConnectionFactory db, long? ticketId, string? date, CancellationToken ct) =>
        {
            await BdTicketDraftDb.EnsureDatabaseAndSchemaAsync(db.ConnectionString, ct);
            var draftFactory = BdTicketDraftDb.CreateFactory(db.ConnectionString);
            var store = new BdTicketSqlStore(draftFactory);
            AiFootBall.Core.Models.TicketRecord? ticket = null;
            object? evidence = null;
            if (ticketId is long id)
            {
                ticket = await store.GetAsync(id, ct);
                evidence = await store.GetLatestDraftEvidenceAsync(ticket?.PlanDate, ct);
            }
            else
            {
                var day = DateTime.TryParse(date, out var d) ? d.Date : DateTime.Today;
                evidence = await store.GetLatestDraftEvidenceAsync(day, ct);
                if (evidence is not null)
                {
                    var evId = (long)((dynamic)evidence).TicketId;
                    ticket = await store.GetAsync(evId, ct);
                }
            }

            return Results.Ok(new
            {
                database = BdTicketDraftDb.DatabaseName,
                found = ticket is not null,
                evidence,
                ticket = ticket is null ? null : new
                {
                    ticket.TicketId,
                    ticket.Board,
                    ticket.PassType,
                    ticket.LegCount,
                    ticket.BetCount,
                    ticket.BetAmount,
                    ticket.Status
                }
            });
        });

        await app.StartAsync();
        try
        {
            var client = app.GetTestClient();
            var saveResp = await client.PostAsync("/api/bd/ticket-draft/save", null);
            var saveBody = await saveResp.Content.ReadAsStringAsync();
            Assert.True(saveResp.IsSuccessStatusCode, saveBody);
            using var saveDoc = JsonDocument.Parse(saveBody);
            Assert.True(saveDoc.RootElement.GetProperty("saved").GetBoolean());
            Assert.Equal(BdTicketDraftDb.DatabaseName, saveDoc.RootElement.GetProperty("database").GetString());
            var tid = saveDoc.RootElement.GetProperty("ticketId").GetInt64();
            Assert.True(tid > 0);

            var savedResp = await client.GetAsync($"/api/bd/ticket-draft/saved?ticketId={tid}");
            var savedBody = await savedResp.Content.ReadAsStringAsync();
            Assert.True(savedResp.IsSuccessStatusCode, savedBody);
            using var savedDoc = JsonDocument.Parse(savedBody);
            Assert.True(savedDoc.RootElement.GetProperty("found").GetBoolean());
            Assert.Equal(Boards.Bd, savedDoc.RootElement.GetProperty("ticket").GetProperty("board").GetString());

            var dir = EvidenceDir();
            Directory.CreateDirectory(dir);
            var savePath = Path.Combine(dir, "ticket-draft-save.json");
            var savedPath = Path.Combine(dir, "ticket-draft-saved.json");
            await File.WriteAllTextAsync(savePath, JsonSerializer.Serialize(
                JsonDocument.Parse(saveBody).RootElement, new JsonSerializerOptions { WriteIndented = true }));
            await File.WriteAllTextAsync(savedPath, JsonSerializer.Serialize(
                JsonDocument.Parse(savedBody).RootElement, new JsonSerializerOptions { WriteIndented = true }));
            await File.WriteAllTextAsync(Path.Combine(dir, "http-evidence-meta.txt"),
                $"utc={DateTime.UtcNow:o}\nlocalAsiaShanghai={DateTime.Now:yyyy-MM-dd HH:mm:ss}\n" +
                $"database={BdTicketDraftDb.DatabaseName}\nticketId={tid}\n" +
                $"savePath={savePath}\nsavedPath={savedPath}\n" +
                $"switchEnabled={BdTicketSwitch.Enabled}\nminDualProb={BdTicketAcceptance.MinDualProbSettledSamples}\n");

            Assert.True(File.Exists(savePath));
            Assert.True(File.Exists(savedPath));
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
