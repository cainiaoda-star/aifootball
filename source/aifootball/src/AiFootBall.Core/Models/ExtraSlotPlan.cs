namespace AiFootBall.Core.Models;

/// <summary>
/// 既有三对补档：09:10 采集对 09:20 保存，17:30 对 17:40，19:00 对 19:10。
/// 默认全部关闭。不成对就阻断。不新增时刻，也不改 <see cref="MilkBatchGate.CardSlots"/>。
/// </summary>
public static class ExtraSlotPlan
{
    public static readonly (TimeOnly Collect, TimeOnly Save)[] Pairs =
    {
        (new TimeOnly(9, 10), new TimeOnly(9, 20)),
        (new TimeOnly(17, 30), new TimeOnly(17, 40)),
        (new TimeOnly(19, 0), new TimeOnly(19, 10))
    };

    public readonly record struct Entry(string Role, TimeOnly At, bool Enabled);

    /// <summary>
    /// 空列表表示可以保持关闭。启用时采集和保存必须成对，否则返回阻断原因。
    /// 闸门对「成对的新批次」能放行；同一出榜槽里更早的采集，闸门也不会因为多了一个保存时刻就拒绝。
    /// 所以只开保存是方案阻断，不能靠放宽闸门解决。
    /// </summary>
    public static IReadOnlyList<string> Blockers(IReadOnlyList<Entry> entries)
    {
        var errors = new List<string>();
        if (entries.Count != Pairs.Length * 2)
        {
            errors.Add("时刻必须正好是既有三对，不能增删");
            return errors;
        }

        for (var i = 0; i < Pairs.Length; i++)
        {
            var collect = entries[i * 2];
            var save = entries[i * 2 + 1];
            var pair = Pairs[i];
            if (collect.Role != "采集" || collect.At != pair.Collect)
                errors.Add(pair.Collect.ToString("HH:mm") + " 必须是采集");
            if (save.Role != "保存" || save.At != pair.Save)
                errors.Add(pair.Save.ToString("HH:mm") + " 必须是保存");
            if (collect.Enabled != save.Enabled)
                errors.Add(pair.Collect.ToString("HH:mm") + "/" + pair.Save.ToString("HH:mm")
                    + " 必须成对启停，不能只开保存或只开采集");
        }
        return errors;
    }

    /// <summary>成对采集落在保存时刻之前、且仍在当前出榜槽内时，现有闸门放行。不修改闸门。</summary>
    public static bool GateAllowsPairedCapture(TimeOnly collect, TimeOnly save)
    {
        var day = new DateTime(2026, 11, 19);
        var cap = day.Add(collect.ToTimeSpan());
        var runAt = day.Add(save.ToTimeSpan());
        var result = MilkBatchGate.Check(new MilkGateInput
        {
            RunAt = runAt,
            Cap = cap,
            Complete = true,
            Rec = new CardsSyncRec
            {
                TaskName = MilkBatchGate.DailyTask,
                FinishedAt = cap,
                RowsAffected = 12,
                Message = "ok"
            }
        });
        return result.Published && result.Slot == MilkBatchGate.SlotOf(runAt);
    }

    /// <summary>
    /// 17:40 若没有 17:30 的新批次，16:30 的采集仍落在同一个出榜槽里，现有闸门会放行。
    /// 这是「只开保存」必须由方案阻断的原因，不是闸门缺陷。
    /// </summary>
    public static bool GateStillAllowsEarlierCaptureInSameSlot()
    {
        var day = new DateTime(2026, 11, 19);
        var cap = day.AddHours(16).AddMinutes(30);
        var runAt = day.AddHours(17).AddMinutes(40);
        var result = MilkBatchGate.Check(new MilkGateInput
        {
            RunAt = runAt,
            Cap = cap,
            Complete = true,
            Rec = new CardsSyncRec
            {
                TaskName = MilkBatchGate.DailyTask,
                FinishedAt = cap,
                RowsAffected = 12,
                Message = "ok"
            }
        });
        return result.Published && result.Slot == day.AddHours(16).AddMinutes(30);
    }
}
