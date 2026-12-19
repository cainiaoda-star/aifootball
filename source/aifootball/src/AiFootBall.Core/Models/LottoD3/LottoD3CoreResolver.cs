namespace AiFootBall.Core.Models.LottoD3;

/// <summary>由开奖日三五行推导核心五行与影响元（Skye 干支生克优先，日尾短路其后）。</summary>
public static class LottoD3CoreResolver
{
    private static readonly Dictionary<char, char> ShengChild = new()
    {
        ['W'] = 'M', ['M'] = 'F', ['F'] = 'T', ['T'] = 'G', ['G'] = 'W'
    };

    private static readonly Dictionary<char, char> KeVictim = new()
    {
        ['W'] = 'F', ['F'] = 'G', ['G'] = 'M', ['M'] = 'T', ['T'] = 'W'
    };

    public sealed record CoreDecision(char CoreWuxing, char InfluenceWuxing, string Reason);

    /// <param name="day1">日尾五行</param>
    /// <param name="day2">天干五行</param>
    /// <param name="day3">地支五行</param>
    public static CoreDecision Resolve(char day1, char day2, char day3)
    {
        var slots = new[] { day1, day2, day3 };
        var ganWx = day2;
        var zhiWx = day3;

        // 1. 干支相生 → 核 = 被生方（生者牺牲）
        if (ShengChild.TryGetValue(zhiWx, out var fromZhi) && fromZhi == ganWx)
            return Decision(ganWx, ShengInfluence(ganWx, zhiWx, slots), $"干支相生：{Wx(zhiWx)}生{Wx(ganWx)}，取{Wx(ganWx)}为核");
        if (ShengChild.TryGetValue(ganWx, out var fromGan) && fromGan == zhiWx)
            return Decision(zhiWx, ShengInfluence(zhiWx, ganWx, slots), $"干支相生：{Wx(ganWx)}生{Wx(zhiWx)}，取{Wx(zhiWx)}为核");

        // 2. 干支相克 → 核 = 克者
        if (KeVictim.TryGetValue(ganWx, out var zhiVictim) && zhiVictim == zhiWx)
            return Decision(ganWx, zhiWx, $"干支相克：{Wx(ganWx)}克{Wx(zhiWx)}，取{Wx(ganWx)}为核");
        if (KeVictim.TryGetValue(zhiWx, out var ganVictim) && ganVictim == ganWx)
            return Decision(zhiWx, ganWx, $"干支相克：{Wx(zhiWx)}克{Wx(ganWx)}，取{Wx(zhiWx)}为核");

        // 3. 火土短路（PDF）：火土同现且无水 → 日尾火核，优先于干支同属（例：7 号戊辰 火/土/土）
        if (slots.Contains('F') && slots.Contains('T') && !slots.Contains('W'))
            return new CoreDecision('F', 'T', "火土同现，火生土，取火为核");

        // 4. 干支同五行
        if (ganWx == zhiWx)
        {
            var (core, influence) = PickInfluence(slots, ganWx);
            return Decision(core, influence, $"干支同属{Wx(ganWx)}，取{Wx(ganWx)}为核");
        }

        // 5. 三五行日尾短路（水火 / 金木，仅在上述规则之后）
        if (slots.Contains('W') && slots.Contains('F'))
            return new CoreDecision('W', 'F', "水火同现，水克火，取水为核");
        if (slots.Contains('G') && slots.Contains('M'))
            return new CoreDecision('G', 'M', "金木同现，金克木，取金为核");

        // 6. 默认：日尾为核心
        var tailCore = day1;
        var tailInf = slots.FirstOrDefault(x => x != tailCore && KeVictim.GetValueOrDefault(tailCore) == x);
        if (tailInf == '\0')
            tailInf = ShengChild.GetValueOrDefault(tailCore, slots[1]);
        return new CoreDecision(tailCore, tailInf, "三五行默认：日尾为核心，影响元取生克链");
    }

    /// <summary>走步对比用：无干支生克取核，仅日尾短路 + 日尾默认。</summary>
    public static CoreDecision ResolveLegacy(char day1, char day2, char day3)
    {
        var slots = new[] { day1, day2, day3 };
        if (slots.Contains('W') && slots.Contains('F'))
            return new CoreDecision('W', 'F', "水火同现，水克火，取水为核");
        if (slots.Contains('F') && slots.Contains('T') && !slots.Contains('W'))
            return new CoreDecision('F', 'T', "火土同现，火生土，取火为核");
        if (slots.Contains('G') && slots.Contains('M'))
            return new CoreDecision('G', 'M', "金木同现，金克木，取金为核");

        var core = day1;
        var influence = slots.FirstOrDefault(x => x != core && KeVictim.GetValueOrDefault(core) == x);
        if (influence == '\0')
            influence = ShengChild.GetValueOrDefault(core, slots[1]);
        return new CoreDecision(core, influence, "三五行默认：日尾为核心，影响元取生克链");
    }

    private static CoreDecision Decision(char core, char influence, string reason) =>
        new(core, influence, reason);

    /// <summary>相生时影响元：优先「核所克」（PDF 公式），否则生者，再回落槽位。</summary>
    private static char ShengInfluence(char core, char generator, char[] slots)
    {
        var ke = KeVictim.GetValueOrDefault(core);
        if (ke != '\0' && ke != core)
            return ke;
        if (generator != '\0' && generator != core)
            return generator;
        return PickInfluence(slots, core).Influence;
    }

    private static (char Core, char Influence) PickInfluence(char[] slots, char core)
    {
        var influence = slots.FirstOrDefault(x => x != core && KeVictim.GetValueOrDefault(core) == x);
        if (influence == '\0')
        {
            var other = slots.FirstOrDefault(x => x != core);
            influence = other != '\0'
                ? ShengChild.GetValueOrDefault(core, other)
                : ShengChild.GetValueOrDefault(core, core);
        }
        return (core, influence);
    }

    private static string Wx(char c) => c switch
    {
        'W' => "水",
        'M' => "木",
        'F' => "火",
        'T' => "土",
        'G' => "金",
        _ => c.ToString()
    };

    /// <param name="ganWx">天干五行（DayWuxing2）</param>
    /// <param name="zhiWx">地支五行（DayWuxing3）</param>
    public static string ResolveGanZhiRelation(char ganWx, char zhiWx)
    {
        if (ganWx == zhiWx)
            return LottoD3GanZhiRelations.Same;
        if (ShengChild.TryGetValue(ganWx, out var fromGan) && fromGan == zhiWx)
            return LottoD3GanZhiRelations.HeavenGeneratesEarth;
        if (ShengChild.TryGetValue(zhiWx, out var fromZhi) && fromZhi == ganWx)
            return LottoD3GanZhiRelations.EarthGeneratesHeaven;
        if (KeVictim.TryGetValue(ganWx, out var zhiVictim) && zhiVictim == zhiWx)
            return LottoD3GanZhiRelations.HeavenConquersEarth;
        if (KeVictim.TryGetValue(zhiWx, out var ganVictim) && ganVictim == ganWx)
            return LottoD3GanZhiRelations.EarthConquersHeaven;
        return LottoD3GanZhiRelations.Same;
    }
}