using System.Diagnostics;
using System.Text;
using AiFootBall.SaveChain;
using Xunit;

namespace AiFootBall.Tests;

public class OverlayProcessTests
{
    [Fact]
    public void Subprocess_Reads_File_Restart_Delete_And_Read_Failure()
    {
        var stage = Stage();
        var dir = Path.Combine(Path.GetTempPath(), "alias-audit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            CopyTree(stage, dir);
            var file = Path.Combine(dir, "team-aliases.overlay.txt");
            File.WriteAllText(file, """
                # 注释
                应急甲=应急乙
                应急乙=应急丙
                布拉干蒂诺RB=布拉干蒂诺RB青年队
                布拉干蒂诺RB=布拉干萨
                应急甲=应急丁
                甲=甲
                循环甲=循环乙
                循环乙=循环甲
                这行没有等号
                """, new UTF8Encoding(false));

            var first = Run(dir);
            Assert.Equal(0, first.Exit);
            Assert.Contains("应急甲=应急乙", first.Text, StringComparison.Ordinal);
            Assert.Contains("应急乙=应急丙", first.Text, StringComparison.Ordinal);
            Assert.Contains("梯队层次不同", first.Text, StringComparison.Ordinal);
            Assert.Contains("与编译表冲突", first.Text, StringComparison.Ordinal);
            Assert.Contains("与本文件较早一行冲突", first.Text, StringComparison.Ordinal);
            Assert.Contains("不许指向自己", first.Text, StringComparison.Ordinal);
            Assert.Contains("会形成循环", first.Text, StringComparison.Ordinal);
            Assert.Contains("格式不是", first.Text, StringComparison.Ordinal);
            Assert.Contains("PROBE 应急甲 canonical=应急丙", first.Text, StringComparison.Ordinal);
            Assert.Contains("PROBE 布拉干蒂诺RB canonical=巴甘蒂诺", first.Text, StringComparison.Ordinal);
            Assert.Contains("PROBE 布拉干蒂诺RB青年队 canonical=布拉干蒂诺RB青年队", first.Text, StringComparison.Ordinal);
            Assert.Contains("%布拉干蒂诺%青年队%", first.Text, StringComparison.Ordinal);

            File.WriteAllText(file, "新名甲=新名乙\n", new UTF8Encoding(false));
            var second = Run(dir);
            Assert.Equal(0, second.Exit);
            Assert.Contains("PROBE 新名甲 canonical=新名乙", second.Text, StringComparison.Ordinal);
            Assert.Contains("PROBE 应急甲 canonical=应急甲", second.Text, StringComparison.Ordinal);
            Assert.Contains("PROBE 布拉干蒂诺RB canonical=巴甘蒂诺", second.Text, StringComparison.Ordinal);

            File.Delete(file);
            var third = Run(dir);
            Assert.Equal(0, third.Exit);
            Assert.Contains("采用 无", third.Text, StringComparison.Ordinal);
            Assert.Contains("PROBE 应急甲 canonical=应急甲", third.Text, StringComparison.Ordinal);
            Assert.Contains("PROBE 布拉干蒂诺RB canonical=巴甘蒂诺", third.Text, StringComparison.Ordinal);

            File.WriteAllText(file, "应急甲=应急乙\n", new UTF8Encoding(false));
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var denied = Run(dir);
                Assert.Equal(4, denied.Exit);
                Assert.Contains("读取失败", denied.Text, StringComparison.Ordinal);
                Assert.Contains("未改编译表", denied.Text, StringComparison.Ordinal);
                Assert.Contains("PROBE 应急甲 canonical=应急甲", denied.Text, StringComparison.Ordinal);
                Assert.Contains("PROBE 布拉干蒂诺RB canonical=巴甘蒂诺", denied.Text, StringComparison.Ordinal);
                Assert.DoesNotContain("PROBE 应急甲 canonical=应急乙", denied.Text, StringComparison.Ordinal);
            }
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    private static string Stage()
    {
        var config = Path.GetFileName(Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))!);
        var root = FitTraceTests.SourceRoot();
        var dir = Path.Combine(root, "src", "AiFootBall.SaveChain", "bin", config, "net8.0");
        if (!File.Exists(Path.Combine(dir, "AiFootBall.SaveChain.runtimeconfig.json")))
            throw new FileNotFoundException("找不到 SaveChain 输出：" + dir);
        return dir;
    }

    private static void CopyTree(string source, string dest)
    {
        foreach (var path in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(source, path);
            var target = Path.Combine(dest, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(path, target, true);
        }
    }

    private static (int Exit, string Text) Run(string dir)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            WorkingDirectory = dir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        psi.ArgumentList.Add("exec");
        psi.ArgumentList.Add(Path.Combine(dir, "AiFootBall.SaveChain.dll"));
        psi.ArgumentList.Add("alias-audit");
        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        if (!process.WaitForExit(30000))
        {
            process.Kill(true);
            throw new TimeoutException(stderr);
        }
        return (process.ExitCode, stdout + "\n" + stderr);
    }
}
