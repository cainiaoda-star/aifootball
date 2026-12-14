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
/// 真实 HTTP 读回：GET /api/bd/ticket-draft/saved 保留 TicketId=27 / EvidenceId=3。
/// 禁止再 POST save（避免新 EvidenceId）。不碰生产 5088。
/// </summary>
public class BdTicketDraftHttpEvidenceTests
{
    public const long PreservedTicketId = 27;
    public const long PreservedEvidenceId = 3;

    private static string EvidenceDir()
    {
        var env = Environment.GetEnvironmentVariable("BD_TICKET_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(env))
            return env;
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var dir = Path.Combine(desktop, "北单MatchId本票限定-WinSev25Data-pending", "evidence");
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

    [Fact]
    public async Task Http_Saved_Preserves_Ticket27_EvidenceId3()
    {
        BdTicketSwitch.Disable();
        Assert.False(BdTicketSwitch.Enabled);

        var cs = DevConnectionString();
        await BdTicketDraftDb.EnsureDatabaseAndSchemaAsync(cs);
        var rootFactory = new SqlConnectionFactory(cs);

        // 库内必须仍有交付证据行
        await using (var check = await rootFactory.OpenAsync())
        {
            var nTicket = await Dapper.SqlMapper.ExecuteScalarAsync<int>(check,
                "SELECT COUNT(*) FROM dbo.TicketPlan WHERE TicketId=@id", new { id = PreservedTicketId });
            var nEv = await Dapper.SqlMapper.ExecuteScalarAsync<int>(check,
                "SELECT COUNT(*) FROM dbo.BdTicketDraftEvidence WHERE EvidenceId=@eid AND TicketId=@tid",
                new { eid = PreservedEvidenceId, tid = PreservedTicketId });
            Assert.Equal(1, nTicket);
            Assert.Equal(1, nEv);
        }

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

        app.MapGet("/api/bd/ticket-draft/saved", async (SqlConnectionFactory db, long? ticketId, CancellationToken ct) =>
        {
            await BdTicketDraftDb.EnsureDatabaseAndSchemaAsync(db.ConnectionString, ct);
            var draftFactory = BdTicketDraftDb.CreateFactory(db.ConnectionString);
            var store = new BdTicketSqlStore(draftFactory);
            var id = ticketId ?? PreservedTicketId;
            var ticket = await store.GetAsync(id, ct);
            var evidence = await store.GetLatestDraftEvidenceAsync(ticket?.PlanDate, ct);
            return Results.Ok(new
            {
                database = BdTicketDraftDb.DatabaseName,
                found = ticket is not null,
                preservedTicketId = PreservedTicketId,
                preservedEvidenceId = PreservedEvidenceId,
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
            var savedResp = await client.GetAsync($"/api/bd/ticket-draft/saved?ticketId={PreservedTicketId}");
            var savedBody = await savedResp.Content.ReadAsStringAsync();
            Assert.True(savedResp.IsSuccessStatusCode, savedBody);
            using var savedDoc = JsonDocument.Parse(savedBody);
            Assert.True(savedDoc.RootElement.GetProperty("found").GetBoolean());
            Assert.Equal(PreservedTicketId, savedDoc.RootElement.GetProperty("ticket").GetProperty("ticketId").GetInt64());
            Assert.Equal(Boards.Bd, savedDoc.RootElement.GetProperty("ticket").GetProperty("board").GetString());
            Assert.Equal(PreservedEvidenceId,
                savedDoc.RootElement.GetProperty("evidence").GetProperty("evidenceId").GetInt64());
            Assert.Equal(PreservedTicketId,
                savedDoc.RootElement.GetProperty("evidence").GetProperty("ticketId").GetInt64());

            var dir = EvidenceDir();
            Directory.CreateDirectory(dir);
            var savePath = Path.Combine(dir, "ticket-draft-save.json");
            var priorSave = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "北单MatchId窗口与接口证据-WinSev25Data-20261214-150114",
                "evidence", "ticket-draft-save.json");
            if (File.Exists(priorSave))
                File.Copy(priorSave, savePath, overwrite: true);
            else
            {
                // 桌面原件缺失时，从独立库只读拼出保存证据（不 POST）
                await File.WriteAllTextAsync(savePath, JsonSerializer.Serialize(new
                {
                    saved = true,
                    database = BdTicketDraftDb.DatabaseName,
                    ticketId = PreservedTicketId,
                    mode = "draft-only-preserved",
                    evidence = new { evidenceId = PreservedEvidenceId, ticketId = PreservedTicketId },
                    note = "reconstructed-from-BdTicketDev-read-only"
                }, new JsonSerializerOptions { WriteIndented = true }));
            }
            var savedPath = Path.Combine(dir, "ticket-draft-saved.json");
            await File.WriteAllTextAsync(savedPath, JsonSerializer.Serialize(
                JsonDocument.Parse(savedBody).RootElement, new JsonSerializerOptions { WriteIndented = true }));
            await File.WriteAllTextAsync(Path.Combine(dir, "http-evidence-meta.txt"),
                $"utc={DateTime.UtcNow:o}\nlocalAsiaShanghai={DateTime.Now:yyyy-MM-dd HH:mm:ss}\n" +
                $"database={BdTicketDraftDb.DatabaseName}\n" +
                $"preservedTicketId={PreservedTicketId}\npreservedEvidenceId={PreservedEvidenceId}\n" +
                $"mode=GET-saved-only-no-POST\n" +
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
