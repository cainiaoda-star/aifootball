using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public sealed class MilkPublishedBoardSelectionTests
{
    [Fact]
    public void SelectLatestSuccess_DoesNotStitchPerMatch()
    {
        var runs = new[]
        {
            new MilkPublishedBoardSelection.PublishedRunCandidate("run-a", "success",
                StartedAt: new DateTime(2026, 12, 20, 10, 0, 0), CreatedAt: new DateTime(2026, 12, 20, 10, 5, 0)),
            new MilkPublishedBoardSelection.PublishedRunCandidate("run-b", "success",
                StartedAt: new DateTime(2026, 12, 20, 12, 0, 0), CreatedAt: new DateTime(2026, 12, 20, 9, 0, 0)),
        };
        var byStart = MilkPublishedBoardSelection.SelectLatestSuccessByStartedAt(runs);
        var byCreated = MilkPublishedBoardSelection.SelectLatestSuccessByCreatedAt(runs);

        Assert.Equal("run-b", byStart);
        Assert.Equal("run-a", byCreated);
    }

    [Fact]
    public void KeepOnlyRun_RemovesPerMatchStitch()
    {
        var rows = new[]
        {
            new Row("m1", "run-a"),
            new Row("m2", "run-b"),
            new Row("m3", "run-a"),
        };
        Assert.True(MilkPublishedBoardSelection.HasPerMatchStitch(rows.Select(r => r.RunId)));
        var kept = MilkPublishedBoardSelection.KeepOnlyRun(rows, "run-a", r => r.RunId);
        Assert.Equal(2, kept.Count);
        Assert.All(kept, r => Assert.Equal("run-a", r.RunId));
    }

    private sealed record Row(string Match, string RunId);
}