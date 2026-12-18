namespace AiFootBall.Core.Models.LottoD3;

public static class LottoD3DigitPoolBuilder
{
    public sealed record SixCompound(string DigitsCsv, int ExpectedBetCount);

    public static SixCompound BuildSixCompound(char wxH, char wxT, char wxU)
    {
        var digits = LottoD3WuxingMath.DigitsForWuxing(wxH)
            .Concat(LottoD3WuxingMath.DigitsForWuxing(wxT))
            .Concat(LottoD3WuxingMath.DigitsForWuxing(wxU))
            .Distinct()
            .OrderBy(x => x)
            .ToList();
        var csv = string.Join(",", digits);
        var expanded = LottoD3WuxingMath.ExpandDirect(wxH, wxT, wxU, maxCount: 10000);
        return new SixCompound(csv, expanded.Count);
    }
}