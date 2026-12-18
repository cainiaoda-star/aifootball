namespace AiFootBall.Core.Models.LottoD3;

public static class LottoD3DirectNumber
{
    public static bool TryParseCsv(string? csv, out int digitH, out int digitT, out int digitU)
    {
        digitH = digitT = digitU = 0;
        if (string.IsNullOrWhiteSpace(csv)) return false;

        var s = csv.Trim();
        if (s.Length == 3 && s.All(char.IsDigit))
            return TryDigits(s[0] - '0', s[1] - '0', s[2] - '0', out digitH, out digitT, out digitU);

        var parts = s.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3) return false;
        if (!int.TryParse(parts[0], out var ih) || !int.TryParse(parts[1], out var it) ||
            !int.TryParse(parts[2], out var iu))
            return false;
        return TryDigits(ih, it, iu, out digitH, out digitT, out digitU);
    }

    public static string ToRedNumbersCsv(int digitH, int digitT, int digitU) =>
        $"{digitH:D2},{digitT:D2},{digitU:D2}";

    private static bool TryDigits(int ih, int it, int iu, out int digitH, out int digitT, out int digitU)
    {
        digitH = ih;
        digitT = it;
        digitU = iu;
        return ih is >= 0 and <= 9 && it is >= 0 and <= 9 && iu is >= 0 and <= 9;
    }
}