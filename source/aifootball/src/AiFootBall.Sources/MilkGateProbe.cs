using AiFootBall.Core.Models;

namespace AiFootBall.Sources;

/// <summary>
/// <see cref="RecommendationService.EvaluateMilkBatchGateAsync"/> 的无库替身。
/// 采集状态、源站抓取、写回和 SyncLog 都由调用方注入。默认不访问源站、不连库。
/// </summary>
public sealed class MilkGateProbe
{
    public required Func<CancellationToken, Task<(DateTime? Cap, bool Complete, string? Error)>> ReadCapture { get; init; }

    public Func<CancellationToken, Task<BoardFetchResult>>? FetchJc { get; init; }

    public Func<IReadOnlyList<BettingCardRecord>, CancellationToken, Task>? UpsertJc { get; init; }

    public Func<CancellationToken, Task<(CardsSyncRec? Rec, DateTime? PreviousFinishedAt, string? Error)>>? ReadSync { get; init; }
}
