namespace AiFootBall.Core.Models.LottoD3;

/// <summary>由开奖日三五行推导核心五行与影响元（PDF 辈分/生克摘要）。</summary>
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

    public static CoreDecision Resolve(char day1, char day2, char day3)
    {
        var slots = new[] { day1, day2, day3 };
        // 水克火、火出现在三五行中且与水同列 → 水为核（PDF 摘要）
        if (slots.Contains('W') && slots.Contains('F'))
            return new CoreDecision('W', 'F', "水火同现，水克火，取水为核");
        // 火生土且火土同现
        if (slots.Contains('F') && slots.Contains('T') && !slots.Contains('W'))
            return new CoreDecision('F', 'T', "火土同现，火生土，取火为核");
        // 金克木
        if (slots.Contains('G') && slots.Contains('M'))
            return new CoreDecision('G', 'M', "金木同现，金克木，取金为核");

        // 默认：日尾槽位 day1 + 相生下一位为影响
        var core = day1;
        var influence = slots.FirstOrDefault(x => x != core && KeVictim.GetValueOrDefault(core) == x);
        if (influence == '\0')
            influence = ShengChild.GetValueOrDefault(core, slots[1]);
        return new CoreDecision(core, influence, "三五行默认：日尾为核心，影响元取生克链");
    }
}