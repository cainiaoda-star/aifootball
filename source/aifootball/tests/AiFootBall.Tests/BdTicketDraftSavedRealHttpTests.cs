using System.Text.Json;
using AiFootBall.Api;
using AiFootBall.Core.Models;
using AiFootBall.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// 第1项：走 <see cref="BdTicketDraftEndpoints.HandleSavedAsync"/>（与 Program 同码），
/// 只连 AiFootBall_BdTicketDev。禁止把 BdTicketDraftHttpEvidenceTests 的自写 MapGet 当成真实接口。
/// 测试数据用 2099-06-xx，不碰保留证据 TicketId=27 / EvidenceId=3。
/// </summary>
[Collection("BdTicketDevHttp")]
public class BdTicketDraftSavedRealHttpTests : IAsyncLifetime
{
    public const long PreservedTicketId = 27;
    public const long PreservedEvidenceId = 3;

    private SqlConnectionFactory? _factory;
    private WebApplication? _app;
    private string _reason = "";

    public async Task InitializeAsync()
    {
        try
        {
            _factory = new SqlConnectionFactory(DevCs());
            await BdTicketDraftDb.EnsureDatabaseAndSchemaAsync(_factory.ConnectionString);
            Assert.Equal(BdTicketDraftDb.DatabaseName, BdTicketDraftDb.CatalogOf(_factory));
            await using var conn = await _factory.OpenAsync();
            await Dapper.SqlMapper.ExecuteAsync(conn, @"
DELETE FROM dbo.BdTicketDraftEvidence WHERE PlanDate >= '2099-06-01' AND PlanDate < '2099-07-01';
DELETE FROM dbo.TicketPlanLine WHERE TicketId IN (
  SELECT TicketId FROM dbo.TicketPlan WHERE PlanDate >= '2099-06-01' AND PlanDate < '2099-07-01');
DELETE FROM dbo.TicketPlan WHERE PlanDate >= '2099-06-01' AND PlanDate < '2099-07-01';");
        }
        catch (Exception ex)
        {
            _factory = null;
            _reason = ex.GetType().Name + ": " + ex.Message;
        }
    }

    public async Task DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
            _app = null;
        }
    }

    private void RequireDb()
    {
        if (_factory is null)
            throw new InvalidOperationException("BdTicketDev unavailable: " + _reason);
    }

    private static string DevCs()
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

    private static BdSpfPick Steady(long id, char side = '3', decimal hcp = -1m, decimal odds = 2.0m)
        => new()
        {
            MatchId = id,
            MatchNo = id.ToString(),
            HomeTeam = "H" + id,
            AwayTeam = "A" + id,
            Handicap = hcp,
            HandicapSide = side,
            HandicapSideName = "让胜",
            HandicapOdds = odds,
            HandicapProbability = 45m,
            Kind = "steady"
        };

    private static BdSpfPick[] Legs(long primary, int n)
    {
        var list = new List<BdSpfPick> { Steady(primary) };
        for (var i = 1; i < n; i++)
            list.Add(Steady(primary * 1000 + i));
        return list.ToArray();
    }

    private async Task<HttpClient> StartSavedClientAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = "AiFootBall.BdTicketDraftSavedRealHttp",
            Args = Array.Empty<string>()
        });
        builder.WebHost.UseTestServer();
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            o.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
        });
        builder.Services.AddSingleton(_factory!);
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
        _app = builder.Build();
        // 与 Program 同一 HandleSavedAsync，不是测试类自写逻辑
        _app.MapGet("/api/bd/ticket-draft/saved", BdTicketDraftEndpoints.HandleSavedAsync);
        await _app.StartAsync();
        return _app.GetTestClient();
    }

    [Fact]
    public async Task RealHttp_Saved_Reads_Active_Draft()
    {
        RequireDb();
        BdTicketSwitch.Disable();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 6, 10);
        var draft = BdTicketBuilder.BuildFromSteady(Legs(97010, 13), day)!;
        var id = await store.UpsertAsync(draft);
        Assert.True(id > 0);
        Assert.NotEqual(PreservedTicketId, id);

        var client = await StartSavedClientAsync();
        var resp = await client.GetAsync($"/api/bd/ticket-draft/saved?ticketId={id}");
        var body = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        Assert.Equal(BdTicketDraftDb.DatabaseName, doc.RootElement.GetProperty("database").GetString());
        Assert.Equal(id, doc.RootElement.GetProperty("ticket").GetProperty("ticketId").GetInt64());
        Assert.Equal("PENDING", doc.RootElement.GetProperty("ticket").GetProperty("status").GetString());
        Assert.Equal("13串1", doc.RootElement.GetProperty("ticket").GetProperty("passType").GetString());
    }

    [Fact]
    public async Task RealHttp_Saved_Explicit_Void_TicketId_Returns_Null_Ticket()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 6, 11);
        var draft = BdTicketBuilder.BuildFromSteady(Legs(97011, 13), day)!;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
            await Dapper.SqlMapper.ExecuteAsync(conn,
                "UPDATE dbo.TicketPlan SET Status='VOID', SettledAt=SYSDATETIME() WHERE TicketId=@id", new { id });

        var client = await StartSavedClientAsync();
        var resp = await client.GetAsync($"/api/bd/ticket-draft/saved?ticketId={id}");
        var body = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("ticket").ValueKind);
    }

    [Fact]
    public async Task RealHttp_Saved_Fallback_Skips_Void_6串1()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 6, 12);
        // 插入 VOID 旧键 6串1（绕过 Builder 最少 13）
        await using (var conn = await _factory!.OpenAsync())
        {
            await Dapper.SqlMapper.ExecuteAsync(conn, @"
INSERT INTO dbo.TicketPlan(PlanDate,Board,PassType,LegCount,BetCount,Multiple,BetAmount,Status,SettledAt)
VALUES (@d,'bd',N'6串1',6,1,1,2,'VOID',SYSDATETIME());", new { d = day });
        }

        var client = await StartSavedClientAsync();
        var resp = await client.GetAsync($"/api/bd/ticket-draft/saved?date={day:yyyy-MM-dd}");
        var body = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("ticket").ValueKind);
    }

    [Fact]
    public async Task RealHttp_Saved_Evidence_Pointing_Void_Not_Current()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 6, 13);
        var draft = BdTicketBuilder.BuildFromSteady(Legs(97013, 13), day)!;
        var id = await store.UpsertAsync(draft);
        await store.WriteDraftEvidenceAsync(id, draft, "test-void-evidence", default);
        await using (var conn = await _factory!.OpenAsync())
            await Dapper.SqlMapper.ExecuteAsync(conn,
                "UPDATE dbo.TicketPlan SET Status='VOID', SettledAt=SYSDATETIME() WHERE TicketId=@id", new { id });

        var client = await StartSavedClientAsync();
        var resp = await client.GetAsync($"/api/bd/ticket-draft/saved?date={day:yyyy-MM-dd}");
        var body = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("ticket").ValueKind);
        // 最新证据 JOIN 排除 VOID 后应为 null
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("evidence").ValueKind);
    }

    [Fact]
    public async Task RealHttp_Preserved_27_Still_Present_Untouched()
    {
        RequireDb();
        await using var conn = await _factory!.OpenAsync();
        var nTicket = await Dapper.SqlMapper.ExecuteScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.TicketPlan WHERE TicketId=@id", new { id = PreservedTicketId });
        var nEv = await Dapper.SqlMapper.ExecuteScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.BdTicketDraftEvidence WHERE EvidenceId=@eid AND TicketId=@tid",
            new { eid = PreservedEvidenceId, tid = PreservedTicketId });
        Assert.Equal(1, nTicket);
        Assert.Equal(1, nEv);
    }
}
