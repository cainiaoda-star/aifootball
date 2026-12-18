using System.Data;
using Microsoft.Data.SqlClient;

namespace AiFootBall.Data;

public sealed class HealthDataFreshness
{
    public DateTime? FbOddsEuLastAt { get; init; }
    public DateTime? FbOddsOuLastAt { get; init; }
    public DateTime? RecommendationLastRecDate { get; init; }
    public string? Note { get; init; }
}

public static class HealthFreshnessReader
{
    public const int CommandTimeoutSeconds = 5;
    public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(24);

    public static async Task<HealthDataFreshness> ReadAsync(SqlConnectionFactory factory, CancellationToken ct = default)
    {
        try
        {
            await using var conn = await factory.OpenAsync(ct);
            var eu = await ScalarDateTime(conn, "SELECT MAX(CapturedAt) FROM dbo.FbOdds WITH (NOLOCK) WHERE OddsType = N'EU'");
            var ou = await ScalarDateTime(conn, "SELECT MAX(CapturedAt) FROM dbo.FbOdds WITH (NOLOCK) WHERE OddsType = N'OU'");
            var rec = await ScalarDateTime(conn, "SELECT MAX(RecDate) FROM dbo.Recommendation WITH (NOLOCK)");
            return new HealthDataFreshness
            {
                FbOddsEuLastAt = eu,
                FbOddsOuLastAt = ou,
                RecommendationLastRecDate = rec
            };
        }
        catch (Exception ex)
        {
            return new HealthDataFreshness { Note = ex.GetType().Name + ": " + ex.Message };
        }
    }

    public static bool IsStale(DateTime? lastAt, DateTime nowUtcLocal)
        => lastAt is null || nowUtcLocal - lastAt.Value > StaleAfter;

    private static async Task<DateTime?> ScalarDateTime(SqlConnection conn, string sql)
    {
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = CommandTimeoutSeconds };
        var v = await cmd.ExecuteScalarAsync();
        if (v is null or DBNull) return null;
        return Convert.ToDateTime(v);
    }
}