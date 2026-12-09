namespace AiFootBall.SaveChain;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        try
        {
            return await RunAsync(args);
        }
        catch (Exception ex) when (ex.Message.Contains("SaveChain 阻断了外网请求", StringComparison.Ordinal))
        {
            Console.Error.WriteLine(ex.ToString());
            return 5;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 3;
        }
    }

    private static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help")
        {
            PrintHelp();
            return 2;
        }

        var command = args[0];
        if (command == "alias-audit")
            return AliasAudit.Run();
        if (command == "slot-plan")
            return ExtraSlotAccept.Run();
        if (command == "fault-log")
            return FaultLogAccept.Run();
        var map = Parse(args.Skip(1).ToArray());
        var connection = Value(map, "connection");
        var database = Value(map, "database");
        var server = Value(map, "server");
        var rejected = SaveChainGuard.RejectConnection(connection, database, server);
        if (rejected is not null)
        {
            Console.Error.WriteLine(rejected);
            return 2;
        }

        if (command == "guard")
            return await SaveChainRunner.GuardAsync(connection!, database!, server!);
        if (command == "prepare")
            return await SaveChainRunner.PrepareAsync(connection!, database!, server!);
        if (command == "run")
        {
            var scenario = Value(map, "scenario");
            var snapshot = Value(map, "snapshot");
            if (scenario is not ("A" or "B" or "C" or "D" or "E" or "F"))
            {
                Console.Error.WriteLine("run 需要 --scenario A、B、C、D、E 或 F。");
                return 2;
            }
            if (string.IsNullOrWhiteSpace(snapshot))
            {
                Console.Error.WriteLine("run 需要 --snapshot，指向本次快照目录。");
                return 2;
            }
            if (snapshot.Contains(@"\deploy-package\", StringComparison.OrdinalIgnoreCase)
                || snapshot.EndsWith(@"\deploy-package", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine("快照目录不能落在 deploy-package。");
                return 2;
            }
            DateTime? clock = null;
            var clockText = Value(map, "clock");
            if (!string.IsNullOrWhiteSpace(clockText))
            {
                if (!DateTime.TryParse(clockText, out var parsed))
                {
                    Console.Error.WriteLine("--clock 不是时间：" + clockText);
                    return 2;
                }
                clock = parsed;
            }
            return await SaveChainRunner.RunScenarioAsync(
                connection!, database!, server!, scenario, snapshot, clock);
        }
        if (command == "job")
        {
            var scenario = Value(map, "scenario");
            var snapshot = Value(map, "snapshot");
            if (scenario is null || !SaveChainJobs.Names.Contains(scenario))
            {
                Console.Error.WriteLine("job 需要 --scenario " + string.Join("|", SaveChainJobs.Names));
                return 2;
            }
            if (string.IsNullOrWhiteSpace(snapshot))
            {
                Console.Error.WriteLine("job 需要 --snapshot，指向本次快照目录。");
                return 2;
            }
            if (snapshot.Contains(@"\deploy-package\", StringComparison.OrdinalIgnoreCase)
                || snapshot.EndsWith(@"\deploy-package", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine("快照目录不能落在 deploy-package。");
                return 2;
            }
            return await SaveChainJobs.RunAsync(connection!, database!, server!, scenario, snapshot);
        }
        if (command == "alias-gate")
        {
            var baseline = Value(map, "baseline");
            if (string.IsNullOrWhiteSpace(baseline))
            {
                Console.Error.WriteLine("alias-gate 需要 --baseline，指向现网旧 Core.dll。不得使用现网内容根里的文件。");
                return 2;
            }
            var full = Path.GetFullPath(baseline);
            if (full.Contains(@"\deploy-package\app\api\", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine("不得从现网内容根加载旧 Core。");
                return 2;
            }
            return await AliasGate.RunAsync(connection!, database!, server!, full);
        }

        Console.Error.WriteLine("未知命令 " + command);
        PrintHelp();
        return 2;
    }

    private static Dictionary<string, string> Parse(string[] args)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            var token = args[i];
            if (!token.StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
                continue;
            map[token[2..]] = args[++i];
        }
        return map;
    }

    private static string? Value(Dictionary<string, string> map, string key)
        => map.TryGetValue(key, out var value) ? value : null;

    private static void PrintHelp()
    {
        Console.WriteLine("""
            AiFootBall.SaveChain 只做真实 SaveMilkAsync 验收。它不启动 API，也不打开作业。
            guard    --connection "..." --database 专用库 --server @@SERVERNAME
            prepare  同上。只在核对通过的库上执行 schema 目录里的脚本。
            run      同上，再加 --scenario A|B|C|D|E|F --snapshot 目录
            可选 --clock yyyy-MM-ddTHH:mm:ss。不传就用本机时间。
            job      同上，再加 --scenario before-open|recapture-ok|recapture-empty|retry-due|retry-stop|retry-restart|retry-seed|retry-resume|claim-race|claim-publish|lease-recover|confirm-interrupt|superseded|cross-slot --snapshot 目录
            job 调用真实 RecommendAllAndSaveAsync。不设置保存替身，不启动 API。
            alias-gate 同上，再加 --baseline 旧 Core.dll。只核周四001队名闸门，不写官方票。
            alias-audit 不需要连接串。打印程序目录里 team-aliases.overlay.txt 的采用、拒绝和读取失败。
            slot-plan 不需要连接串。静态核额外时段默认关闭模板、成对启停和闸门纯函数，不启调度。
            fault-log 不需要连接串。执行超时和异常文案。这不是真实超时演练。
            退出码：0 通过，2 参数或库名拒绝，3 脚本或未预期异常，4 场景核对失败，5 试图访问外网。
            """);
    }
}
