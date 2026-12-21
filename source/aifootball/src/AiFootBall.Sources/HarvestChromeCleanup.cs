using System.Diagnostics;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace AiFootBall.Sources;

internal static class HarvestChromeCleanup
{
    public const int HarvestCdpPort = 9223;
    public const string ProfileDirName = "aifb-chrome";

    private static readonly Regex ChromePidLine =
        new(@"^CHROME_PID\s+(\d+)\s*$", RegexOptions.Compiled | RegexOptions.Multiline);

    internal delegate IEnumerable<(int Pid, string CommandLine)> ProcessLister();

    internal static ProcessLister? ProcessListerOverride;

    public static int? TryParseChromePidFromOutput(string? output)
    {
        if (string.IsNullOrEmpty(output)) return null;
        var m = ChromePidLine.Match(output);
        return m.Success && int.TryParse(m.Groups[1].Value, out var pid) ? pid : null;
    }

    public static bool CommandLineLooksLikeHarvestChrome(string? commandLine,
        string profileMarker = ProfileDirName)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return false;
        return commandLine.Contains("chrome.exe", StringComparison.OrdinalIgnoreCase)
               && commandLine.Contains(profileMarker, StringComparison.OrdinalIgnoreCase);
    }

    internal enum HarvestFailureKind
    {
        None,
        NoNewToken,
        EdgeOneInteractiveTimeout,
        ScriptFatal
    }

    public static HarvestFailureKind ClassifyHarvestFailure(int exitCode, string output)
    {
        if (output.Contains("TIMEOUT:", StringComparison.Ordinal)
            || (output.Contains("\u4eba\u673a\u9a8c\u8bc1", StringComparison.Ordinal) && exitCode == 2))
            return HarvestFailureKind.EdgeOneInteractiveTimeout;

        if (output.Contains("FATAL", StringComparison.Ordinal) || exitCode == 1)
            return HarvestFailureKind.ScriptFatal;

        if (exitCode == 2)
            return HarvestFailureKind.EdgeOneInteractiveTimeout;

        return HarvestFailureKind.NoNewToken;
    }

    public static bool ApplyHarvestFailurePolicy(HarvestFailureKind kind, Action<string>? log = null)
    {
        if (kind != HarvestFailureKind.EdgeOneInteractiveTimeout) return false;

        var detail = "EdgeOne \u4ea4\u4e92\u5f0f\u4eba\u673a\u9a8c\u8bc1\u5728\u65f6\u9650\u5185\u672a\u5b8c\u6210\uff08\u9700\u771f\u4eba\u524d\u53f0\u52fe\u9009\uff09\uff0c"
                     + "\u5df2\u7ec8\u6b62 harvest \u8fdb\u7a0b\u5e76\u6e05\u7406\u6d4f\u89c8\u5668\uff1b\u8fdb\u5165\u7194\u65ad\u4ee5\u514d\u91cd\u590d\u5f39\u7a97\u3002";
        var opened = TokenRefresher.OpenCircuit();
        var line = opened
            ? detail + $" \u7194\u65ad\u81f3 {TokenRefresher.CircuitUntil:HH:mm}\uff08\u7b2c {TokenRefresher.CircuitStreak} \u6b21\uff09\u3002"
            : detail + " \u5f53\u524d\u5df2\u5728\u7194\u65ad\u671f\u5185\u3002";
        TokenRefresher.NoteForDiagnostics(line);
        log?.Invoke(line);
        return opened;
    }

    public static IEnumerable<int> FindHarvestChromeProcessIds(string profileMarker = ProfileDirName)
    {
        var lister = ProcessListerOverride ?? ListProcessesWindows;
        return lister()
            .Where(p => CommandLineLooksLikeHarvestChrome(p.CommandLine, profileMarker))
            .Select(p => p.Pid)
            .Distinct();
    }

    public static int CleanupStaleHarvestChrome(bool allowWhileRefreshRunning = false, Action<string>? log = null)
    {
        if (!allowWhileRefreshRunning && TokenRefresher.IsRunning)
            return 0;

        var pids = FindHarvestChromeProcessIds().ToList();
        if (pids.Count == 0) return 0;

        var n = KillProcessTrees(pids, log);
        if (n > 0)
            log?.Invoke($"\u5df2\u6e05\u7406 {n} \u4e2a\u6b8b\u7559 harvest Chrome \u8fdb\u7a0b\uff08profile \u542b {ProfileDirName}\uff09");
        return n;
    }

    public static void CleanupAfterHarvestRun(Process? nodeProcess, int? chromePidFromLog, Action<string>? log = null)
    {
        TryKillNodeTree(nodeProcess, log);

        var pids = new HashSet<int>();
        if (chromePidFromLog is int pid && pid > 0) pids.Add(pid);
        foreach (var p in FindHarvestChromeProcessIds()) pids.Add(p);

        if (pids.Count > 0)
            KillProcessTrees(pids, log);
    }

    private static void TryKillNodeTree(Process? nodeProcess, Action<string>? log)
    {
        if (nodeProcess is null || nodeProcess.HasExited) return;
        try
        {
            nodeProcess.Kill(entireProcessTree: true);
            log?.Invoke($"\u5df2\u7ec8\u6b62 harvest node \u8fdb\u7a0b\u6811 pid={nodeProcess.Id}");
        }
        catch (Exception ex)
        {
            log?.Invoke($"\u7ec8\u6b62 harvest node \u5931\u8d25: {ex.Message}");
        }
    }

    public static int KillProcessTrees(IEnumerable<int> pids, Action<string>? log = null)
    {
        var killed = 0;
        foreach (var pid in pids)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                if (proc.HasExited) continue;
                proc.Kill(entireProcessTree: true);
                killed++;
            }
            catch (Exception ex)
            {
                log?.Invoke($"\u7ec8\u6b62 Chrome pid={pid} \u5931\u8d25: {ex.Message}");
            }
        }

        return killed;
    }

    private static IEnumerable<(int Pid, string CommandLine)> ListProcessesWindows()
    {
        if (!OperatingSystem.IsWindows()) yield break;

        Process? ps = null;
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(
                "Get-CimInstance Win32_Process -Filter \"Name='chrome.exe'\" | ForEach-Object { \"{0}`t{1}\" -f $_.ProcessId, ($_.CommandLine ?? '') }");
            ps = Process.Start(psi);
            if (ps is null) yield break;
            var stdout = ps.StandardOutput.ReadToEnd();
            ps.WaitForExit(15000);
            foreach (var raw in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var line = raw.Trim();
                var tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                if (!int.TryParse(line.AsSpan(0, tab), out var pid)) continue;
                yield return (pid, line[(tab + 1)..].Trim());
            }
        }
        finally
        {
            ps?.Dispose();
        }
    }
}