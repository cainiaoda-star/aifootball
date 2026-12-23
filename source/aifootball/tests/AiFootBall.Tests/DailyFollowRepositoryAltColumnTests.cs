using AiFootBall.Data;
using Xunit;

namespace AiFootBall.Tests;

public sealed class DailyFollowRepositoryAltColumnTests
{
    [Fact]
    public async Task AltColumnEnsure_RetriesAfterFailure_ThenRunsOnceAfterSuccess()
    {
        var gate = new DailyFollowAltColumnEnsure();
        var calls = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await gate.RunOnceAsync(_ =>
            {
                calls++;
                throw new InvalidOperationException("simulated DDL failure");
            }));

        Assert.False(gate.IsEnsured);
        Assert.Equal(1, calls);

        await gate.RunOnceAsync(_ =>
        {
            calls++;
            return Task.CompletedTask;
        });

        Assert.True(gate.IsEnsured);
        Assert.Equal(2, calls);

        await gate.RunOnceAsync(_ =>
        {
            calls++;
            return Task.CompletedTask;
        });

        Assert.Equal(2, calls);
    }

    [Fact]
    public void Repository_GetDayAsync_And_SettlePaths_Call_Ensure_Before_AltColumns()
    {
        var path = Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(), "src", "AiFootBall.Data", "DailyFollowRepository.cs"));
        var src = File.ReadAllText(path);

        Assert.Contains("EnsureAltColumnsSql", src, StringComparison.Ordinal);
        Assert.DoesNotContain("Interlocked.Exchange(ref _altColumnsEnsured", src, StringComparison.Ordinal);
        Assert.Contains("DailyFollowAltColumnEnsure _altColumnEnsure", src, StringComparison.Ordinal);

        foreach (var method in new[]
                 {
                     "GetDayAsync", "SaveDayDiffAsync", "SettleAsync", "SettlePrimaryAltNspfUndecidedAsync"
                 })
        {
            var start = src.IndexOf(method + "(", StringComparison.Ordinal);
            Assert.True(start >= 0, method);
            var nextMethod = src.IndexOf("\n    public ", start + 1, StringComparison.Ordinal);
            if (nextMethod < 0) nextMethod = src.Length;
            var body = src[start..nextMethod];
            Assert.Contains("EnsureAltColumnsAsync", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EnsureAltColumnsSql_Includes_AltReason()
    {
        Assert.Contains("AltReason", DailyFollowRepository.EnsureAltColumnsSql, StringComparison.Ordinal);
        Assert.Contains("COL_LENGTH('dbo.FbDailyFollow','AltReason')", DailyFollowRepository.EnsureAltColumnsSql,
            StringComparison.Ordinal);
    }
}