namespace AiFootBall.Sources;

/// <summary>
/// 500.com / 必发采集上游降级窗口判定（纯函数）。
///
/// 已证实（TokenRefresher / TokenHealthService 注释 + 2026-11-09~11-10 实测）：
/// 夜间约 22:00–次日 08:00，odds.500.com 常对非浏览器客户端整体回 TEOCaptcha，
/// 换 token / 反复 harvest 无效；白天通常恢复。这不是单纯「本地 cookie 过期」。
/// </summary>
public static class TokenUpstreamGuard
{
    /// <summary>本地时辰是否落在已观测的上游降级高发窗口 [22:00, 08:00)。</summary>
    public static bool IsLikelyUpstreamDegradedWindow(DateTime localNow)
    {
        var h = localNow.Hour;
        return h >= 22 || h < 8;
    }

    /// <summary>
    /// 熔断分钟数：基础退避 30→60→120，夜间窗口至少拉到封顶，避免整夜空转弹浏览器。
    /// <paramref name="streakAfterIncrement"/> 为 OpenCircuit 自增后的 streak（≥1）。
    /// </summary>
    public static int ComputeCircuitMinutes(
        int streakAfterIncrement,
        DateTime localNow,
        int baseMinutes = 30,
        int maxMinutes = 120)
    {
        if (streakAfterIncrement < 1) streakAfterIncrement = 1;
        var minutes = baseMinutes << Math.Min(streakAfterIncrement - 1, 4);
        if (minutes > maxMinutes) minutes = maxMinutes;
        if (IsLikelyUpstreamDegradedWindow(localNow) && minutes < maxMinutes)
            minutes = maxMinutes;
        return minutes;
    }

    public static string FailureClassHint(DateTime localNow, bool refreshProvenIneffective)
    {
        if (refreshProvenIneffective && IsLikelyUpstreamDegradedWindow(localNow))
            return "likely-upstream-teo-captcha-night-window";
        if (refreshProvenIneffective)
            return "refresh-proven-ineffective";
        if (IsLikelyUpstreamDegradedWindow(localNow))
            return "night-window-elevated-upstream-risk";
        return "none";
    }
}
