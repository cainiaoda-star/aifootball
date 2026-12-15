namespace AiFootBall.Core.Models;

/// <summary>
/// saved 读回约定：VOID 是票型切换留下的审计标记，不是现行草稿。
/// Program /api/bd/ticket-draft/saved 与单测共用此判定，避免接口与测试口径分叉。
/// </summary>
public static class BdTicketSavedRead
{
    public const string VoidStatus = "VOID";

    /// <summary>
    /// 无证据时按当日过关尝试读回（新票型优先；旧键保留兼容）。
    /// 2026-12-15：加入 14/12/11/7/5/4/3/1串1；保留旧 "14串1#13串1" 与 "单关"。
    /// </summary>
    public static readonly string[] PassFallbackOrder =
    {
        "15串1#14串1#13串1", "14串1#13串1",
        "14串1", "13串1", "12串1", "11串1", "10串1", "9串1", "8串1",
        "7串1", "6串1", "5串1", "4串1", "3串1", "2串1", "1串1",
        "单关"
    };

    public static bool IsUsableDraft(TicketRecord? ticket)
        => ticket is not null
           && !string.Equals(ticket.Status, VoidStatus, StringComparison.OrdinalIgnoreCase);

    /// <summary>证据或 GetAsync 读到 VOID 时丢弃，当作无有效草稿。</summary>
    public static TicketRecord? PreferUsable(TicketRecord? ticket)
        => IsUsableDraft(ticket) ? ticket : null;

    /// <summary>无证据回退：扫 pass 键，跳过 VOID，返回第一张可用票。</summary>
    public static async Task<TicketRecord?> ResolveByPassFallbackAsync(
        IBdTicketStore store, DateTime planDate, CancellationToken ct = default)
    {
        foreach (var pass in PassFallbackOrder)
        {
            var ticket = PreferUsable(await store.GetByKeyAsync(planDate.Date, pass, ct));
            if (ticket is not null) return ticket;
        }
        return null;
    }
}
