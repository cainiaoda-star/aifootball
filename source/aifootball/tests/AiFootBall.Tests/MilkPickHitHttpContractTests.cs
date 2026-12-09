using System.Text.Json;
using System.Text.Json.Serialization;
using AiFootBall.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// /api/milk/picks 读契约：未结算必须显式 "hit":null，已结算必须是真实布尔。
/// 根因：ConfigureHttpJsonOptions DefaultIgnoreCondition=WhenWritingNull 会丢掉 null 的 Hit。
/// 不得把缺字段当 null 放行（与 DrawRoundTrip.Judge 一致）。
/// </summary>
public class MilkPickHitHttpContractTests
{
    static void ApplyProductionHttpJson(IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            o.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
            o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        });
    }

    static async Task<string> GetPicksJsonAsync(IEnumerable<MilkPickRow> rows)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = "AiFootBall.MilkPickHitHttpContract",
            Args = Array.Empty<string>()
        });
        builder.WebHost.UseTestServer();
        ApplyProductionHttpJson(builder.Services);
        var app = builder.Build();
        var list = rows.ToList();
        app.MapGet("/api/milk/picks", () => Results.Ok(list));
        await app.StartAsync();
        try
        {
            return await app.GetTestClient().GetStringAsync("/api/milk/picks?date=2099-01-01");
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    static JsonElement FirstRow(string body)
    {
        using var doc = JsonDocument.Parse(body);
        Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind);
        Assert.True(doc.RootElement.GetArrayLength() >= 1);
        return doc.RootElement[0].Clone();
    }

    [Fact]
    public async Task Http_unsettled_pick_emits_explicit_hit_null()
    {
        var body = await GetPicksJsonAsync(new[]
        {
            new MilkPickRow
            {
                PickId = 1,
                PlayType = "NSPF",
                OptionCode = "1",
                OfficialK = -1m,
                Hit = null
            }
        });
        Assert.Contains("\"hit\":null", body.Replace(" ", ""), StringComparison.Ordinal);
        var row = FirstRow(body);
        Assert.True(row.TryGetProperty("hit", out var hit), "hit field must be present; missing ≠ null");
        Assert.Equal(JsonValueKind.Null, hit.ValueKind);
    }

    [Fact]
    public async Task Http_settled_pick_emits_true_and_false_booleans()
    {
        var hitBody = await GetPicksJsonAsync(new[]
        {
            new MilkPickRow { PickId = 2, PlayType = "NSPF", OptionCode = "1", OfficialK = -1m, Hit = true }
        });
        var missBody = await GetPicksJsonAsync(new[]
        {
            new MilkPickRow { PickId = 3, PlayType = "NSPF", OptionCode = "0", OfficialK = -1m, Hit = false }
        });
        var hitRow = FirstRow(hitBody);
        var missRow = FirstRow(missBody);
        Assert.True(hitRow.TryGetProperty("hit", out var hit));
        Assert.True(missRow.TryGetProperty("hit", out var miss));
        Assert.Equal(JsonValueKind.True, hit.ValueKind);
        Assert.Equal(JsonValueKind.False, miss.ValueKind);
        Assert.True(hit.GetBoolean());
        Assert.False(miss.GetBoolean());
    }

    [Fact]
    public void Serializer_without_Never_would_omit_null_hit()
    {
        // Documents the production bug: same WhenWritingNull without JsonIgnore(Never) drops hit.
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
        var omitted = JsonSerializer.Serialize(new { playType = "NSPF", optionCode = "1", officialK = -1m, hit = (bool?)null }, options);
        Assert.DoesNotContain("hit", omitted, StringComparison.OrdinalIgnoreCase);

        var row = new MilkPickRow { PlayType = "NSPF", OptionCode = "1", OfficialK = -1m, Hit = null };
        var fixedJson = JsonSerializer.Serialize(row, options);
        Assert.Contains("\"hit\":null", fixedJson.Replace(" ", ""), StringComparison.Ordinal);
    }
}
