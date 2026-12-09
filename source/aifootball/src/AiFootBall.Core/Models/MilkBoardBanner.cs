using System;

namespace AiFootBall.Core.Models;

/// <summary>页面出榜横幅。失败和跨日跳过都用「本轮未刷新」，不再写「非失败」。</summary>
public static class MilkBoardBanner
{
    public static string Text(
        DateTime salesDate,
        DateTime? publishedAt,
        bool lastAttemptFailed,
        bool lastAttemptSkipped,
        string? lastFailReason,
        string? lastNote,
        string? lastStatus)
    {
        var pub = publishedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? "尚无成功发布";
        var day = salesDate.ToString("yyyy-MM-dd");
        if (lastAttemptFailed || lastAttemptSkipped)
        {
            var why = First(lastFailReason, lastNote, lastStatus)
                      ?? (lastAttemptSkipped ? "skipped" : "failed");
            return $"本轮未刷新（{day}）：{why}。当前榜面实际发布时间：{pub}";
        }
        return $"当前榜面发布时间（{day}）：{pub}";
    }

    private static string? First(params string?[] parts)
    {
        foreach (var p in parts)
        {
            if (!string.IsNullOrWhiteSpace(p))
                return p;
        }
        return null;
    }
}
