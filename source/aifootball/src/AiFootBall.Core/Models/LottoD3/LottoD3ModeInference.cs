namespace AiFootBall.Core.Models.LottoD3;

/// <summary>开奖后反推调节模式与直选位微调（供 DrawExt 回填与回测）。</summary>
public static class LottoD3ModeInference
{
    private static readonly string[] Modes =
    [
        LottoD3AdjustModes.DirectCtrl,
        LottoD3AdjustModes.ShengKe,
        LottoD3AdjustModes.FullOut,
        LottoD3AdjustModes.Balance
    ];

    public sealed record Inference(string ModeCode, string MicroAdjCode);

    public static Inference Infer(
        DateOnly drawDate,
        char actualWxH,
        char actualWxT,
        char actualWxU,
        IReadOnlyList<string?> recentModes)
    {
        var plan = LottoD3PipelinePlanner.Build(drawDate, [], recentModes, null, maxCandidates: 1);
        var actual = new[] { actualWxH, actualWxT, actualWxU };

        foreach (var mode in Modes)
        {
            var (h, t, u, _) = LottoD3WuxingMath.PickFormulaTriple(
                plan.Core.CoreWuxing, plan.Core.InfluenceWuxing, mode, plan.Chain);
            var config = new[] { h, t, u };
            var micro = MatchMicroAdj(config, actual);
            if (micro is not null)
                return new Inference(mode, micro);
        }

        return new Inference(plan.Mode.ModeCode, "NONE");
    }

    private static string? MatchMicroAdj(char[] config, char[] actual)
    {
        if (config[0] == actual[0] && config[1] == actual[1] && config[2] == actual[2]) return "NONE";
        if (config[0] == actual[1] && config[1] == actual[0] && config[2] == actual[2]) return "SWAP_12";
        if (config[0] == actual[2] && config[1] == actual[1] && config[2] == actual[0]) return "SWAP_13";
        if (config[0] == actual[0] && config[1] == actual[2] && config[2] == actual[1]) return "SWAP_23";
        return null;
    }
}