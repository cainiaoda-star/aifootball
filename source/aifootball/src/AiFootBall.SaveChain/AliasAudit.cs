using AiFootBall.Core.Models;
using AiFootBall.Data;

namespace AiFootBall.SaveChain;

/// <summary>
/// 打印程序目录里覆盖文件的加载结果。不连库，不写官方票。
/// 读取失败时退出 4，编译表保持原样，stdout 仍有可读的失败原因。
/// </summary>
public static class AliasAudit
{
    public static int Run()
    {
        TeamAliases.ResetOverlay();
        TeamAliases.EnsureLoaded();
        var report = TeamAliases.CurrentOverlay;
        Console.WriteLine(report.ToString());
        foreach (var name in new[] { "布拉干蒂诺RB", "布拉干蒂诺RB青年队", "应急甲", "应急乙", "应急丙", "新名甲" })
            WriteProbe(name);
        var patterns = TeamHistoryProbe.LikePatterns("布拉干蒂诺RB青年队");
        Console.WriteLine("HIST 布拉干蒂诺RB青年队 " + string.Join("|", patterns));
        return report.HasReadFailure ? 4 : 0;
    }

    private static void WriteProbe(string name)
    {
        var canon = TeamAliases.Canonical(name);
        Console.WriteLine("PROBE " + name
            + " canonical=" + canon
            + " core=" + TeamNames.CoreKey(name)
            + " same=" + TeamNames.SameIdentity(name, canon));
    }
}
