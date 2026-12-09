using AiFootBall.SaveChain;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// 无库：当前 Core 的引擎必须认周四001，旧 Core 字节必须拒绝。
/// 18 个月库检只在 alias-gate 连隔离库时跑，这里不连库。
/// </summary>
public class AliasGateMemoryTests
{
    [Fact]
    public void CurrentCore_ResolvesBragantino_WithoutNameUnresolved()
    {
        var outcome = AliasGate.EvaluateCurrent(AliasGate.Samples(new DateTime(2026, 11, 19)));
        Assert.True(outcome.Ok, outcome.Log);
        Assert.Contains("new resolve=巴甘蒂诺", outcome.Log, StringComparison.Ordinal);
        Assert.Contains("new name-unresolved=0", outcome.Log, StringComparison.Ordinal);
    }

    [Fact]
    public void BaselineCore_ReproducesNameUnresolved()
    {
        var path = Path.Combine(FitTraceTests.SourceRoot(), "fixtures", "alias-baseline-978d754f", "AiFootBall.Core.dll");
        Assert.True(File.Exists(path), "验收包内没有旧 Core：" + path);
        Assert.DoesNotContain("deploy-package", path, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(AliasGate.BaselineCoreSha, AliasGate.Sha256(path), ignoreCase: true);

        var games = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [AliasGate.Home] = 4,
            [AliasGate.Away] = 0,
            [AliasGate.Youth] = 2,
            [AliasGate.Women] = 2,
            [AliasGate.OtherClub] = 2
        };
        var productDir = AppContext.BaseDirectory;
        var outcome = OldCoreProbe.Evaluate(path, productDir, AliasGate.Samples(new DateTime(2026, 11, 19)), games);
        Assert.True(outcome.Ok, outcome.Log);
        Assert.Contains("team=布拉干蒂诺RB", outcome.Log, StringComparison.Ordinal);
        Assert.Contains("不是新队", outcome.Log, StringComparison.Ordinal);
    }
}
