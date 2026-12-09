using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using AiFootBall.Core.Models;

// 隔离验收。数据库和真实 HTTP 只在 SQL2025Test 上、对着本轮显式指定的新库执行。
// AiFootBall_Accept_20261119v2 和 AiFootBall_Accept_20261120v3 都已经创建。本执行器拒绝再连接、清空或删除它们。
var outDir = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_OUT");
if (string.IsNullOrWhiteSpace(outDir))
{
    Console.Error.WriteLine("status=未运行 reason=output-directory-missing");
    return 2;
}
var full = Path.GetFullPath(outDir);
if (full.Contains("deploy-package", StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("status=refused reason=output-under-deploy-package");
    return 4;
}
Directory.CreateDirectory(full);

if (Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_SQLCLIENT_CHECK") == "1")
{
    var clientProduct = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_PRODUCT") ?? "";
    // Nested child: SQL probe only, leave copy for parent. Top-level: ExerciseViaChild.
    var nested = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_SQLCLIENT_NESTED") == "1";
    var clientReport = nested
        ? SqlClientBinding.ExerciseIndependent(clientProduct, full, leaveHostForParent: true)
        : SqlClientBinding.ExerciseViaChild(clientProduct, full);
    var hostLeft = Directory.Exists(Path.Combine(full, "sqlclient-precheck-host"))
        || Directory.Exists(Path.Combine(full, "sqlclient-precheck-run", "sqlclient-precheck-host"));
    Console.WriteLine(clientReport);
    Console.WriteLine("precheckHostExists=" + (hostLeft ? "yes" : "no"));
    Console.WriteLine("api5099Exists=" + (Directory.Exists(Path.Combine(full, "api-5099")) ? "yes" : "no"));
    Console.WriteLine("databaseCreated=no");
    Console.WriteLine("httpStarted=no");
    Console.WriteLine("databaseWrites=no");
    if (!nested && hostLeft) return 4;
    // Nested child exits on SQL/windows-client only; parent owns cleanup judgment.
    return SqlClientBinding.IsWindowsClientReport(clientReport) ? 0 : 4;
}

if (Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_SQLCLIENT_OPEN") == "1")
{
    // Nested child body for OpenViaChild: SQL open only; do not self-delete the load copy.
    var openProduct = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_PRODUCT") ?? "";
    var openSql = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_SQL") ?? "";
    var openResult = SqlClientBinding.OpenIndependent(openProduct, openSql, full, leaveHostForParent: true);
    Console.WriteLine("result=" + openResult);
    Console.WriteLine("api5099Exists=" + (Directory.Exists(Path.Combine(full, "api-5099")) ? "yes" : "no"));
    Console.WriteLine("precheckHostExists=" + (Directory.Exists(Path.Combine(full, "sqlclient-precheck-host")) ? "yes" : "no"));
    Console.WriteLine("childCleanup=deferred-to-parent");
    return openResult == "opened" ? 0 : 4;
}

if (Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_SQLCLIENT_OUTCOME_CHECK") == "1")
{
    var outcome = SqlClientBinding.RunOutcomeSelfCheck(full);
    Console.WriteLine(outcome.Report);
    return outcome.Ok ? 0 : 4;
}

if (Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_LIFECYCLE_CHECK") == "1")
{
    var lifeProduct = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_PRODUCT") ?? "";
    var life = HostLifecycle.Verify(lifeProduct, full);
    Console.WriteLine(life.Report);
    return life.Ok ? 0 : 4;
}

if (Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_DRAW_SAVE_NESTED") == "1")
{
    // Child body for SaveViaChild: load sealed copy only; never touch api-5099; leave copy for parent.
    var saveProduct = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_PRODUCT") ?? "";
    var saveSql = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_DRAW_SAVE_SQL") ?? "";
    var saveOption = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_DRAW_SAVE_OPTION") ?? "";
    var saveRun = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_DRAW_SAVE_RUNID") ?? "";
    var saveSalesRaw = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_DRAW_SAVE_SALES") ?? "";
    if (!DateTime.TryParse(saveSalesRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var saveSales))
        saveSales = DateTime.Today.AddDays(2);
    var saveStatus = DrawRoundTrip.SaveIndependent(saveProduct, saveSql, saveSales, saveOption, saveRun, full);
    File.WriteAllText(Path.Combine(full, "draw-save-result.txt"),
        "result=" + saveStatus + Environment.NewLine
        + "loadDir=" + Path.GetFullPath(saveProduct) + Environment.NewLine
        + "api5099Load=" + (DrawRoundTrip.IsApi5099Dir(saveProduct) ? "yes" : "no") + Environment.NewLine
        + "childCleanup=deferred-to-parent" + Environment.NewLine);
    Console.WriteLine("result=" + saveStatus);
    Console.WriteLine("api5099Load=" + (DrawRoundTrip.IsApi5099Dir(saveProduct) ? "yes" : "no"));
    Console.WriteLine("databaseWrites=" + (saveStatus == "published" ? "maybe" : "no"));
    return saveStatus == "published" ? 0 : 4;
}

if (Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_EXIT_CLEANUP_CHECK") == "1")
{
    var exitProduct = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_PRODUCT") ?? "";
    var exitReport = HostLifecycle.VerifyExitCleanupDefaultEntry(exitProduct, full);
    Console.WriteLine(exitReport.Report);
    Console.WriteLine("api5099Exists=" + (Directory.Exists(Path.Combine(full, "api-5099")) ? "yes" : "no"));
    Console.WriteLine("databaseCreated=no");
    Console.WriteLine("httpStarted=probed-then-stopped");
    Console.WriteLine("databaseWrites=no");
    return exitReport.Ok ? 0 : 4;
}

if (Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_DRAW_CHECK") == "1")
{
    var drawProduct = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_PRODUCT") ?? "";
    var market = DrawRoundTrip.Market(drawProduct);
    Console.WriteLine("result=draw-check-not-a-pass");
    Console.WriteLine("market=" + market);
    Console.WriteLine("databaseCreated=no");
    Console.WriteLine("httpStarted=no");
    Console.WriteLine("publishFallback=forbidden");
    return market == "ok" ? 0 : 4;
}

if (Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_PRODUCT_CHECK") == "1")
{
    var checkProduct = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_PRODUCT") ?? "";
    var checkHost = Path.Combine(full, "product-check-host");
    if (Directory.Exists(checkHost)) Directory.Delete(checkHost, true);
    var checkLocked = ProductLaunch.RequireSource(checkProduct, full);
    var checkCopied = checkLocked == "locked" ? ProductLaunch.CopyAndVerify(checkProduct, checkHost, full) : "not-copied";
    var checkProposed = checkCopied == "verified" ? ProductLaunch.ReadProposed(checkProduct) : "not-read";
    HostLifecycle.TryDelete(checkHost);
    Console.WriteLine("result=product-check-not-a-pass");
    Console.WriteLine("sourceLock=" + checkLocked);
    Console.WriteLine("copy=" + checkCopied);
    Console.WriteLine("sealedCoreProposed=" + checkProposed);
    Console.WriteLine("api5099Exists=" + (Directory.Exists(Path.Combine(full, "api-5099")) ? "yes" : "no"));
    Console.WriteLine("databaseCreated=no");
    Console.WriteLine("httpStarted=no");
    Console.WriteLine("publishFallback=forbidden");
    return checkLocked == "locked" && checkCopied == "verified" ? 0 : 4;
}

if (Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_SELFTEST") == "1")
{
    var parsed = AcceptanceGate.ParseExecuted("<Counters executed=\"14\" />");
    var next = AcceptanceGate.NextDatabase;
    var unauthorized = AcceptanceGate.Decide("SQL2025TEST", next, "SQL2025Test", "http://127.0.0.1:5099", next);
    Environment.SetEnvironmentVariable("AIFOOTBALL_ACCEPT_AUTHORIZED", next);
    var allow = AcceptanceGate.Decide("SQL2025TEST", next, "SQL2025Test", "http://127.0.0.1:5099", next);
    var loopback = AcceptanceGate.Decide("SQL2025TEST", next, "127.0.0.1,1433", "http://127.0.0.1:5099", next);
    var blocked = AcceptanceGate.Decide("WINSEV25DATA", next, "127.0.0.1,1433", "http://127.0.0.1:5088", next);
    var previous = AcceptanceGate.Decide("SQL2025TEST", "AiFootBall_Accept_20261119v2", "SQL2025Test", "http://127.0.0.1:5099", "AiFootBall_Accept_20261119v2");
    var closedV3 = AcceptanceGate.Decide("SQL2025TEST", "AiFootBall_Accept_20261120v3", "SQL2025Test", "http://127.0.0.1:5099", "AiFootBall_Accept_20261120v3");
    var closedV4 = AcceptanceGate.Decide("SQL2025TEST", "AiFootBall_Accept_20261120v4", "SQL2025Test", "http://127.0.0.1:5099", "AiFootBall_Accept_20261120v4");
    var closedV5 = AcceptanceGate.Decide("SQL2025TEST", "AiFootBall_Accept_20261120v5", "SQL2025Test", "http://127.0.0.1:5099", "AiFootBall_Accept_20261120v5");
    var closedV6 = AcceptanceGate.Decide("SQL2025TEST", "AiFootBall_Accept_20261120v6", "SQL2025Test", "http://127.0.0.1:5099", "AiFootBall_Accept_20261120v6");
    var closedV7 = AcceptanceGate.Decide("SQL2025TEST", "AiFootBall_Accept_20261120v7", "SQL2025Test", "http://127.0.0.1:5099", "AiFootBall_Accept_20261120v7");
    var closedV8 = ProductLaunch.Decide("SQL2025TEST", "AiFootBall_Accept_20261120v8", "SQL2025Test", "http://127.0.0.1:5099", "AiFootBall_Accept_20261120v8", "AiFootBall_Accept_20261121v10");
    var closedV9 = ProductLaunch.Decide("SQL2025TEST", "AiFootBall_Accept_20261120v9", "SQL2025Test", "http://127.0.0.1:5099", "AiFootBall_Accept_20261120v9", "AiFootBall_Accept_20261121v10");
    Environment.SetEnvironmentVariable("AIFOOTBALL_ACCEPT_AUTHORIZED", "AiFootBall_Accept_20261121v10");
    var productAllow = ProductLaunch.Decide("SQL2025TEST", "AiFootBall_Accept_20261121v10", "SQL2025Test", "http://127.0.0.1:5099", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261121v10");
    var v9AuthRejected = ProductLaunch.Decide("SQL2025TEST", "AiFootBall_Accept_20261121v10", "SQL2025Test", "http://127.0.0.1:5099", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261120v9");
    Environment.SetEnvironmentVariable("AIFOOTBALL_ACCEPT_AUTHORIZED", next);
    var inProcess = AcceptanceGate.Decide("SQL2025TEST", next, "SQL2025Test", "http://127.0.0.1:18080", next);
    Console.WriteLine("result=selftest-not-a-pass");
    Console.WriteLine("dbTestsExecuted=0");
    Console.WriteLine("parsedExecuted=" + parsed);
    Console.WriteLine("allowDecision=" + allow);
    Console.WriteLine("loopbackDecision=" + loopback);
    Console.WriteLine("productionDecision=" + blocked);
    Console.WriteLine("previousDecision=" + previous);
    Console.WriteLine("closedV3Decision=" + closedV3);
    Console.WriteLine("closedV4Decision=" + closedV4);
    Console.WriteLine("closedV5Decision=" + closedV5);
    Console.WriteLine("closedV6Decision=" + closedV6);
    Console.WriteLine("closedV7Decision=" + closedV7);
    Console.WriteLine("closedV8Decision=" + closedV8);
    Console.WriteLine("closedV9Decision=" + closedV9);
    Console.WriteLine("v9AuthRejected=" + v9AuthRejected);
    Console.WriteLine("productAllowDecision=" + productAllow);
    Console.WriteLine("productMode=copy-not-publish");
    Console.WriteLine("drawSample=" + DrawRoundTrip.Sample());
    Console.WriteLine("hashSample=" + ProductLaunch.Sample());
    var resumeOff = ResumeGate.Decide("SQL2025TEST", "127.0.0.1,1433", "http://127.0.0.1:5099", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261121v10", "", "AiFootBall_Accept_20261121v10");
    var resumeOk = ResumeGate.Decide("SQL2025TEST", "127.0.0.1,1433", "http://127.0.0.1:5099", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261121v10");
    var resumeAuth = ResumeGate.Decide("SQL2025TEST", "127.0.0.1,1433", "http://127.0.0.1:5099", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261120v9", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261121v10");
    var resumeHost = ResumeGate.Decide("SQL2025TEST", "SQL2025Test", "http://127.0.0.1:5099", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261121v10");
    var resumeMachine = ResumeGate.Decide("WINSEV25DATA", "127.0.0.1,1433", "http://127.0.0.1:5099", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261121v10", "AiFootBall_Accept_20261121v10");
    Console.WriteLine("resumeOff=" + resumeOff);
    Console.WriteLine("resumeOk=" + resumeOk);
    Console.WriteLine("resumeAuth=" + resumeAuth);
    Console.WriteLine("resumeHost=" + resumeHost);
    Console.WriteLine("resumeMachine=" + resumeMachine);
    Console.WriteLine("defaultMode=refuses-existing-database");
    Console.WriteLine("unauthorizedDecision=" + unauthorized);
    Environment.SetEnvironmentVariable("AIFOOTBALL_ACCEPT_AUTHORIZED", null);
    Console.WriteLine("inProcessDecision=" + inProcess);
    Console.WriteLine("httpMode=real-process-5099");
    Console.WriteLine("nextDatabase=" + next);
    return parsed == 14 && allow == "run" && loopback == "run"
        && blocked.Contains("refused", StringComparison.Ordinal)
        && previous.Contains("refused", StringComparison.Ordinal)
        && closedV3.Contains("refused", StringComparison.Ordinal)
        && closedV4.Contains("refused", StringComparison.Ordinal)
        && closedV5.Contains("refused", StringComparison.Ordinal)
        && closedV6.Contains("refused", StringComparison.Ordinal)
        && closedV7.Contains("refused", StringComparison.Ordinal)
        && closedV8.Contains("refused", StringComparison.Ordinal)
        && closedV9.Contains("refused", StringComparison.Ordinal)
        && v9AuthRejected.Contains("refused", StringComparison.Ordinal)
        && productAllow == "run"
        && DrawRoundTrip.Sample() == "ok"
        && ProductLaunch.Sample() == "ok"
        && resumeOff == "off"
        && resumeOk == "resume"
        && resumeAuth.Contains("refused", StringComparison.Ordinal)
        && resumeHost.Contains("refused", StringComparison.Ordinal)
        && resumeMachine.Contains("refused", StringComparison.Ordinal)
        && unauthorized.Contains("refused", StringComparison.Ordinal)
        && inProcess.Contains("refused", StringComparison.Ordinal) ? 0 : 5;
}

var machine = Environment.MachineName;
var sql = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_SQL") ?? "";
var http = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_HTTP") ?? "";
var project = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_TEST_PROJECT") ?? "";
var productDir = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_PRODUCT") ?? "";
var requested = RequestedDatabase(sql);
var decision = string.IsNullOrWhiteSpace(productDir)
    ? "refused:product-dir-missing"
    : ProductLaunch.Decide(machine, AcceptanceGate.DatabaseName(sql), AcceptanceGate.HostOf(sql), http, requested, Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_AUTHORIZED") ?? "");
var resumeDecision = ResumeGate.Decide(machine, AcceptanceGate.HostOf(sql), http, AcceptanceGate.DatabaseName(sql), Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_AUTHORIZED") ?? "", Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_RESUME") ?? "", requested);
if (!string.IsNullOrWhiteSpace(productDir) && resumeDecision.StartsWith("refused", StringComparison.Ordinal))
    decision = resumeDecision;
var resumeMode = decision == "run" && resumeDecision == "resume";
int executed = 0;
int exitCode = decision == "run" ? 0 : 4;
string dbStatus = decision;
string sqlClient = "not-run";
string httpStatus = decision;
string result = decision == "run" ? "not-run" : "refused";
try
{
if (decision == "run")
{
    if (!resumeMode && (string.IsNullOrWhiteSpace(project) || !File.Exists(project)))
    {
        dbStatus = "未运行";
        httpStatus = "未运行";
        exitCode = 4;
    }
    else
    {
        var identity = VerifyInstance(sql);
        if (identity != "verified")
        {
            dbStatus = identity;
            httpStatus = "not-started";
            result = "refused";
            exitCode = 4;
        }
        else
        {
            var locked = string.IsNullOrWhiteSpace(productDir) ? "locked" : ProductLaunch.RequireSource(productDir, full);
            if (locked != "locked")
            {
                dbStatus = locked;
                httpStatus = "not-started";
                result = "refused";
                exitCode = 4;
            }
            else
            {
            var authorizedProduct = true;
            if (!string.IsNullOrWhiteSpace(productDir))
            {
                var proposed = ProductLaunch.ReadProposed(productDir);
                File.WriteAllText(Path.Combine(full, "product-authorization.txt"),
                    "sealedCoreProposed=" + proposed + Environment.NewLine
                    + "requestedDatabase=" + requested + Environment.NewLine
                    + "publishFallback=forbidden" + Environment.NewLine
                    + "hostPrepared=not-yet" + Environment.NewLine);
                if (!string.Equals(proposed, requested, StringComparison.Ordinal))
                {
                    File.AppendAllText(Path.Combine(full, "product-authorization.txt"),
                        "databaseCreated=no" + Environment.NewLine
                        + "httpStarted=no" + Environment.NewLine
                        + "drawRoundTrip=not-started" + Environment.NewLine
                        + "reason=封存产品只授权 " + proposed + "。请求的库没有创建，进程没有启动，没有退回源码构建。" + Environment.NewLine);
                    dbStatus = "refused:sealed-product-authorizes-" + proposed;
                    httpStatus = "not-started";
                    result = "refused";
                    exitCode = 4;
                    authorizedProduct = false;
                }
            }
            if (!authorizedProduct)
            {
            }
            else if (resumeMode && (File.Exists(Path.Combine(full, "isolated-acceptance-status.txt")) || File.Exists(Path.Combine(full, "draw-roundtrip.txt"))))
            {
                dbStatus = "refused:log-directory-not-new";
                httpStatus = "not-started";
                result = "refused";
                exitCode = 4;
            }
            else if (Directory.Exists(Path.Combine(full, "api-5099")))
            {
                dbStatus = "refused:host-already-present";
                httpStatus = "not-started";
                result = "refused";
                exitCode = 4;
            }
            else
            {
            HostLifecycle.Mark(full, "precheck-start");
            sqlClient = SqlClientBinding.OpenViaChild(productDir, sql, full);
            HostLifecycle.Mark(full, "precheck-end=" + sqlClient);
            if (sqlClient != "opened")
            {
                dbStatus = sqlClient;
                httpStatus = "not-started";
                result = "refused";
                exitCode = 4;
            }
            else if (Directory.Exists(Path.Combine(full, "api-5099")))
            {
                dbStatus = "refused:precheck-occupied-host";
                httpStatus = "not-started";
                result = "refused";
                exitCode = 4;
            }
            else if (resumeMode)
            {
                    var present = RequireExistingDatabase(sql, requested);
                    if (present != "present")
                    {
                        dbStatus = present;
                        httpStatus = "not-started";
                        result = "refused";
                        exitCode = 6;
                    }
                    else
                    {
                        var backed = BackupDatabase(sql, requested, full);
                        if (backed != "backed-up")
                        {
                            dbStatus = backed;
                            httpStatus = "not-started";
                            result = "refused";
                            exitCode = 6;
                        }
                        else
                        {
                            var snap = SnapshotRows(sql, full);
                            WriteSettleScope(full);
                            if (snap != "snapshotted")
                            {
                                dbStatus = snap;
                                httpStatus = "not-started";
                                result = "refused";
                                exitCode = 6;
                            }
                            else
                            {
                                var httpRun = StartRealApi(project, full, sql, requested, resumeOnly: true);
                                httpStatus = httpRun.Detail;
                                exitCode = httpRun.ExitCode;
                                result = httpRun.ExitCode == 0 ? "passed" : "failed";
                                File.WriteAllText(Path.Combine(full, "http-exit.txt"), httpRun.ExitCode.ToString(CultureInfo.InvariantCulture));
                            }
                        }
                    }
            }
            else
            {
            var prepared = PrepareDatabase(sql, requested);
            if (prepared != "created")
            {
                dbStatus = prepared;
                httpStatus = "not-started";
                exitCode = 6;
            }
            else
            {
                var dbRun = Run(project, full, "FullyQualifiedName~FitTraceDbTests", "db.trx", created: true, requested, sql);
                executed = dbRun.Executed;
                dbStatus = "exit=" + dbRun.ExitCode;
                File.WriteAllText(Path.Combine(full, "db-exit.txt"), dbRun.ExitCode.ToString(CultureInfo.InvariantCulture));
                if (dbRun.ExitCode != 0 || dbRun.Executed != 14)
                {
                    httpStatus = "not-started";
                    result = "failed";
                    exitCode = dbRun.ExitCode == 0 ? 5 : dbRun.ExitCode;
                }
                else
                {
                    var httpRun = StartRealApi(project, full, sql, requested);
                    httpStatus = httpRun.Detail;
                    exitCode = httpRun.ExitCode;
                    result = httpRun.ExitCode == 0 ? "passed" : "failed";
                    File.WriteAllText(Path.Combine(full, "http-exit.txt"), httpRun.ExitCode.ToString(CultureInfo.InvariantCulture));
                }
            }
            }
            }
            }
        }
    }
}
}
catch (Exception ex)
{
    File.WriteAllText(Path.Combine(full, "executor-error.txt"), ex.ToString());
    dbStatus = dbStatus == decision ? "exception" : dbStatus;
    httpStatus = "exception-before-status";
    result = "failed";
    exitCode = 7;
}

var lines = new[]
{
    "machine=" + machine,
    "databaseStatus=" + dbStatus,
    "httpStatus=" + httpStatus,
    "databaseName=" + (AcceptanceGate.DatabaseName(sql).Length == 0 ? "absent" : AcceptanceGate.DatabaseName(sql)),
    "requiredDatabase=" + requested,
    "previousDatabase=" + (string.IsNullOrWhiteSpace(productDir)
        ? "AiFootBall_Accept_20261119v2,AiFootBall_Accept_20261120v3,AiFootBall_Accept_20261120v4,AiFootBall_Accept_20261120v5,AiFootBall_Accept_20261120v6,AiFootBall_Accept_20261120v7"
        : "AiFootBall_Accept_20261119v2,AiFootBall_Accept_20261120v3,AiFootBall_Accept_20261120v4,AiFootBall_Accept_20261120v5,AiFootBall_Accept_20261120v6,AiFootBall_Accept_20261120v7,AiFootBall_Accept_20261120v8"),
    "proposedDatabase=" + (string.IsNullOrWhiteSpace(productDir) ? AcceptDatabase.Proposed : ProductLaunch.Database),
    "productMode=" + (string.IsNullOrWhiteSpace(productDir) ? "unset" : "sealed-copy"),
    "publishFallback=forbidden",
    "sqlClient=" + sqlClient,
    "resume=" + (resumeMode ? "yes" : "no"),
    "settleScope=" + (resumeMode ? "whole-database" : "not-this-run"),
    "databaseCreated=" + (resumeMode ? "no" : "see-databaseStatus"),
    "authorized=" + (string.IsNullOrWhiteSpace(productDir)
        ? (AcceptDatabase.Authorized(requested) ? "yes" : "no")
        : (decision == "run" ? "yes" : "no")),
    "chains=" + (resumeMode ? "skipped-already-passed" : (decision == "run" ? (result == "passed" ? httpStatus : "failed") : "未测")),
    "chainReason=" + (decision == "run" ? "executed" : decision),
    "collect=not-called",
    "publish=not-called",
    "dbTestsExecuted=" + Math.Max(executed, 0),
    "processExit=" + exitCode,
    "result=" + result,
    "httpMode=real-process-5099",
    "acceptanceKind=" + AcceptanceKind(full),
    "sealedProductCore=" + ProductLaunch.CoreHash
};
File.WriteAllText(Path.Combine(full, "isolated-acceptance-status.txt"), string.Join(Environment.NewLine, lines) + Environment.NewLine);
File.WriteAllText(Path.Combine(full, "executor-exit.txt"), exitCode.ToString(CultureInfo.InvariantCulture));
Console.WriteLine(string.Join(Environment.NewLine, lines));
return exitCode;

static string AcceptanceKind(string outDir)
{
    var path = Path.Combine(outDir, "acceptance-object.txt");
    if (!File.Exists(path)) return "not-started";
    foreach (var line in File.ReadAllLines(path))
        if (line.StartsWith("acceptanceKind=", StringComparison.Ordinal))
            return line["acceptanceKind=".Length..];
    return "unlabeled";
}

static string RequestedDatabase(string sql)
{
    var named = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_DATABASE");
    var fromSql = AcceptanceGate.DatabaseName(sql);
    if (string.IsNullOrWhiteSpace(named))
        return fromSql.Length == 0 ? AcceptanceGate.NextDatabase : fromSql;
    return named.Trim();
}

static string VerifyInstance(string sql)
{
    var builder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(sql) { InitialCatalog = "master", TrustServerCertificate = true };
    using var conn = new Microsoft.Data.SqlClient.SqlConnection(builder.ConnectionString);
    conn.Open();
    using var probe = conn.CreateCommand();
    probe.CommandText = "SELECT CONVERT(nvarchar(256), SERVERPROPERTY('ServerName')), CONVERT(nvarchar(256), @@SERVERNAME)";
    using var reader = probe.ExecuteReader();
    if (!reader.Read()) return "refused:instance-identity";
    var server = reader.IsDBNull(0) ? "" : reader.GetString(0);
    var at = reader.IsDBNull(1) ? "" : reader.GetString(1);
    return server.Contains("SQL2025Test", StringComparison.OrdinalIgnoreCase)
        && at.Contains("SQL2025Test", StringComparison.OrdinalIgnoreCase)
        ? "verified" : "refused:instance-identity";
}

static string PrepareDatabase(string sql, string name)
{
    if (AcceptanceGate.Forbidden(name)) return "refused:database";
    if (!AcceptDatabase.Authorized(name)) return "refused:not-authorized";
    var builder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(sql) { InitialCatalog = "master", TrustServerCertificate = true };
    using var conn = new Microsoft.Data.SqlClient.SqlConnection(builder.ConnectionString);
    conn.Open();
    using var probe = conn.CreateCommand();
    probe.CommandText = "SELECT DB_ID(@name)";
    probe.Parameters.AddWithValue("@name", name);
    var id = probe.ExecuteScalar();
    if (id is not null and not DBNull)
        return "stopped:database-already-exists";
    using var create = conn.CreateCommand();
    create.CommandText = "CREATE DATABASE [" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";
    create.ExecuteNonQuery();
    return "created";
}

static string RequireExistingDatabase(string sql, string name)
{
    if (!string.Equals(name, ResumeGate.Database, StringComparison.Ordinal)) return "refused:database";
    if (!AcceptDatabase.Authorized(name)) return "refused:not-authorized";
    var builder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(sql) { InitialCatalog = "master", TrustServerCertificate = true };
    using var conn = new Microsoft.Data.SqlClient.SqlConnection(builder.ConnectionString);
    conn.Open();
    using var probe = conn.CreateCommand();
    probe.CommandText = "SELECT DB_ID(@name)";
    probe.Parameters.AddWithValue("@name", name);
    var id = probe.ExecuteScalar();
    return id is null or DBNull ? "stopped:database-missing" : "present";
}

static string BackupDatabase(string sql, string name, string outDir)
{
    if (!string.Equals(name, ResumeGate.Database, StringComparison.Ordinal)) return "refused:database";
    var backupRoot = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_BACKUP_DIR") ?? "";
    if (string.IsNullOrWhiteSpace(backupRoot)) return "refused:backup-dir-missing";
    var root = Path.GetFullPath(backupRoot.Trim());
    if (!Directory.Exists(root)) return "refused:backup-dir-missing";
    var logRoot = Path.GetFullPath(outDir);
    if (root.StartsWith(logRoot, StringComparison.OrdinalIgnoreCase)
        || logRoot.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        return "refused:backup-dir-must-differ-from-out";
    var path = Path.Combine(root, "v10-before-resume.bak");
    if (File.Exists(path)) return "refused:backup-already-exists";
    File.WriteAllText(Path.Combine(outDir, "backup-target.txt"),
        "backupDir=" + root + Environment.NewLine + "backupFile=" + path + Environment.NewLine);
    var builder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(sql) { InitialCatalog = "master", TrustServerCertificate = true };
    using var conn = new Microsoft.Data.SqlClient.SqlConnection(builder.ConnectionString);
    conn.Open();
    using var cmd = conn.CreateCommand();
    cmd.CommandTimeout = 600;
    cmd.CommandText = "BACKUP DATABASE [" + name.Replace("]", "]]", StringComparison.Ordinal) + "] TO DISK = @path WITH COPY_ONLY, INIT, CHECKSUM";
    var disk = cmd.CreateParameter();
    disk.ParameterName = "@path";
    disk.Value = path;
    cmd.Parameters.Add(disk);
    cmd.ExecuteNonQuery();
    return File.Exists(path) ? "backed-up" : "backup-missing";
}

static string SnapshotRows(string sql, string outDir)
{
    try
    {
        using var conn = new Microsoft.Data.SqlClient.SqlConnection(sql);
        conn.Open();
        WriteQuery(conn, "SELECT PickId, PickDate, RunId, PlayType, OptionCode, Hit, SettledAt, MatchId, DivergenceNote FROM dbo.FbMilkPick ORDER BY PickId", Path.Combine(outDir, "snapshot-milk.tsv"));
        WriteQuery(conn, "SELECT MatchId, HomeScore, AwayScore, Status, Handicap, MatchTime FROM dbo.FbMatch ORDER BY MatchId", Path.Combine(outDir, "snapshot-match.tsv"));
        WriteQuery(conn, "SELECT RecId, MatchId, MatchNo, RecResult, Hit, ActualScore, Handicap, HandicapHit FROM dbo.Recommendation WHERE Hit IS NULL ORDER BY RecId", Path.Combine(outDir, "snapshot-recommendation.tsv"));
        WriteQuery(conn, "SELECT (SELECT COUNT(*) FROM dbo.FbMilkPick) AS milkRows, (SELECT COUNT(*) FROM dbo.FbMilkPick WHERE Hit IS NULL) AS milkUnsettled, (SELECT COUNT(*) FROM dbo.Recommendation WHERE Hit IS NULL) AS recommendationUnsettled", Path.Combine(outDir, "snapshot-counts.tsv"));
        return "snapshotted";
    }
    catch (Exception ex)
    {
        File.WriteAllText(Path.Combine(outDir, "snapshot-error.txt"), ex.ToString());
        return "snapshot-failed";
    }
}

static void WriteQuery(Microsoft.Data.SqlClient.SqlConnection conn, string sql, string path)
{
    using var cmd = conn.CreateCommand();
    cmd.CommandText = sql;
    using var reader = cmd.ExecuteReader();
    using var writer = new StreamWriter(path, false, new System.Text.UTF8Encoding(false));
    var headers = new string[reader.FieldCount];
    for (var i = 0; i < reader.FieldCount; i++) headers[i] = reader.GetName(i);
    writer.WriteLine(string.Join("\t", headers));
    while (reader.Read())
    {
        var cells = new string[reader.FieldCount];
        for (var i = 0; i < reader.FieldCount; i++)
            cells[i] = reader.IsDBNull(i) ? "" : reader.GetValue(i).ToString()?.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ') ?? "";
        writer.WriteLine(string.Join("\t", cells));
    }
}

static void WriteSettleScope(string outDir)
{
    File.WriteAllText(Path.Combine(outDir, "settle-scope.txt"),
        "settleScope=whole-database" + Environment.NewLine
        + "entry=POST /api/recommend/settle" + Environment.NewLine
        + "behavior=RecommendationService.SettleAsync settles every unsettled Recommendation that already has a finished result, then the ticket ledger, veto rows, and every FbMilkPick whose Hit is null and whose match has scores or whose kickoff is at least 150 minutes ago." + Environment.NewLine
        + "not-append-only=yes" + Environment.NewLine
        + "effect=Other qualifying unsettled test tickets already in AiFootBall_Accept_20261121v10 are updated. This run does not append only the two new NSPF rows." + Environment.NewLine
        + "runHit=resume-v10-nspf-option-1" + Environment.NewLine
        + "runMiss=resume-v10-nspf-option-0" + Environment.NewLine);
}

static (int ExitCode, int Executed) Run(string project, string outDir, string filter, string trxName, bool created, string database, string sql)
{
    var psi = new System.Diagnostics.ProcessStartInfo("dotnet")
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false
    };
    if (created) psi.Environment["AIFOOTBALL_ACCEPT_CREATED"] = "1";
    psi.Environment["AIFOOTBALL_ACCEPT_DATABASE"] = database;
    psi.Environment["AIFOOTBALL_FITTRACE_CONN"] = sql;
    psi.Environment["AIFOOTBALL_FITTRACE_INSTANCE"] = "SQL2025Test";
    psi.ArgumentList.Add("test");
    psi.ArgumentList.Add(project);
    psi.ArgumentList.Add("-c");
    psi.ArgumentList.Add("Release");
    psi.ArgumentList.Add("--filter");
    psi.ArgumentList.Add(filter);
    psi.ArgumentList.Add("--logger");
    psi.ArgumentList.Add("trx;LogFileName=" + trxName);
    psi.ArgumentList.Add("--results-directory");
    psi.ArgumentList.Add(outDir);
    using var process = System.Diagnostics.Process.Start(psi);
    if (process is null) return (-1, -1);
    var stdout = Pump(process.StandardOutput, Path.Combine(outDir, "db-stdout.txt"));
    var stderr = Pump(process.StandardError, Path.Combine(outDir, "db-stderr.txt"));
    var started = DateTime.UtcNow;
    process.WaitForExit();
    WaitPumps(stdout, stderr, Path.Combine(outDir, "db-pump-error.txt"));
    File.WriteAllText(Path.Combine(outDir, "db-process.txt"),
        "exit=" + process.ExitCode.ToString(CultureInfo.InvariantCulture)
        + Environment.NewLine + "startedUtc=" + started.ToString("o", CultureInfo.InvariantCulture)
        + Environment.NewLine + "elapsedMs=" + (DateTime.UtcNow - started).TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture)
        + Environment.NewLine);
    var trx = Path.Combine(outDir, trxName);
    var executed = File.Exists(trx) ? AcceptanceGate.ParseExecuted(File.ReadAllText(trx)) : -1;
    return (process.ExitCode, executed);
}

static (int ExitCode, string Detail) StartRealApi(string testProject, string outDir, string sql, string database, bool resumeOnly = false)
{
    if (AcceptanceGate.Forbidden(database)
        || (!sql.Contains("Database=" + database, StringComparison.Ordinal)
            && !sql.Contains("Initial Catalog=" + database, StringComparison.Ordinal)))
        return (4, "refused:database");
    var host = AcceptanceGate.HostOf(sql);
    if (host.Contains("5088", StringComparison.Ordinal) || host.Contains("192.168.", StringComparison.Ordinal))
        return (4, "refused:production-endpoint");
    var product = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_PRODUCT");
    var productMode = !string.IsNullOrWhiteSpace(product);
    var publish = Path.Combine(outDir, "api-5099");
    if (!productMode) return (4, "refused:publish-forbidden");
    HostLifecycle.Mark(outDir, "host-prepare-start");
    if (Directory.Exists(publish))
        return (4, "refused:host-already-present");
    var copied = ProductLaunch.CopyAndVerify(product!, publish, outDir);
    if (copied != "verified") return (4, copied);
    HostLifecycle.Mark(outDir, "host-prepare-verified");
    File.AppendAllText(Path.Combine(outDir, "product-authorization.txt"),
        "hostPrepared=once" + Environment.NewLine
        + "hostPath=" + publish + Environment.NewLine);
    var exe = Path.Combine(publish, "AiFootBall.Api.exe");
    var dll = Path.Combine(publish, "AiFootBall.Api.dll");
    System.Diagnostics.ProcessStartInfo psi;
    if (File.Exists(exe)) psi = new System.Diagnostics.ProcessStartInfo(exe);
    else if (File.Exists(dll)) psi = new System.Diagnostics.ProcessStartInfo("dotnet") { ArgumentList = { dll } };
    else return (5, "api-host-missing");
    psi.WorkingDirectory = publish;
    psi.UseShellExecute = false;
    psi.RedirectStandardOutput = true;
    psi.RedirectStandardError = true;
    psi.Environment["AIFOOTBALL_ISOLATE"] = "1";
    psi.Environment["AIFOOTBALL_PORT"] = "5099";
    psi.Environment["AIFOOTBALL_CONN"] = sql;
    psi.Environment["AIFOOTBALL_ACCEPT_DATABASE"] = database;
    var authorized = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_AUTHORIZED");
    if (!string.IsNullOrWhiteSpace(authorized))
        psi.Environment["AIFOOTBALL_ACCEPT_AUTHORIZED"] = authorized;
    psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
    var started = DateTime.UtcNow;
    File.WriteAllText(Path.Combine(outDir, "api-started-at.txt"), started.ToString("o", CultureInfo.InvariantCulture));
    HostLifecycle.Mark(outDir, "host-start");
    var apiProcess = System.Diagnostics.Process.Start(psi);
    if (apiProcess is null) return (5, "api-not-started");
    File.WriteAllText(Path.Combine(outDir, "api-pid.txt"), apiProcess.Id.ToString(CultureInfo.InvariantCulture));
    var stdout = Pump(apiProcess.StandardOutput, Path.Combine(outDir, "api-stdout.txt"));
    var stderr = Pump(apiProcess.StandardError, Path.Combine(outDir, "api-stderr.txt"));
    Exception? lastError = null;
    var attempts = new List<string>();
    string health = "";
    string db = "";
    var ready = false;
    var outcome = (ExitCode: 5, Detail: "http-failed");
    var cleanupFail = new List<string>();
    var cleaned = false;
    try
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        for (var i = 0; i < 30 && !apiProcess.HasExited; i++)
        {
            Thread.Sleep(1000);
            var at = DateTime.UtcNow;
            try
            {
                var healthResponse = client.GetAsync("http://127.0.0.1:5099/api/health").GetAwaiter().GetResult();
                var healthBody = healthResponse.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                health = "status=" + ((int)healthResponse.StatusCode).ToString(CultureInfo.InvariantCulture) + Environment.NewLine + healthBody;
                var dbResponse = client.GetAsync("http://127.0.0.1:5099/api/isolate/db").GetAwaiter().GetResult();
                var dbBody = dbResponse.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                db = "status=" + ((int)dbResponse.StatusCode).ToString(CultureInfo.InvariantCulture) + Environment.NewLine + dbBody;
                ready = healthResponse.IsSuccessStatusCode && dbResponse.IsSuccessStatusCode
                    && (healthBody.Contains("\"status\":\"ok\"", StringComparison.OrdinalIgnoreCase)
                        || healthBody.Contains("\"status\": \"ok\"", StringComparison.OrdinalIgnoreCase))
                    && dbBody.StartsWith(database + "\t", StringComparison.Ordinal)
                    && dbBody.Contains("SQL2025Test", StringComparison.OrdinalIgnoreCase);
                attempts.Add(i.ToString(CultureInfo.InvariantCulture) + "\t" + at.ToString("o", CultureInfo.InvariantCulture)
                    + "\t" + ((int)healthResponse.StatusCode).ToString(CultureInfo.InvariantCulture)
                    + "\t" + health.Length.ToString(CultureInfo.InvariantCulture));
                if (ready) break;
            }
            catch (Exception ex)
            {
                lastError = ex;
                health = ex.ToString();
                attempts.Add(i.ToString(CultureInfo.InvariantCulture) + "\t" + at.ToString("o", CultureInfo.InvariantCulture) + "\t" + ex.GetType().Name + "\t" + ex.Message);
            }
        }
        File.WriteAllText(Path.Combine(outDir, "http-health.txt"), health);
        File.WriteAllText(Path.Combine(outDir, "http-db.txt"), db);
        File.WriteAllLines(Path.Combine(outDir, "http-attempts.txt"), attempts);
        File.WriteAllText(Path.Combine(outDir, "http-timing.txt"),
            "startedUtc=" + started.ToString("o", CultureInfo.InvariantCulture)
            + Environment.NewLine + "elapsedMs=" + (DateTime.UtcNow - started).TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture)
            + Environment.NewLine + "attempts=" + attempts.Count.ToString(CultureInfo.InvariantCulture)
            + Environment.NewLine + "processExited=" + apiProcess.HasExited.ToString()
            + Environment.NewLine);
        if (lastError is not null)
            File.WriteAllText(Path.Combine(outDir, "http-error.txt"), lastError.ToString());
        if (!ready || apiProcess.HasExited)
            outcome = (5, "http-failed");
        else
        {
            HostLifecycle.Mark(outDir, "health-ok");
            File.WriteAllText(Path.Combine(outDir, "http-startup.txt"), "health-and-db-are-startup-only");
            if (resumeOnly)
            {
                File.WriteAllText(Path.Combine(outDir, "chain-result.txt"),
                    "chains=skipped-already-passed" + Environment.NewLine
                    + "reason=v10-prior-results-kept" + Environment.NewLine
                    + "dbTestsExecuted=0" + Environment.NewLine
                    + "databaseCreated=no" + Environment.NewLine);
                // Save loads sealed product via child copy — never ALC-load api-5099 (publish).
                var draw = DrawRoundTrip.Run(client, product!, sql, outDir, "resume-v10-nspf-option-1", "resume-v10-nspf-option-0");
                outcome = draw == "ok" ? (0, "resume-draw-ok") : (5, draw);
            }
            else
            {
                var chains = RunChains(client, outDir);
                if (!chains.Ok)
                    outcome = (chains.Code, chains.Detail);
                else if (productMode)
                {
                    var draw = DrawRoundTrip.Run(client, product!, sql, outDir);
                    outcome = draw == "ok" ? (0, "chains-ok") : (5, draw);
                }
                else
                    outcome = (0, "chains-ok");
            }
        }
    }
    catch (Exception ex)
    {
        File.WriteAllText(Path.Combine(outDir, "http-error.txt"), ex.ToString());
        File.WriteAllText(Path.Combine(outDir, "chain-result.txt"), "chains-failed" + Environment.NewLine + "fields=exception" + Environment.NewLine + ex);
        outcome = (7, "http-exception");
    }
    finally
    {
        WaitPumps(stdout, stderr, Path.Combine(outDir, "api-pump-error.txt"));
        cleaned = HostLifecycle.StopAndReleaseHost(apiProcess, publish, outDir, cleanupFail);
        File.WriteAllText(Path.Combine(outDir, "api-exit-code.txt"), apiProcess.HasExited ? apiProcess.ExitCode.ToString(CultureInfo.InvariantCulture) : "running");
        File.WriteAllText(Path.Combine(outDir, "api-exited.txt"), apiProcess.HasExited ? "yes" : "no");
        if (!cleaned)
            File.WriteAllLines(Path.Combine(outDir, "exit-cleanup-fail.txt"), cleanupFail);
    }
    // Default entry: cleanup failure is a hard refuse; do not rename-as-delete.
    if (!cleaned)
        return (5, "exit-cleanup-host-retained");
    return outcome;
}

static (int Code, string Body, string Error) Call(Func<HttpResponseMessage> send)
{
    try
    {
        var response = send();
        var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        return ((int)response.StatusCode, body, "");
    }
    catch (Exception ex)
    {
        return (0, "", ex.ToString());
    }
}

static (bool Ok, int Code, string Detail) RunChains(HttpClient client, string outDir)
{
    var date = "2026-11-20";
    var baseUrl = "http://127.0.0.1:5099";
    (bool Ok, int Code, string Body) Take(string file, Func<HttpResponseMessage> send)
    {
        var got = Call(send);
        var text = "status=" + got.Code.ToString(CultureInfo.InvariantCulture) + Environment.NewLine + got.Body;
        if (got.Error.Length > 0)
            text += Environment.NewLine + "exception=" + Environment.NewLine + got.Error;
        File.WriteAllText(Path.Combine(outDir, file), text);
        var success = got.Error.Length == 0 && got.Code >= 200 && got.Code <= 299;
        return (success, got.Code == 0 ? 7 : got.Code, got.Body);
    }
    var httpFailed = new List<string>();
    void Keep(string file, (bool Ok, int Code, string Body) got)
    {
        if (!got.Ok) httpFailed.Add(file + " status=" + got.Code.ToString(CultureInfo.InvariantCulture));
    }
    var seed = Take("chain-seed.txt", () => client.PostAsync(baseUrl + "/api/isolate/jingcai-chains?date=" + date, new StringContent("")).GetAwaiter().GetResult());
    Keep("chain-seed.txt", seed);
    var history = Take("chain-history.txt", () => client.GetAsync(baseUrl + "/api/recommend/history?date=" + date).GetAwaiter().GetResult());
    Keep("chain-history.txt", history);
    var picks = Take("chain-picks.txt", () => client.GetAsync(baseUrl + "/api/milk/picks?date=" + date).GetAwaiter().GetResult());
    Keep("chain-picks.txt", picks);
    (bool Ok, string Detail) read;
    try { read = JingcaiPicksReadCheck.Compare(seed.Body, picks.Body, date); }
    catch (Exception ex) { read = (false, "actual=" + picks.Body + " expected=four-plays reason=" + ex.GetType().Name); }
    File.WriteAllText(Path.Combine(outDir, "chain-read.txt"), read.Detail);
    var board = Take("chain-board.txt", () => client.GetAsync(baseUrl + "/api/milk/board-status?date=" + date).GetAwaiter().GetResult());
    Keep("chain-board.txt", board);
    var settle = Take("chain-settle.txt", () => client.PostAsync(baseUrl + "/api/recommend/settle", new StringContent("")).GetAwaiter().GetResult());
    Keep("chain-settle.txt", settle);
    var historyAfter = Take("chain-history-after.txt", () => client.GetAsync(baseUrl + "/api/recommend/history?date=" + date).GetAwaiter().GetResult());
    Keep("chain-history-after.txt", historyAfter);
    var picksAfter = Take("chain-picks-after.txt", () => client.GetAsync(baseUrl + "/api/milk/picks?date=" + date).GetAwaiter().GetResult());
    Keep("chain-picks-after.txt", picksAfter);
    var settleAgain = Take("chain-settle-again.txt", () => client.PostAsync(baseUrl + "/api/recommend/settle", new StringContent("")).GetAwaiter().GetResult());
    Keep("chain-settle-again.txt", settleAgain);
    var picksAgain = Take("chain-picks-again.txt", () => client.GetAsync(baseUrl + "/api/milk/picks?date=" + date).GetAwaiter().GetResult());
    Keep("chain-picks-again.txt", picksAgain);
    (bool Ok, int Code, string Body) Case(string name)
        => Take("chain-" + name + ".txt", () => client.PostAsync(baseUrl + "/api/isolate/jingcai-chains?date=" + date + "&case=" + name, new StringContent("")).GetAwaiter().GetResult());
    var publicCase = Case("public");
    Keep("chain-public.txt", publicCase);
    var duplicateCase = Case("duplicate");
    Keep("chain-duplicate.txt", duplicateCase);
    var conflictCase = Case("conflict");
    Keep("chain-conflict.txt", conflictCase);
    var interruptCase = Case("interrupt");
    Keep("chain-interrupt.txt", interruptCase);
    var emptyCase = Case("empty");
    Keep("chain-empty.txt", emptyCase);
    var missingMarket = Case("missing-market");
    Keep("chain-missing-market.txt", missingMarket);
    var futureCase = Case("future");
    Keep("chain-future.txt", futureCase);
    var kickedCase = Case("kicked-off");
    Keep("chain-kicked-off.txt", kickedCase);
    var missingK = Case("missing-k");
    Keep("chain-missing-k.txt", missingK);
    var crossDay = Case("cross-day");
    Keep("chain-cross-day.txt", crossDay);
    var settleCase = Case("settle");
    Keep("chain-settle.txt", settleCase);
    static string ChainField(string body, string key)
    {
        foreach (var raw in body.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith(key + "=", StringComparison.Ordinal))
                return line[(key.Length + 1)..];
        }
        return "";
    }
    var seedBody = seed.Body;
    var historyBody = history.Body;
    var picksBody = picks.Body;
    var boardBody = board.Body;
    var historyAfterBody = historyAfter.Body;
    var picksAfterBody = picksAfter.Body;
    string ValueOf(string key)
    {
        var token = key + "=";
        var at = seedBody.IndexOf(token, StringComparison.Ordinal);
        if (at < 0) return "";
        return seedBody[(at + token.Length)..].Split('\n')[0].Trim();
    }
    var decisionAt = DateTime.TryParse(ValueOf("decisionAt"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var decisionStamp) ? decisionStamp : DateTime.MinValue;
    var kickoffAt = DateTime.TryParse(ValueOf("kickoff"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var kickoffStamp) ? kickoffStamp : DateTime.MinValue;
    (bool Ok, string Detail) settled;
    try { settled = JingcaiPicksReadCheck.CompareSettled(picksAfter.Body, 1, 0); }
    catch (Exception ex) { settled = (false, "actual=" + picksAfter.Body + " expected=settled-faces reason=" + ex.GetType().Name); }
    File.WriteAllText(Path.Combine(outDir, "chain-settled.txt"), settled.Detail);
    var checks = new List<string>();
    void Expect(string name, string actual, string expected)
    {
        var match = string.Equals(actual, expected, StringComparison.Ordinal);
        checks.Add(name + " actual=" + actual + " expected=" + expected + " reason=" + (match ? "ok" : "mismatch"));
    }
    Expect("spf", ValueOf("spf").Length > 0 ? "present" : "absent", "present");
    Expect("nspf", ValueOf("nspf").Length > 0 ? "present" : "absent", "present");
    Expect("bf", ValueOf("bf").Length > 0 ? "present" : "absent", "present");
    Expect("jq", ValueOf("jq").Length > 0 ? "present" : "absent", "present");
    Expect("handicap", seedBody.Contains("handicap=-1", StringComparison.Ordinal) ? "-1" : "other", "-1");
    Expect("clock", decisionAt < kickoffAt && decisionAt > DateTime.MinValue ? "before-kickoff" : "bad", "before-kickoff");
    Expect("old-history", historyBody.Contains("\"total\":0", StringComparison.Ordinal) && !historyBody.Contains("99000020", StringComparison.Ordinal) ? "empty" : historyBody, "empty");
    Expect("old-history-after", historyAfterBody.Contains("\"total\":0", StringComparison.Ordinal) && !historyAfterBody.Contains("99000020", StringComparison.Ordinal) ? "empty" : historyAfterBody, "empty");
    Expect("official-read", read.Detail, "read-fields-ok");
    Expect("board", boardBody.Contains(date, StringComparison.Ordinal) && boardBody.Contains(ValueOf("runId"), StringComparison.Ordinal) ? "same-run" : boardBody, "same-run");
    Expect("settled", settled.Ok ? "same-tickets" : "mismatch", "same-tickets");
    Expect("settle-repeat", picksAgain.Body == picksAfter.Body ? "unchanged" : "changed", "unchanged");
    Expect("public", publicCase.Body, "blocked:public-save-closed");
    Expect("duplicate", duplicateCase.Body.Contains("second=idempotent", StringComparison.Ordinal) ? "idempotent" : duplicateCase.Body, "idempotent");
    Expect("conflict", conflictCase.Body.Contains("second=blocked:duplicate-content", StringComparison.Ordinal) ? "duplicate-content" : conflictCase.Body, "duplicate-content");
    Expect("interrupt", interruptCase.Body.Contains("first=blocked:save-interrupted", StringComparison.Ordinal)
        && interruptCase.Body.Contains("hiddenPublished=no", StringComparison.Ordinal)
        && interruptCase.Body.Contains("second=published", StringComparison.Ordinal) ? "resumed" : interruptCase.Body, "resumed");
    Expect("empty", emptyCase.Body.Contains("status=empty-board-success", StringComparison.Ordinal) && emptyCase.Body.Contains("rows=0", StringComparison.Ordinal) ? "empty" : emptyCase.Body, "empty");
    Expect("missing-market", missingMarket.Body, "blocked:market-missing");
    Expect("future", futureCase.Body, "blocked:future-input");
    Expect("kicked", kickedCase.Body, "blocked:already-kicked-off");
    Expect("missing-k", missingK.Body, "blocked:handicap-missing");
    Expect("cross-day", crossDay.Body.Contains("still=4", StringComparison.Ordinal) ? "kept" : crossDay.Body, "kept");
    Expect("k-source", ChainField(settleCase.Body, "kSource"), "divergence-note");
    Expect("readK", ChainField(settleCase.Body, "readK"), "-1");
    foreach (var play in new[] { "SPF", "NSPF", "BF", "JQ" })
    {
        var face = ChainField(settleCase.Body, "face" + play).Split('|');
        var actual = face.Length > 2 ? face[2] : "";
        var expected = face.Length > 3 ? face[3] : "";
        var repeat = face.Length > 4 ? face[4] : "";
        Expect(play + "-settle", actual, expected);
        Expect(play + "-repeat", repeat, "duplicate-settle:" + actual);
    }
    Expect("nspf-draw-minus", ChainField(settleCase.Body, "nspfDrawMinus"), "hit");
    Expect("nspf-win-minus", ChainField(settleCase.Body, "nspfWinMinus"), "miss");
    Expect("nspf-lose-minus", ChainField(settleCase.Body, "nspfLoseMinus"), "miss");
    Expect("nspf-win-plus", ChainField(settleCase.Body, "nspfWinPlus"), "hit");
    Expect("nspf-draw-plus", ChainField(settleCase.Body, "nspfDrawPlus"), "miss");
    Expect("nspf-lose-plus", ChainField(settleCase.Body, "nspfLosePlus"), "hit");
    var ok = httpFailed.Count == 0 && checks.All(line => line.EndsWith(" reason=ok", StringComparison.Ordinal));
    var detail = ok ? "chains-ok" : "chains-failed";
    File.WriteAllText(Path.Combine(outDir, "chain-result.txt"), detail + Environment.NewLine
        + string.Join(Environment.NewLine, httpFailed.Concat(checks)) + Environment.NewLine
        + "health=startup-only" + Environment.NewLine
        + "fitTrace=not-this-test" + Environment.NewLine
        + "beidan=not-this-test" + Environment.NewLine
        + "sqlHttp=executor-not-run-on-this-machine" + Environment.NewLine);
    return (ok, ok ? 0 : 5, detail);
}

static Task Pump(StreamReader reader, string path)
{
    return Task.Run(async () =>
    {
        await using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        await using var writer = new StreamWriter(stream) { AutoFlush = true };
        var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
            await writer.WriteAsync(buffer.AsMemory(0, read));
    });
}

static void WaitPumps(Task stdout, Task stderr, string errorPath)
{
    try { Task.WaitAll(new[] { stdout, stderr }, 5000); }
    catch (Exception ex) { File.WriteAllText(errorPath, ex.ToString()); }
}

public static class ProductLaunch
{
    public const string Database = "AiFootBall_Accept_20261121v10";
    public const string CoreHash = "7B464C1CBDE31BEF223DE2F1E84581E4A29DEE962BBC538EBB0CB48784F16A5E";
    public const string DataHash = "8336565CF8DA6C9805168CAE94C539F17EDF447FE985B6BB05AC95809F479118";
    public const string SourcesHash = "1292F06A4358A1ECFD28BCE3F2353DC704AD6D0FD4E0F8371BF9EB5F1A49211B";
    public const string ApiHash = "3A5D885A23D8C37F22D427F246D3762D8BEDA554F04D0B49778564161D2E5647";
    public const int ExpectedFileCount = 81;
    public const string ManifestHash = "8DEBFAC57C1B4C0DF3FB5EAD375657F30616EAE82A62EBB32901ABA35B388E71";

    public static string Hash(string path)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(stream));
    }

    static readonly (string Name, string Hash)[] Dlls =
    {
        ("AiFootBall.Core.dll", CoreHash),
        ("AiFootBall.Data.dll", DataHash),
        ("AiFootBall.Sources.dll", SourcesHash),
        ("AiFootBall.Api.dll", ApiHash)
    };

    public static string Sample()
    {
        var same = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AiFootBall.Core.dll"] = CoreHash,
            ["AiFootBall.Data.dll"] = DataHash
        };
        var changed = new Dictionary<string, string>(same, StringComparer.Ordinal);
        changed["AiFootBall.Core.dll"] = "AA";
        var equal = Diff(same, same).Count == 0;
        var mismatch = Diff(same, changed).Count == 1;
        return equal && mismatch ? "ok" : "sample-failed";
    }

    public static string Decide(string machine, string database, string host, string http, string expectedDatabase, string token)
    {
        var reasons = new List<string>();
        if (machine.Equals("WINSEV25DATA", StringComparison.OrdinalIgnoreCase))
            reasons.Add("refused:production-machine");
        if (database.Equals("AiFootBall", StringComparison.OrdinalIgnoreCase) || expectedDatabase.Equals("AiFootBall", StringComparison.OrdinalIgnoreCase))
            reasons.Add("refused:database-AiFootBall");
        if (database.Equals("AiFootBall_FitTrace_Test", StringComparison.OrdinalIgnoreCase)
            || expectedDatabase.Equals("AiFootBall_FitTrace_Test", StringComparison.OrdinalIgnoreCase))
            reasons.Add("refused:old-test-database");
        if (Previous(database) || Previous(expectedDatabase))
            reasons.Add("refused:previous-database");
        if (!string.Equals(token, Database, StringComparison.Ordinal)
            || !string.Equals(expectedDatabase, Database, StringComparison.Ordinal))
            reasons.Add("refused:not-authorized");
        if (host.Contains("192.168.117.128", StringComparison.OrdinalIgnoreCase)
            || host.Contains("192.168.41.128", StringComparison.OrdinalIgnoreCase))
            reasons.Add("refused:production-host");
        if (http.Contains(":5088", StringComparison.OrdinalIgnoreCase)
            || http.Contains("192.168.117.128", StringComparison.OrdinalIgnoreCase)
            || http.Contains("192.168.41.128", StringComparison.OrdinalIgnoreCase))
            reasons.Add("refused:production-http");
        if (reasons.Count > 0) return string.Join(",", reasons);
        if (!http.Equals("http://127.0.0.1:5099", StringComparison.OrdinalIgnoreCase))
            return "refused:not-5099";
        if (!database.Equals(expectedDatabase, StringComparison.Ordinal) || AcceptanceGate.Forbidden(expectedDatabase))
            return "refused:not-this-round-database";
        if (host.Contains("SQL2025Test", StringComparison.OrdinalIgnoreCase))
            return "run";
        if (AcceptanceGate.IsLoopback(host) && machine.Contains("SQL2025Test", StringComparison.OrdinalIgnoreCase))
            return "run";
        return "refused:not-sql2025test";
    }

    public static string RequireSource(string productDir, string outDir)
    {
        var reason = Guard(productDir, outDir);
        if (reason != "") return reason;
        var mismatches = new List<string>();
        foreach (var dll in Dlls)
        {
            var path = Path.Combine(productDir, dll.Name);
            var actual = File.Exists(path) ? ProductLaunch.Hash(path) : "missing";
            if (!string.Equals(actual, dll.Hash, StringComparison.OrdinalIgnoreCase))
                mismatches.Add(dll.Name + " " + actual);
        }
        File.WriteAllLines(Path.Combine(outDir, "product-source-dll.txt"),
            Dlls.Select(dll => dll.Hash + "  " + dll.Name));
        if (mismatches.Count > 0)
        {
            File.WriteAllLines(Path.Combine(outDir, "product-hash-mismatch.txt"), mismatches);
            WriteObject(outDir, "refused-hash-mismatch", "source");
            return "product-hash-mismatch";
        }
        var jobs = File.ReadAllText(Path.Combine(productDir, "jobs.json"));
        if (jobs.Contains("\"Enabled\": true", StringComparison.Ordinal) || jobs.Contains("\"Enabled\":true", StringComparison.Ordinal))
            return "product-jobs-enabled";
        var seal = Seal(Manifest(productDir));
        File.WriteAllText(Path.Combine(outDir, "product-seal.txt"), seal);
        if (seal != "files=" + ExpectedFileCount.ToString(CultureInfo.InvariantCulture) + " manifest=" + ManifestHash)
            return "product-hash-mismatch";
        return "locked";
    }

    public static string ReadProposed(string productDir)
    {
        var load = new SealedLoadContext(productDir);
        try
        {
            var core = load.LoadFromAssemblyPath(Path.Combine(productDir, "AiFootBall.Core.dll"));
            var type = core.GetType("AiFootBall.Core.Models.AcceptDatabase");
            return type?.GetField("Proposed")?.GetValue(null) as string ?? "missing";
        }
        finally
        {
            Release(load);
        }
    }

    internal static void Release(SealedLoadContext load)
    {
        var shadow = load.NativeShadowDir;
        load.Unload();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        if (!string.IsNullOrWhiteSpace(shadow))
            HostLifecycle.TryDelete(shadow);
    }

    public static string CopyAndVerify(string productDir, string hostDir, string outDir)
    {
        var reason = Guard(productDir, outDir);
        if (reason != "") return reason;
        CopyTree(productDir, hostDir);
        var source = Manifest(productDir);
        var host = Manifest(hostDir);
        WriteManifest(Path.Combine(outDir, "product-source-manifest.txt"), source);
        WriteManifest(Path.Combine(outDir, "product-host-manifest.txt"), host);
        var diff = Diff(source, host);
        if (diff.Count > 0)
        {
            File.WriteAllLines(Path.Combine(outDir, "product-hash-mismatch.txt"), diff);
            WriteObject(outDir, "refused-hash-mismatch", hostDir);
            return "product-hash-mismatch";
        }
        foreach (var dll in Dlls)
        {
            var actual = host.TryGetValue(dll.Name, out var hash) ? hash : "missing";
            if (!string.Equals(actual, dll.Hash, StringComparison.OrdinalIgnoreCase))
            {
                File.WriteAllText(Path.Combine(outDir, "product-hash-mismatch.txt"), dll.Name + " " + actual);
                WriteObject(outDir, "refused-hash-mismatch", hostDir);
                return "product-hash-mismatch";
            }
        }
        var jobs = File.ReadAllText(Path.Combine(hostDir, "jobs.json"));
        if (jobs.Contains("\"Enabled\": true", StringComparison.Ordinal) || jobs.Contains("\"Enabled\":true", StringComparison.Ordinal))
            return "product-jobs-enabled";
        WriteObject(outDir, "sealed-product", hostDir);
        File.WriteAllText(Path.Combine(outDir, "product-launch.txt"),
            "mode=sealed-copy" + Environment.NewLine
            + "publish=skipped" + Environment.NewLine
            + "publishFallback=forbidden" + Environment.NewLine
            + "files=" + host.Count.ToString(CultureInfo.InvariantCulture) + Environment.NewLine
            + "core=" + CoreHash + Environment.NewLine
            + "data=" + DataHash + Environment.NewLine
            + "sources=" + SourcesHash + Environment.NewLine
            + "api=" + ApiHash + Environment.NewLine
            + "expectedDatabase=" + Database + Environment.NewLine
            + "requestedDatabase=" + Database + Environment.NewLine);
        return "verified";
    }

    static string Guard(string productDir, string outDir)
    {
        var product = Path.GetFullPath(productDir);
        var output = Path.GetFullPath(outDir);
        if (!Directory.Exists(product)) return "product-dir-missing";
        if (product.Contains("deploy-package", StringComparison.OrdinalIgnoreCase)) return "product-under-deploy-package";
        if (product.StartsWith(output, StringComparison.OrdinalIgnoreCase)) return "product-inside-output";
        foreach (var name in new[] { "appsettings.json", "appsettings.Development.json", "appsettings.Production.json" })
            if (File.Exists(Path.Combine(product, name))) return "product-appsettings-present";
        if (!File.Exists(Path.Combine(product, "jobs.json"))) return "product-jobs-missing";
        return "";
    }

    static bool Previous(string name) =>
        name.Equals("AiFootBall_Accept_20261119v2", StringComparison.Ordinal)
        || name.Equals("AiFootBall_Accept_20261120v3", StringComparison.Ordinal)
        || name.Equals("AiFootBall_Accept_20261120v4", StringComparison.Ordinal)
        || name.Equals("AiFootBall_Accept_20261120v5", StringComparison.Ordinal)
        || name.Equals("AiFootBall_Accept_20261120v6", StringComparison.Ordinal)
        || name.Equals("AiFootBall_Accept_20261120v7", StringComparison.Ordinal)
        || name.Equals("AiFootBall_Accept_20261120v8", StringComparison.Ordinal)
        || name.Equals("AiFootBall_Accept_20261120v9", StringComparison.Ordinal);

    static void CopyTree(string source, string host)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var destination = Path.Combine(host, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: false);
        }
    }

    public static string Seal(Dictionary<string, string> map)
    {
        var text = string.Join("\r\n", map.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value + "  " + pair.Key)) + "\r\n";
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
        return "files=" + map.Count.ToString(CultureInfo.InvariantCulture) + " manifest=" + hash;
    }

    static Dictionary<string, string> Manifest(string root)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            map[relative] = ProductLaunch.Hash(file);
        }
        return map;
    }

    static void WriteManifest(string path, Dictionary<string, string> map)
    {
        File.WriteAllLines(path, map.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value + "  " + pair.Key));
    }

    static List<string> Diff(Dictionary<string, string> source, Dictionary<string, string> host)
    {
        var lines = new List<string>();
        foreach (var pair in source)
        {
            if (!host.TryGetValue(pair.Key, out var hash)) lines.Add("missing-host " + pair.Key);
            else if (!string.Equals(pair.Value, hash, StringComparison.OrdinalIgnoreCase)) lines.Add("hash " + pair.Key);
        }
        foreach (var pair in host)
            if (!source.ContainsKey(pair.Key)) lines.Add("extra-host " + pair.Key);
        return lines;
    }

    static void WriteObject(string outDir, string kind, string hostDir)
    {
        File.WriteAllText(Path.Combine(outDir, "acceptance-object.txt"),
            "acceptanceKind=" + kind + Environment.NewLine
            + "sealedCore=" + CoreHash + Environment.NewLine
            + "sealedData=" + DataHash + Environment.NewLine
            + "sealedSources=" + SourcesHash + Environment.NewLine
            + "sealedApi=" + ApiHash + Environment.NewLine
            + "host=" + hostDir + Environment.NewLine
            + "publishFallback=forbidden" + Environment.NewLine);
    }
}

public static class DrawRoundTrip
{
    public static string Sample()
    {
        var hit = Judge("[{\"playType\":\"NSPF\",\"optionCode\":\"1\",\"officialK\":-1,\"hit\":true}]", "1", true);
        var miss = Judge("[{\"playType\":\"NSPF\",\"optionCode\":\"0\",\"officialK\":-1,\"hit\":false}]", "0", false);
        var saved = Judge("[{\"playType\":\"NSPF\",\"optionCode\":\"1\",\"officialK\":-1,\"hit\":null}]", "1", null);
        // Missing field must not pass as null — production bug was WhenWritingNull omitting hit.
        var missing = Judge("[{\"playType\":\"NSPF\",\"optionCode\":\"1\",\"officialK\":-1}]", "1", null);
        var wrongHit = Judge("[{\"playType\":\"NSPF\",\"optionCode\":\"1\",\"officialK\":-1,\"hit\":false}]", "1", true);
        var wrongK = Judge("[{\"playType\":\"NSPF\",\"optionCode\":\"1\",\"officialK\":1,\"hit\":true}]", "1", true);
        var bare = Judge("nspfDrawMinus=hit", "1", true);
        return hit == "ok" && miss == "ok" && saved == "ok" && missing == "hit-missing"
            && wrongHit == "hit" && wrongK == "officialK" && bare == "not-json"
            ? "ok" : "sample-failed";
    }

    /// <param name="sealedProductDir">
    /// Persistent sealed product (hash-locked). Must not be api-5099 — Save runs in a child against an independent copy.
    /// </param>
    public static string Run(HttpClient client, string sealedProductDir, string sql, string outDir, string runHit = "draw-option-1", string runMiss = "draw-option-0")
    {
        var lines = new List<string>();
        try
        {
            var dayHit = DateTime.Today.AddDays(2);
            var dayMiss = DateTime.Today.AddDays(3);
            lines.Add("runHit=" + runHit);
            lines.Add("runMiss=" + runMiss);
            lines.Add("settleScope=whole-database");
            lines.Add("saveLoad=child-independent-copy");
            var savedHit = SaveViaChild(sealedProductDir, sql, dayHit, "1", runHit, outDir);
            lines.Add("save-option-1=" + savedHit);
            if (savedHit != "published") return Finish(outDir, lines, "draw-roundtrip-failed");
            var readHit = client.GetAsync("http://127.0.0.1:5099/api/milk/picks?date=" + dayHit.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).GetAwaiter().GetResult();
            var readHitBody = readHit.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            File.WriteAllText(Path.Combine(outDir, "draw-read-option-1.txt"), readHitBody);
            var judgedHit = Judge(readHitBody, "1", null);
            lines.Add("read-option-1=" + judgedHit);
            if (judgedHit != "ok") return Finish(outDir, lines, "draw-roundtrip-failed");
            var settleHit = client.PostAsync("http://127.0.0.1:5099/api/recommend/settle", new StringContent("")).GetAwaiter().GetResult();
            lines.Add("settle-option-1-http=" + ((int)settleHit.StatusCode).ToString(CultureInfo.InvariantCulture));
            if (!settleHit.IsSuccessStatusCode) return Finish(outDir, lines, "draw-roundtrip-failed");
            var afterHit = client.GetAsync("http://127.0.0.1:5099/api/milk/picks?date=" + dayHit.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).GetAwaiter().GetResult();
            var afterHitBody = afterHit.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            File.WriteAllText(Path.Combine(outDir, "draw-settled-option-1.txt"), afterHitBody);
            var hit = Judge(afterHitBody, "1", true);
            lines.Add("settled-option-1=" + hit);
            if (hit != "ok") return Finish(outDir, lines, "draw-roundtrip-failed");

            var savedMiss = SaveViaChild(sealedProductDir, sql, dayMiss, "0", runMiss, outDir);
            lines.Add("save-option-0=" + savedMiss);
            if (savedMiss != "published") return Finish(outDir, lines, "draw-roundtrip-failed");
            var readMiss = client.GetAsync("http://127.0.0.1:5099/api/milk/picks?date=" + dayMiss.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).GetAwaiter().GetResult();
            var readMissBody = readMiss.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            File.WriteAllText(Path.Combine(outDir, "draw-read-option-0.txt"), readMissBody);
            var judgedMiss = Judge(readMissBody, "0", null);
            lines.Add("read-option-0=" + judgedMiss);
            if (judgedMiss != "ok") return Finish(outDir, lines, "draw-roundtrip-failed");
            var settleMiss = client.PostAsync("http://127.0.0.1:5099/api/recommend/settle", new StringContent("")).GetAwaiter().GetResult();
            lines.Add("settle-option-0-http=" + ((int)settleMiss.StatusCode).ToString(CultureInfo.InvariantCulture));
            if (!settleMiss.IsSuccessStatusCode) return Finish(outDir, lines, "draw-roundtrip-failed");
            var afterMiss = client.GetAsync("http://127.0.0.1:5099/api/milk/picks?date=" + dayMiss.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).GetAwaiter().GetResult();
            var afterMissBody = afterMiss.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            File.WriteAllText(Path.Combine(outDir, "draw-settled-option-0.txt"), afterMissBody);
            var miss = Judge(afterMissBody, "0", false);
            lines.Add("settled-option-0=" + miss);
            return Finish(outDir, lines, miss == "ok" ? "ok" : "draw-roundtrip-failed");
        }
        catch (Exception ex)
        {
            lines.Add(ex.ToString());
            return Finish(outDir, lines, "draw-roundtrip-failed");
        }
    }

    static string Finish(string outDir, List<string> lines, string result)
    {
        lines.Insert(0, "result=" + result);
        File.WriteAllLines(Path.Combine(outDir, "draw-roundtrip.txt"), lines);
        return result;
    }

    public static bool IsApi5099Dir(string dir)
    {
        try
        {
            return string.Equals(Path.GetFileName(Path.GetFullPath(dir)), "api-5099", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Parent entry for default/resume Save: independent product copy + child process ALC load.
    /// Parent never loads Core/Data/Sources from api-5099; after child exits, parent deletes the copy.
    /// </summary>
    public static string SaveViaChild(string sealedProductDir, string sql, DateTime sales, string option, string runId, string outDir)
    {
        if (IsApi5099Dir(sealedProductDir))
            return "refused:save-must-not-load-api-5099";
        var childOut = Path.Combine(outDir, "draw-save-run-" + Sanitize(runId));
        if (Directory.Exists(childOut)) Directory.Delete(childOut, true);
        Directory.CreateDirectory(childOut);
        var loadHost = Path.Combine(childOut, "draw-save-host");
        var copied = ProductLaunch.CopyAndVerify(sealedProductDir, loadHost, childOut);
        if (copied != "verified")
        {
            File.WriteAllText(Path.Combine(outDir, "draw-save-copy-" + Sanitize(runId) + ".txt"), copied);
            return "save-copy-failed";
        }
        if (IsApi5099Dir(loadHost))
            return "refused:save-copy-named-api-5099";

        var self = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(self) || !File.Exists(self))
            self = Path.Combine(AppContext.BaseDirectory, "IsolatedAcceptance.exe");
        var psi = new System.Diagnostics.ProcessStartInfo(self)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.Environment["AIFOOTBALL_ACCEPT_DRAW_SAVE_NESTED"] = "1";
        psi.Environment["AIFOOTBALL_ACCEPT_DRAW_SAVE_SQL"] = sql;
        psi.Environment["AIFOOTBALL_ACCEPT_DRAW_SAVE_OPTION"] = option;
        psi.Environment["AIFOOTBALL_ACCEPT_DRAW_SAVE_RUNID"] = runId;
        psi.Environment["AIFOOTBALL_ACCEPT_DRAW_SAVE_SALES"] = sales.ToString("o", CultureInfo.InvariantCulture);
        psi.Environment["AIFOOTBALL_ACCEPT_PRODUCT"] = loadHost;
        psi.Environment["AIFOOTBALL_ACCEPT_OUT"] = childOut;
        psi.Environment["AIFOOTBALL_ACCEPT_SQLCLIENT_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_SQLCLIENT_OPEN"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_SQLCLIENT_NESTED"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_SQLCLIENT_OUTCOME_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_SELFTEST"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_DRAW_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_PRODUCT_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_LIFECYCLE_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_EXIT_CLEANUP_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_RESUME"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_AUTHORIZED"] = "";
        using var process = System.Diagnostics.Process.Start(psi);
        if (process is null) return "save-process-missing";
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var exit = process.ExitCode;
        var stdout = stdoutTask.GetAwaiter().GetResult();
        var stderr = stderrTask.GetAwaiter().GetResult();
        File.WriteAllText(Path.Combine(outDir, "draw-save-stdout-" + Sanitize(runId) + ".txt"), stdout);
        if (stderr.Length > 0) File.WriteAllText(Path.Combine(outDir, "draw-save-stderr-" + Sanitize(runId) + ".txt"), stderr);
        File.WriteAllText(Path.Combine(outDir, "draw-save-child-exit-" + Sanitize(runId) + ".txt"),
            "exit=" + exit.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);

        var report = Path.Combine(childOut, "draw-save-result.txt");
        var status = "save-result-missing";
        if (File.Exists(report))
        {
            File.Copy(report, Path.Combine(outDir, "draw-save-result-" + Sanitize(runId) + ".txt"), true);
            foreach (var line in File.ReadAllLines(report))
            {
                if (line.StartsWith("result=", StringComparison.Ordinal))
                {
                    status = line["result=".Length..];
                    break;
                }
            }
        }

        var fail = new List<string>();
        var cleaned = HostLifecycle.ReleaseCopy(loadHost, fail);
        File.WriteAllText(Path.Combine(outDir, "draw-save-cleanup-" + Sanitize(runId) + ".txt"),
            "hostCleaned=" + (cleaned ? "yes" : "no") + Environment.NewLine
            + "hostLeft=" + (Directory.Exists(loadHost) ? "yes" : "no") + Environment.NewLine
            + "renamed=" + (Directory.EnumerateDirectories(childOut, ".released-*").Any() ? "yes" : "no") + Environment.NewLine
            + string.Join(Environment.NewLine, fail) + Environment.NewLine);
        if (!cleaned)
            return "save-host-retained";
        if (Directory.Exists(loadHost))
            return "save-host-retained";
        return status;
    }

    static string Sanitize(string runId)
    {
        var chars = runId.Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '-').ToArray();
        return new string(chars);
    }

    /// <summary>Nested child Save body — loadDir must be an independent sealed copy, never api-5099.</summary>
    public static string SaveIndependent(string loadDir, string sql, DateTime sales, string option, string runId, string outDir)
    {
        if (IsApi5099Dir(loadDir))
            return "refused:save-must-not-load-api-5099";
        SealedLoadContext? load = null;
        try
        {
            load = new SealedLoadContext(loadDir);
            var sources = load.LoadFromAssemblyPath(Path.Combine(loadDir, "AiFootBall.Sources.dll"));
            var data = load.LoadFromAssemblyPath(Path.Combine(loadDir, "AiFootBall.Data.dll"));
            var save = sources.GetType("AiFootBall.Sources.JingcaiOfficialSave")
                ?? throw new InvalidOperationException("sealed-save-missing");
            var quotes = BuildQuotes(sources, save, option);
            var quote = save.GetNestedType("Quote") ?? throw new InvalidOperationException("sealed-quote-missing");
            var acceptance = save.GetMethod("Acceptance", new[] { typeof(DateTime), quote.MakeArrayType(), typeof(string), typeof(string), typeof(string) })
                ?? throw new InvalidOperationException("sealed-acceptance-missing");
            var input = acceptance.Invoke(null, new object?[] { sales, quotes, runId, "model-under-test", "" });
            var factoryType = data.GetType("AiFootBall.Data.SqlConnectionFactory") ?? throw new InvalidOperationException("sealed-factory-missing");
            var factory = Activator.CreateInstance(factoryType, sql);
            var bets = Activator.CreateInstance(data.GetType("AiFootBall.Data.BettingRepository") ?? throw new InvalidOperationException("sealed-bets-missing"), factory);
            var milk = Activator.CreateInstance(data.GetType("AiFootBall.Data.MilkPickRepository") ?? throw new InvalidOperationException("sealed-milk-missing"), factory);
            var board = Activator.CreateInstance(data.GetType("AiFootBall.Data.SqlJingcaiBoard") ?? throw new InvalidOperationException("sealed-board-missing"), factory, bets, milk);
            var execute = save.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(method => method.Name == "Execute" && method.GetParameters().Length == 3);
            var task = (Task)execute.Invoke(null, new[] { input, board, CancellationToken.None })!;
            task.GetAwaiter().GetResult();
            var outcome = task.GetType().GetProperty("Result")!.GetValue(task);
            return outcome?.GetType().GetProperty("Status")?.GetValue(outcome) as string ?? "missing-status";
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(outDir, "draw-save-exception.txt"), ex.ToString());
            return "save-exception:" + ex.GetType().Name;
        }
        finally
        {
            if (load is not null)
                ProductLaunch.Release(load);
        }
    }

    public static string Market(string hostDir)
    {
        if (!Directory.Exists(hostDir)) return "product-dir-missing";
        var sourcesPath = Path.Combine(hostDir, "AiFootBall.Sources.dll");
        if (!File.Exists(sourcesPath)) return "sealed-sources-missing";
        var load = new SealedLoadContext(hostDir);
        try
        {
            var sources = load.LoadFromAssemblyPath(sourcesPath);
            var save = sources.GetType("AiFootBall.Sources.JingcaiOfficialSave")
                ?? throw new InvalidOperationException("sealed-save-missing");
            var draw = Memory(sources, save, BuildQuotes(sources, save, "1"), "draw-check-1");
            var lose = Memory(sources, save, BuildQuotes(sources, save, "0"), "draw-check-0");
            var missing = Memory(sources, save, Without(save, BuildQuotes(sources, save, "1"), "SPF"), "draw-check-missing");
            if (draw.Status != "published" || draw.Option != "1" || draw.Handicap != -1m) return "option1=" + draw.Status + "/" + draw.Option + "/" + draw.Handicap;
            if (lose.Status != "published" || lose.Option != "0" || lose.Handicap != -1m) return "option0=" + lose.Status + "/" + lose.Option + "/" + lose.Handicap;
            if (missing.Status != "blocked:market-missing") return "missing=" + missing.Status;
            return "ok";
        }
        finally
        {
            ProductLaunch.Release(load);
        }
    }

    static Array BuildQuotes(Assembly sources, Type save, string option)
    {
        var probe = sources.GetType("AiFootBall.Sources.JingcaiChainProbe")
            ?? throw new InvalidOperationException("sealed-probe-missing");
        var official = probe.GetMethod("Quotes")?.Invoke(null, null) as System.Collections.IEnumerable
            ?? throw new InvalidOperationException("sealed-quotes-missing");
        var quote = save.GetNestedType("Quote") ?? throw new InvalidOperationException("sealed-quote-missing");
        var ctor = quote.GetConstructor(new[] { typeof(string), typeof(string), typeof(decimal), typeof(double), typeof(bool), typeof(decimal), typeof(string) })
            ?? throw new InvalidOperationException("sealed-quote-ctor-missing");
        var items = new List<object>();
        var plays = new HashSet<string>(StringComparer.Ordinal);
        var nspf = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in official)
        {
            var play = (string)quote.GetProperty("Play")!.GetValue(item)!;
            var code = (string)quote.GetProperty("Option")!.GetValue(item)!;
            var odds = (decimal)quote.GetProperty("Odds")!.GetValue(item)!;
            var probability = (double)quote.GetProperty("Probability")!.GetValue(item)!;
            var handicap = (decimal)quote.GetProperty("Handicap")!.GetValue(item)!;
            var hasHandicap = (bool)quote.GetProperty("HasHandicap")!.GetValue(item)!;
            var handicapSource = (string)quote.GetProperty("HandicapSource")!.GetValue(item)!;
            plays.Add(play);
            if (play == "NSPF")
            {
                nspf.Add(code);
                probability = code == option ? 0.50d : 0.05d;
            }
            items.Add(ctor.Invoke(new object[] { play, code, odds, probability, hasHandicap, handicap, handicapSource }));
        }
        foreach (var play in new[] { "SPF", "NSPF", "BF", "JQ" })
            if (!plays.Contains(play)) throw new InvalidOperationException("market-incomplete:" + play);
        foreach (var code in new[] { "3", "1", "0" })
            if (!nspf.Contains(code)) throw new InvalidOperationException("nspf-incomplete:" + code);
        var quotes = Array.CreateInstance(quote, items.Count);
        for (var i = 0; i < items.Count; i++) quotes.SetValue(items[i], i);
        return quotes;
    }

    static Array Without(Type save, Array quotes, string play)
    {
        var quote = save.GetNestedType("Quote")!;
        var kept = new List<object>();
        foreach (var item in quotes)
            if ((string)item.GetType().GetProperty("Play")!.GetValue(item)! != play)
                kept.Add(item!);
        var result = Array.CreateInstance(quote, kept.Count);
        for (var i = 0; i < kept.Count; i++) result.SetValue(kept[i], i);
        return result;
    }

    readonly record struct MemoryFace(string Status, string Option, decimal? Handicap);

    static MemoryFace Memory(Assembly sources, Type save, Array quotes, string runId)
    {
        var quote = save.GetNestedType("Quote")!;
        var acceptance = save.GetMethod("Acceptance", new[] { typeof(DateTime), quote.MakeArrayType(), typeof(string), typeof(string), typeof(string) })
            ?? throw new InvalidOperationException("sealed-acceptance-missing");
        var input = acceptance.Invoke(null, new object?[] { new DateTime(2026, 11, 22), quotes, runId, "model-under-test", "" });
        var board = Activator.CreateInstance(sources.GetType("AiFootBall.Sources.JingcaiMemoryBoard")
            ?? throw new InvalidOperationException("sealed-memory-board-missing"));
        var execute = save.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(method => method.Name == "Execute" && method.GetParameters().Length == 3);
        var task = (Task)execute.Invoke(null, new[] { input, board, CancellationToken.None })!;
        task.GetAwaiter().GetResult();
        var outcome = task.GetType().GetProperty("Result")!.GetValue(task)
            ?? throw new InvalidOperationException("missing-outcome");
        var status = outcome.GetType().GetProperty("Status")!.GetValue(outcome) as string ?? "";
        var view = outcome.GetType().GetProperty("View")!.GetValue(outcome);
        var rows = view?.GetType().GetProperty("Rows")!.GetValue(view) as System.Collections.IEnumerable;
        var option = "";
        decimal? handicap = null;
        if (rows != null)
        {
            foreach (var row in rows)
            {
                if ((string)row.GetType().GetProperty("Play")!.GetValue(row)! != "NSPF") continue;
                option = (string)row.GetType().GetProperty("Option")!.GetValue(row)!;
                handicap = (decimal?)row.GetType().GetProperty("Handicap")!.GetValue(row);
            }
        }
        return new MemoryFace(status, option, handicap);
    }

    static string Judge(string body, string option, bool? expectHit)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var row = Find(doc.RootElement, option);
            if (row is null) return "missing";
            if (!row.Value.TryGetProperty("officialK", out var handicap) || handicap.ValueKind != JsonValueKind.Number || handicap.GetDecimal() != -1m)
                return "officialK";
            if (!row.Value.TryGetProperty("hit", out var hit)) return "hit-missing";
            if (expectHit is null) return hit.ValueKind == JsonValueKind.Null ? "ok" : "hit-already-set";
            if (hit.ValueKind != JsonValueKind.True && hit.ValueKind != JsonValueKind.False) return "hit-missing";
            return hit.GetBoolean() == expectHit.Value ? "ok" : "hit";
        }
        catch (JsonException)
        {
            return "not-json";
        }
    }

    static JsonElement? Find(JsonElement element, string option)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("playType", out var play)
                && play.ValueKind == JsonValueKind.String
                && play.GetString() == "NSPF"
                && element.TryGetProperty("optionCode", out var code)
                && code.GetString() == option)
                return element;
            foreach (var property in element.EnumerateObject())
            {
                var nested = Find(property.Value, option);
                if (nested is not null) return nested;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var nested = Find(item, option);
                if (nested is not null) return nested;
            }
        }
        return null;
    }

}

sealed class SealedLoadContext : AssemblyLoadContext
{
    readonly string dir;
    readonly string? nativeShadowPath;
    public string? NativeShadowDir { get; }

    public SealedLoadContext(string dir) : base(isCollectible: true)
    {
        this.dir = dir;
        // Native SNI stays mapped for the process lifetime after LoadUnmanagedDllFromPath.
        // Shadow it outside the deletable host copy so sqlclient-precheck-host can be removed
        // after Unload without waiting for process exit (child) or leaving a retained host.
        var native = WindowsNative(dir);
        if (native != null)
        {
            NativeShadowDir = Path.Combine(Path.GetTempPath(), "aifootball-sni-shadow-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(NativeShadowDir);
            nativeShadowPath = Path.Combine(NativeShadowDir, "Microsoft.Data.SqlClient.SNI.dll");
            File.Copy(native, nativeShadowPath, overwrite: true);
        }
    }

    protected override Assembly? Load(AssemblyName name)
    {
        if (string.Equals(name.Name, "Microsoft.Data.SqlClient", StringComparison.Ordinal))
        {
            var win = WindowsManaged(dir);
            return win == null ? null : LoadFromAssemblyPath(win);
        }
        var path = Path.Combine(dir, name.Name + ".dll");
        return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var file = unmanagedDllName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? unmanagedDllName : unmanagedDllName + ".dll";
        if (!file.Equals("Microsoft.Data.SqlClient.SNI.dll", StringComparison.OrdinalIgnoreCase))
            return IntPtr.Zero;
        return nativeShadowPath == null ? IntPtr.Zero : LoadUnmanagedDllFromPath(nativeShadowPath);
    }

    public static string? WindowsManaged(string dir) => RuntimeAsset(dir, "Microsoft.Data.SqlClient/", "runtime", "win");

    public static string? WindowsNative(string dir) => RuntimeAsset(dir, "Microsoft.Data.SqlClient.SNI.runtime/", "native", "win-x64");

    static string? RuntimeAsset(string dir, string libraryPrefix, string assetType, string rid)
    {
        if (!Directory.Exists(dir)) return null;
        var depsFiles = Directory.GetFiles(dir, "*.deps.json", SearchOption.TopDirectoryOnly);
        Array.Sort(depsFiles, StringComparer.Ordinal);
        foreach (var deps in depsFiles)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(deps));
            if (!doc.RootElement.TryGetProperty("targets", out var targets)) continue;
            foreach (var target in targets.EnumerateObject())
            {
                foreach (var library in target.Value.EnumerateObject())
                {
                    if (!library.Name.StartsWith(libraryPrefix, StringComparison.Ordinal)) continue;
                    if (!library.Value.TryGetProperty("runtimeTargets", out var assets)) continue;
                    foreach (var asset in assets.EnumerateObject())
                    {
                        if (!asset.Value.TryGetProperty("assetType", out var kind) || kind.GetString() != assetType) continue;
                        if (!asset.Value.TryGetProperty("rid", out var assetRid) || !string.Equals(assetRid.GetString(), rid, StringComparison.OrdinalIgnoreCase)) continue;
                        var relative = asset.Name.Replace('/', Path.DirectorySeparatorChar);
                        if (assetType == "runtime" && relative.IndexOf(Path.Combine("runtimes", "win", "lib", "net8.0"), StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        if (assetType == "native" && relative.IndexOf(Path.Combine("runtimes", "win-x64", "native"), StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        var full = Path.GetFullPath(Path.Combine(dir, relative));
                        var root = Path.GetFullPath(dir + Path.DirectorySeparatorChar);
                        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) continue;
                        return full;
                    }
                }
            }
        }
        return null;
    }
}

static class HostLifecycle
{
    public static void Mark(string outDir, string step)
    {
        File.AppendAllText(Path.Combine(outDir, "lifecycle-order.txt"),
            DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + "\t" + step + Environment.NewLine);
    }

    public static bool TryDelete(string path)
    {
        if (!Directory.Exists(path) && !File.Exists(path)) return true;
        // Api.exe / ALC may keep mappings briefly after Kill; wait for unlock, do not rename-as-delete.
        for (var i = 0; i < 60; i++)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                    {
                        try { File.SetAttributes(file, FileAttributes.Normal); } catch { /* best-effort unlock */ }
                    }
                    Directory.Delete(path, true);
                }
                else
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                    File.Delete(path);
                }
                return !Directory.Exists(path) && !File.Exists(path);
            }
            catch
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Thread.Sleep(500);
            }
        }
        return !Directory.Exists(path) && !File.Exists(path);
    }

    /// <summary>
    /// Drop an independent product copy after the owning process/ALC released handles.
    /// Must not rename to .released-*: cleanup failure stays a failure with path/pid notes.
    /// </summary>
    public static bool ReleaseCopy(string path, List<string>? failLines = null)
    {
        if (!Directory.Exists(path) && !File.Exists(path)) return true;
        if (TryDelete(path)) return true;
        failLines?.Add("cleanup-failed-path=" + path);
        failLines?.Add("cleanup-failed-pid=" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        failLines?.Add("cleanup-failed-exception=still-locked-after-retries");
        if (Directory.Exists(path))
            failLines?.Add("cleanup-remaining-files=" + Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Count().ToString(CultureInfo.InvariantCulture));
        return false;
    }

    public static bool WaitUntilExited(System.Diagnostics.Process process, int timeoutMs = 30000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!process.HasExited && sw.ElapsedMilliseconds < timeoutMs)
            Thread.Sleep(200);
        try { process.WaitForExit(Math.Max(1000, timeoutMs - (int)sw.ElapsedMilliseconds)); } catch { /* ignore */ }
        return process.HasExited;
    }

    /// <summary>
    /// Default acceptance entry cleanup: kill Api process tree, wait until exited, then ReleaseCopy api-5099.
    /// Shared by StartRealApi and EXIT_CLEANUP_CHECK. Never renames to .released-*.
    /// </summary>
    public static bool StopAndReleaseHost(System.Diagnostics.Process? apiProcess, string publish, string outDir, List<string>? failLines = null)
    {
        if (apiProcess is not null)
        {
            try
            {
                if (!apiProcess.HasExited)
                    apiProcess.Kill(entireProcessTree: true);
                if (!WaitUntilExited(apiProcess, 30000))
                    failLines?.Add("cleanup-failed-api-still-running=yes");
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(outDir, "api-stop-error.txt"), ex.ToString());
                failLines?.Add("cleanup-failed-kill=" + ex.GetType().Name);
            }
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Thread.Sleep(300);
        Mark(outDir, "exit-cleanup-start");
        var cleaned = ReleaseCopy(publish, failLines);
        Mark(outDir, cleaned ? "exit-cleanup-host-removed" : "exit-cleanup-host-retained");
        return cleaned;
    }

    /// <summary>
    /// Default/resume shared exit cleanup: must exercise the real Save assembly-load path
    /// (SaveViaChild → independent copy → SealedLoadContext), not a short Api start alone.
    /// SQL uses 127.0.0.1,1 so no DB write; then api-5099 must delete without rename.
    /// </summary>
    public static (bool Ok, string Report) VerifyExitCleanupDefaultEntry(string productDir, string outDir)
    {
        var lines = new List<string> { "result=exit-cleanup-check-failed" };
        var refusedSql = "Server=127.0.0.1,1;Database=exit_cleanup_no_write;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=1;Encrypt=False";
        try
        {
            // Guard: Save must refuse loading api-5099 directly (the production bug path).
            var direct = DrawRoundTrip.SaveIndependent(Path.Combine(outDir, "api-5099"), refusedSql, DateTime.Today.AddDays(2), "1", "guard-api-5099", outDir);
            lines.Add("guardApi5099Load=" + direct);
            if (direct != "refused:save-must-not-load-api-5099")
            {
                lines.Add("fail=save-must-refuse-api-5099-load");
                return ExitCleanupFail(outDir, lines);
            }

            // --- default-entry path: prepare api-5099, SaveViaChild (real ALC), then StopAndReleaseHost ---
            var defOut = Path.Combine(outDir, "exit-cleanup-default");
            Directory.CreateDirectory(defOut);
            var defHost = Path.Combine(defOut, "api-5099");
            var defCopied = ProductLaunch.CopyAndVerify(productDir, defHost, defOut);
            lines.Add("defaultPrepare=" + defCopied);
            if (defCopied != "verified") return ExitCleanupFail(outDir, lines);
            var defPsi = ApiStartInfo(defHost, refusedSql);
            using var defApi = System.Diagnostics.Process.Start(defPsi);
            if (defApi is null) { lines.Add("fail=default-api-not-started"); return ExitCleanupFail(outDir, lines); }
            Thread.Sleep(800);
            var defSave = DrawRoundTrip.SaveViaChild(productDir, refusedSql, DateTime.Today.AddDays(2), "1", "exit-cleanup-default-save", defOut);
            lines.Add("defaultSave=" + defSave);
            lines.Add("defaultSaveWroteDb=" + (defSave == "published" ? "yes" : "no"));
            if (defSave == "published" || defSave == "save-host-retained" || defSave == "refused:save-must-not-load-api-5099")
            {
                lines.Add("fail=default-save-path");
                try { if (!defApi.HasExited) defApi.Kill(entireProcessTree: true); } catch { /* best-effort */ }
                return ExitCleanupFail(outDir, lines);
            }
            var defSaveHostLeft = Directory.Exists(Path.Combine(defOut, "draw-save-run-exit-cleanup-default-save", "draw-save-host"));
            lines.Add("defaultSaveHostLeft=" + (defSaveHostLeft ? "yes" : "no"));
            if (defSaveHostLeft)
            {
                lines.Add("fail=default-save-host-retained");
                try { if (!defApi.HasExited) defApi.Kill(entireProcessTree: true); } catch { /* best-effort */ }
                return ExitCleanupFail(outDir, lines);
            }
            var defNotes = new List<string>();
            var defCleaned = StopAndReleaseHost(defApi, defHost, defOut, defNotes);
            lines.Add("defaultExitCleaned=" + (defCleaned ? "yes" : "no"));
            lines.Add("defaultHostLeft=" + (Directory.Exists(defHost) ? "yes" : "no"));
            lines.Add("defaultRenamed=" + (Directory.EnumerateDirectories(defOut, ".released-*").Any() ? "yes" : "no"));
            lines.Add("defaultApiAlive=" + (!defApi.HasExited ? "yes" : "no"));
            if (!defCleaned || Directory.Exists(defHost) || Directory.EnumerateDirectories(defOut, ".released-*").Any() || !defApi.HasExited)
            {
                lines.AddRange(defNotes);
                return ExitCleanupFail(outDir, lines);
            }

            // --- resume-entry path: same StartRealApi finally + SaveViaChild shared helper ---
            var resOut = Path.Combine(outDir, "exit-cleanup-resume");
            Directory.CreateDirectory(resOut);
            var resHost = Path.Combine(resOut, "api-5099");
            var resCopied = ProductLaunch.CopyAndVerify(productDir, resHost, resOut);
            lines.Add("resumePrepare=" + resCopied);
            if (resCopied != "verified") return ExitCleanupFail(outDir, lines);
            var resPsi = ApiStartInfo(resHost, refusedSql);
            using var resApi = System.Diagnostics.Process.Start(resPsi);
            if (resApi is null) { lines.Add("fail=resume-api-not-started"); return ExitCleanupFail(outDir, lines); }
            Thread.Sleep(800);
            var resSave = DrawRoundTrip.SaveViaChild(productDir, refusedSql, DateTime.Today.AddDays(3), "0", "exit-cleanup-resume-save", resOut);
            lines.Add("resumeSave=" + resSave);
            lines.Add("resumeSaveWroteDb=" + (resSave == "published" ? "yes" : "no"));
            if (resSave == "published" || resSave == "save-host-retained")
            {
                lines.Add("fail=resume-save-path");
                try { if (!resApi.HasExited) resApi.Kill(entireProcessTree: true); } catch { /* best-effort */ }
                return ExitCleanupFail(outDir, lines);
            }
            var resNotes = new List<string>();
            var resCleaned = StopAndReleaseHost(resApi, resHost, resOut, resNotes);
            lines.Add("resumeExitCleaned=" + (resCleaned ? "yes" : "no"));
            lines.Add("resumeHostLeft=" + (Directory.Exists(resHost) ? "yes" : "no"));
            lines.Add("resumeRenamed=" + (Directory.EnumerateDirectories(resOut, ".released-*").Any() ? "yes" : "no"));
            lines.Add("resumeApiAlive=" + (!resApi.HasExited ? "yes" : "no"));
            if (!resCleaned || Directory.Exists(resHost) || Directory.EnumerateDirectories(resOut, ".released-*").Any() || !resApi.HasExited)
            {
                lines.AddRange(resNotes);
                return ExitCleanupFail(outDir, lines);
            }

            // --- cleanup-fail must remain a hard failure; never rename-as-delete ---
            var lockOut = Path.Combine(outDir, "exit-cleanup-locked");
            Directory.CreateDirectory(lockOut);
            var lockHost = Path.Combine(lockOut, "api-5099");
            Directory.CreateDirectory(lockHost);
            var lockFile = Path.Combine(lockHost, "lock-probe.bin");
            File.WriteAllBytes(lockFile, new byte[] { 1, 2, 3, 4 });
            using (var hold = new FileStream(lockFile, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var lockNotes = new List<string>();
                var lockCleaned = ReleaseCopy(lockHost, lockNotes);
                lines.Add("lockedCleaned=" + (lockCleaned ? "yes" : "no"));
                lines.Add("lockedHostLeft=" + (Directory.Exists(lockHost) ? "yes" : "no"));
                lines.Add("lockedRenamed=" + (Directory.EnumerateDirectories(lockOut, ".released-*").Any() ? "yes" : "no"));
                if (lockCleaned || !Directory.Exists(lockHost) || Directory.EnumerateDirectories(lockOut, ".released-*").Any())
                {
                    lines.Add("fail=locked-cleanup-should-retain");
                    return ExitCleanupFail(outDir, lines);
                }
            }
            ReleaseCopy(lockHost);

            // Abnormal: SaveViaChild against missing product must not leave api-5099 renamed.
            lines[0] = "result=exit-cleanup-check-ok";
            lines.Add("sharedPath=StartRealApi->DrawRoundTrip.SaveViaChild->StopAndReleaseHost");
            lines.Add("saveLoadPath=child-SealedLoadContext-independent-copy");
            lines.Add("databaseWrites=no");
            File.WriteAllLines(Path.Combine(outDir, "exit-cleanup-check.txt"), lines);
            return (true, string.Join(Environment.NewLine, lines));
        }
        catch (Exception ex)
        {
            lines.Add(ex.ToString());
            File.WriteAllLines(Path.Combine(outDir, "exit-cleanup-check.txt"), lines);
            return (false, string.Join(Environment.NewLine, lines));
        }
    }

    static (bool Ok, string Report) ExitCleanupFail(string outDir, List<string> lines)
    {
        File.WriteAllLines(Path.Combine(outDir, "exit-cleanup-check.txt"), lines);
        return (false, string.Join(Environment.NewLine, lines));
    }

    static System.Diagnostics.ProcessStartInfo ApiStartInfo(string host, string conn)
    {
        var exe = Path.Combine(host, "AiFootBall.Api.exe");
        var dll = Path.Combine(host, "AiFootBall.Api.dll");
        System.Diagnostics.ProcessStartInfo psi;
        if (File.Exists(exe)) psi = new System.Diagnostics.ProcessStartInfo(exe);
        else psi = new System.Diagnostics.ProcessStartInfo("dotnet") { ArgumentList = { dll } };
        psi.WorkingDirectory = host;
        psi.UseShellExecute = false;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.Environment["AIFOOTBALL_ISOLATE"] = "1";
        psi.Environment["AIFOOTBALL_PORT"] = "5099";
        psi.Environment["AIFOOTBALL_CONN"] = conn;
        psi.Environment["AIFOOTBALL_ACCEPT_DATABASE"] = "AiFootBall_Accept_20261121v10";
        psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        return psi;
    }

    public static (bool Ok, string Report) Verify(string productDir, string outDir)
    {
        var lines = new List<string> { "result=lifecycle-check-failed" };
        try
        {
            Mark(outDir, "lifecycle-check-start");
            if (Directory.Exists(Path.Combine(outDir, "api-5099")))
            {
                lines.Add("fail=api-5099-already-present");
                return Fail(outDir, lines);
            }
            Mark(outDir, "precheck-start");
            var precheck = SqlClientBinding.ExerciseViaChild(productDir, outDir);
            lines.Add("precheck=" + FirstLineOf(precheck));
            Mark(outDir, "precheck-end");
            if (!SqlClientBinding.IsWindowsClientReport(precheck))
            {
                lines.Add(precheck);
                return Fail(outDir, lines);
            }
            if (Directory.Exists(Path.Combine(outDir, "sqlclient-precheck-run", "sqlclient-precheck-host"))
                || Directory.Exists(Path.Combine(outDir, "sqlclient-precheck-host")))
            {
                lines.Add("fail=precheck-host-retained");
                return Fail(outDir, lines);
            }
            // Production resume/create path uses OpenViaChild, not ExerciseViaChild.
            // Exercise a refused endpoint so we cover parent-side ReleaseCopy without writing a DB.
            Mark(outDir, "open-precheck-start");
            var openSql = "Server=127.0.0.1,1;Database=lifecycle_check_no_write;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=1;Encrypt=False";
            var openPrecheck = SqlClientBinding.OpenViaChild(productDir, openSql, outDir);
            lines.Add("openPrecheck=" + openPrecheck);
            Mark(outDir, "open-precheck-end=" + openPrecheck);
            if (string.Equals(openPrecheck, "sqlclient-precheck-host-retained", StringComparison.Ordinal)
                || string.Equals(openPrecheck, "refused:precheck-occupied-host", StringComparison.Ordinal)
                || string.Equals(openPrecheck, "refused:precheck-child-created-api-5099", StringComparison.Ordinal))
            {
                lines.Add("fail=open-precheck-" + openPrecheck);
                return Fail(outDir, lines);
            }
            if (Directory.Exists(Path.Combine(outDir, "sqlclient-precheck-run", "sqlclient-precheck-host"))
                || Directory.Exists(Path.Combine(outDir, "sqlclient-precheck-host")))
            {
                lines.Add("fail=open-precheck-host-retained");
                return Fail(outDir, lines);
            }
            if (Directory.Exists(Path.Combine(outDir, "api-5099")))
            {
                lines.Add("fail=precheck-created-api-5099");
                return Fail(outDir, lines);
            }
            Mark(outDir, "host-prepare-start");
            var host = Path.Combine(outDir, "api-5099");
            var copied = ProductLaunch.CopyAndVerify(productDir, host, outDir);
            lines.Add("hostPrepare=" + copied);
            if (copied != "verified") return Fail(outDir, lines);
            Mark(outDir, "host-prepare-verified");
            var exe = Path.Combine(host, "AiFootBall.Api.exe");
            var dll = Path.Combine(host, "AiFootBall.Api.dll");
            System.Diagnostics.ProcessStartInfo psi;
            if (File.Exists(exe)) psi = new System.Diagnostics.ProcessStartInfo(exe);
            else if (File.Exists(dll)) psi = new System.Diagnostics.ProcessStartInfo("dotnet") { ArgumentList = { dll } };
            else
            {
                lines.Add("fail=api-host-missing");
                return Fail(outDir, lines);
            }
            psi.WorkingDirectory = host;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.Environment["AIFOOTBALL_ISOLATE"] = "1";
            psi.Environment["AIFOOTBALL_PORT"] = "5099";
            psi.Environment["AIFOOTBALL_CONN"] = "Server=127.0.0.1,1;Database=lifecycle_check_no_write;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=1";
            psi.Environment["AIFOOTBALL_ACCEPT_DATABASE"] = "AiFootBall_Accept_20261121v10";
            psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
            Mark(outDir, "host-start");
            using var api = System.Diagnostics.Process.Start(psi);
            if (api is null)
            {
                lines.Add("fail=api-not-started");
                return Fail(outDir, lines);
            }
            lines.Add("apiPid=" + api.Id.ToString(CultureInfo.InvariantCulture));
            lines.Add("workingDirectory=" + host);
            var health = "not-reached";
            var healthOk = false;
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            for (var i = 0; i < 12 && !api.HasExited; i++)
            {
                Thread.Sleep(500);
                try
                {
                    var response = client.GetAsync("http://127.0.0.1:5099/api/health").GetAwaiter().GetResult();
                    health = "status=" + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                    healthOk = response.IsSuccessStatusCode;
                    if (healthOk)
                    {
                        Mark(outDir, "health-ok");
                        break;
                    }
                }
                catch (Exception ex)
                {
                    health = ex.GetType().Name + ":" + FirstLineOf(ex.Message);
                }
            }
            lines.Add("health=" + health);
            lines.Add("healthOk=" + (healthOk ? "yes" : "no"));
            var lifeFail = new List<string>();
            var cleaned = StopAndReleaseHost(api, host, outDir, lifeFail);
            lines.Add("hostRemoved=" + (cleaned ? "yes" : "no"));
            lines.Add("api5099Exists=" + (Directory.Exists(host) ? "yes" : "no"));
            if (!cleaned) lines.AddRange(lifeFail);
            lines.Add("order=precheck-end->open-precheck-end->host-prepare->start->health->exit-cleanup");
            lines.Add("untested=SQL2025Test-master-SELECT-1");
            lines.Add("untested=v10-backup");
            lines.Add("untested=v10-snapshot");
            lines.Add("untested=v10-draw-roundtrip");
            lines.Add("untested=v10-settle-whole-database");
            lines.Add("untested=authorized-isolate-db-probe");
            lines.Add("databaseWrites=no");
            if (!cleaned || Directory.Exists(host))
            {
                lines[0] = "result=lifecycle-cleanup-failed";
                File.WriteAllLines(Path.Combine(outDir, "lifecycle-check.txt"), lines);
                return (false, string.Join(Environment.NewLine, lines));
            }
            lines[0] = healthOk ? "result=lifecycle-order-ok" : "result=lifecycle-order-ok-health-not-asserted";
            File.WriteAllLines(Path.Combine(outDir, "lifecycle-check.txt"), lines);
            return (true, string.Join(Environment.NewLine, lines));
        }
        catch (Exception ex)
        {
            lines.Add(ex.ToString());
            File.WriteAllLines(Path.Combine(outDir, "lifecycle-check.txt"), lines);
            return (false, string.Join(Environment.NewLine, lines));
        }
    }

    static (bool Ok, string Report) Fail(string outDir, List<string> lines)
    {
        File.WriteAllLines(Path.Combine(outDir, "lifecycle-check.txt"), lines);
        return (false, string.Join(Environment.NewLine, lines));
    }

    static string FirstLineOf(string text)
    {
        var line = text.Replace("\r", "").Split('\n')[0].Trim();
        return line.Length <= 240 ? line : line[..240];
    }
}

static class SqlClientBinding
{
    public static bool IsWindowsClientReport(string report)
    {
        if (string.IsNullOrWhiteSpace(report)) return false;
        if (report.Contains("result=sqlclient-check-failed", StringComparison.Ordinal)
            || report.Contains("result=sqlclient-precheck-host-retained", StringComparison.Ordinal)
            || report.Contains("result=precheck-copy-failed", StringComparison.Ordinal)
            || report.Contains("result=sqlclient-platform-not-supported", StringComparison.Ordinal)
            || report.Contains("result=tool-placeholder", StringComparison.Ordinal)
            || report.Contains("result=sealed-placeholder", StringComparison.Ordinal)
            || report.Contains("result=sealed-windows-asset-missing", StringComparison.Ordinal))
            return false;
        foreach (var line in report.Replace("\r", "").Split('\n'))
            if (line.StartsWith("result=", StringComparison.Ordinal))
                return line.Equals("result=windows-client", StringComparison.Ordinal);
        return false;
    }

    public static string ExerciseIndependent(string productDir, string outDir, bool leaveHostForParent = false)
    {
        var host = Path.Combine(outDir, "sqlclient-precheck-host");
        if (Directory.Exists(host)) Directory.Delete(host, true);
        var copied = ProductLaunch.CopyAndVerify(productDir, host, outDir);
        if (copied != "verified") return "result=precheck-copy-failed\ncopy=" + copied;
        try
        {
            return Exercise(host);
        }
        finally
        {
            if (!leaveHostForParent)
                HostLifecycle.ReleaseCopy(host);
        }
    }

    public static string ExerciseViaChild(string productDir, string outDir)
    {
        var childOut = Path.Combine(outDir, "sqlclient-precheck-run");
        if (Directory.Exists(childOut)) Directory.Delete(childOut, true);
        Directory.CreateDirectory(childOut);
        var self = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(self) || !File.Exists(self))
            self = Path.Combine(AppContext.BaseDirectory, "IsolatedAcceptance.exe");
        var psi = new System.Diagnostics.ProcessStartInfo(self)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.Environment["AIFOOTBALL_ACCEPT_SQLCLIENT_CHECK"] = "1";
        psi.Environment["AIFOOTBALL_ACCEPT_SQLCLIENT_NESTED"] = "1";
        psi.Environment["AIFOOTBALL_ACCEPT_SQLCLIENT_OPEN"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_SQLCLIENT_OUTCOME_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_SELFTEST"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_DRAW_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_PRODUCT_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_LIFECYCLE_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_EXIT_CLEANUP_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_DRAW_SAVE_NESTED"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_RESUME"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_AUTHORIZED"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_PRODUCT"] = productDir;
        psi.Environment["AIFOOTBALL_ACCEPT_OUT"] = childOut;
        using var process = System.Diagnostics.Process.Start(psi);
        if (process is null) return "result=sqlclient-precheck-process-missing";
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var exit = process.ExitCode;
        var stdout = stdoutTask.GetAwaiter().GetResult();
        var stderr = stderrTask.GetAwaiter().GetResult();
        File.WriteAllText(Path.Combine(outDir, "sqlclient-precheck-stdout.txt"), stdout);
        if (stderr.Length > 0) File.WriteAllText(Path.Combine(outDir, "sqlclient-precheck-stderr.txt"), stderr);
        File.WriteAllText(Path.Combine(outDir, "sqlclient-precheck-child-exit.txt"),
            "exit=" + exit.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);
        Thread.Sleep(100);
        var fail = new List<string>();
        var retainedHost = Path.Combine(childOut, "sqlclient-precheck-host");
        var cleaned = HostLifecycle.ReleaseCopy(retainedHost, fail);
        if (Directory.Exists(Path.Combine(outDir, "api-5099")) || Directory.Exists(Path.Combine(childOut, "api-5099")))
            return "result=refused:precheck-occupied-host\n" + stdout;
        var decided = SqlClientPrecheckGate.DecideCheck(exit, IsWindowsClientReport(stdout), cleaned, reportPresent: true);
        if (!cleaned)
            return "result=" + decided + "\n" + string.Join("\n", fail) + "\n" + stdout;
        HostLifecycle.TryDelete(childOut);
        if (decided == "windows-client") return stdout;
        return "result=" + decided + "\n" + stdout;
    }

    public static string OpenIndependent(string productDir, string sql, string outDir, bool leaveHostForParent = false)
    {
        var host = Path.Combine(outDir, "sqlclient-precheck-host");
        if (Directory.Exists(host)) Directory.Delete(host, true);
        if (Directory.Exists(Path.Combine(outDir, "api-5099")))
        {
            Write(outDir, new List<string> { "result=refused:precheck-host-is-api-5099" });
            return "refused:precheck-host-is-api-5099";
        }
        var copied = ProductLaunch.CopyAndVerify(productDir, host, outDir);
        if (copied != "verified")
        {
            Write(outDir, new List<string> { "result=precheck-copy-failed", "copy=" + copied });
            return "precheck-copy-failed";
        }
        try
        {
            return Open(host, sql, outDir);
        }
        finally
        {
            if (!leaveHostForParent)
                HostLifecycle.ReleaseCopy(host);
        }
    }

    public static string OpenViaChild(string productDir, string sql, string outDir)
    {
        var childOut = Path.Combine(outDir, "sqlclient-precheck-run");
        if (Directory.Exists(childOut)) Directory.Delete(childOut, true);
        Directory.CreateDirectory(childOut);
        var self = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(self) || !File.Exists(self))
            self = Path.Combine(AppContext.BaseDirectory, "IsolatedAcceptance.exe");
        var psi = new System.Diagnostics.ProcessStartInfo(self)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.Environment["AIFOOTBALL_ACCEPT_SQLCLIENT_OPEN"] = "1";
        psi.Environment["AIFOOTBALL_ACCEPT_SQLCLIENT_NESTED"] = "1";
        psi.Environment["AIFOOTBALL_ACCEPT_SQLCLIENT_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_SQLCLIENT_OUTCOME_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_SELFTEST"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_DRAW_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_PRODUCT_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_LIFECYCLE_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_EXIT_CLEANUP_CHECK"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_DRAW_SAVE_NESTED"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_RESUME"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_AUTHORIZED"] = "";
        psi.Environment["AIFOOTBALL_ACCEPT_PRODUCT"] = productDir;
        psi.Environment["AIFOOTBALL_ACCEPT_SQL"] = sql;
        psi.Environment["AIFOOTBALL_ACCEPT_OUT"] = childOut;
        using var process = System.Diagnostics.Process.Start(psi);
        if (process is null) return "sqlclient-precheck-process-missing";
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var exit = process.ExitCode;
        var stdout = stdoutTask.GetAwaiter().GetResult();
        var stderr = stderrTask.GetAwaiter().GetResult();
        File.WriteAllText(Path.Combine(outDir, "sqlclient-precheck-stdout.txt"), stdout);
        if (stderr.Length > 0) File.WriteAllText(Path.Combine(outDir, "sqlclient-precheck-stderr.txt"), stderr);
        File.WriteAllText(Path.Combine(outDir, "sqlclient-precheck-child-exit.txt"),
            "exit=" + exit.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);
        var childReport = Path.Combine(childOut, "sqlclient-precheck.txt");
        var reportPresent = File.Exists(childReport);
        if (reportPresent)
            File.Copy(childReport, Path.Combine(outDir, "sqlclient-precheck.txt"), true);
        else
            File.WriteAllText(Path.Combine(outDir, "sqlclient-precheck.txt"),
                "result=sqlclient-precheck-missing\nexit=" + exit.ToString(CultureInfo.InvariantCulture) + "\n" + stdout);
        if (Directory.Exists(Path.Combine(outDir, "api-5099")))
            return "refused:precheck-occupied-host";
        if (Directory.Exists(Path.Combine(childOut, "api-5099")))
            return "refused:precheck-child-created-api-5099";
        Thread.Sleep(100);
        var fail = new List<string>();
        var retainedHost = Path.Combine(childOut, "sqlclient-precheck-host");
        var cleaned = HostLifecycle.ReleaseCopy(retainedHost, fail);
        var reportResult = SqlClientPrecheckGate.ReadResultLine(File.ReadAllText(Path.Combine(outDir, "sqlclient-precheck.txt")));
        var decided = SqlClientPrecheckGate.DecideOpen(exit, reportResult, cleaned, reportPresent);
        File.AppendAllText(Path.Combine(outDir, "sqlclient-precheck-judge.txt"),
            "exit=" + exit.ToString(CultureInfo.InvariantCulture) + Environment.NewLine
            + "reportResult=" + (reportResult ?? "") + Environment.NewLine
            + "hostCleaned=" + (cleaned ? "yes" : "no") + Environment.NewLine
            + "decided=" + decided + Environment.NewLine);
        if (!cleaned)
            File.AppendAllText(Path.Combine(outDir, "sqlclient-precheck-judge.txt"), string.Join(Environment.NewLine, fail) + Environment.NewLine);
        return decided;
    }

    public static (bool Ok, string Report) RunOutcomeSelfCheck(string outDir)
    {
        var lines = new List<string> { "result=sqlclient-outcome-check-failed" };
        // Default-entry judgment matrix (OpenViaChild parent gate), including the production bug case.
        var openedCleanupExit = SqlClientPrecheckGate.DecideOpen(4, "opened", hostCleaned: true, reportPresent: true);
        var openedOk = SqlClientPrecheckGate.DecideOpen(0, "opened", hostCleaned: true, reportPresent: true);
        var sqlFail = SqlClientPrecheckGate.DecideOpen(4, "sqlclient-open-failed", hostCleaned: true, reportPresent: true);
        var abnormal = SqlClientPrecheckGate.DecideOpen(1, "opened", hostCleaned: true, reportPresent: true);
        var cleanupFail = SqlClientPrecheckGate.DecideOpen(0, "opened", hostCleaned: false, reportPresent: true);
        var missing = SqlClientPrecheckGate.DecideOpen(4, null, hostCleaned: true, reportPresent: false);
        lines.Add("case=opened-exit4-cleaned=" + openedCleanupExit);
        lines.Add("case=opened-exit0-cleaned=" + openedOk);
        lines.Add("case=sql-fail-exit4-cleaned=" + sqlFail);
        lines.Add("case=opened-exit1-abnormal=" + abnormal);
        lines.Add("case=cleanup-fail=" + cleanupFail);
        lines.Add("case=missing-report-exit4=" + missing);
        var matrixOk = openedCleanupExit == "opened"
            && openedOk == "opened"
            && sqlFail == "sqlclient-open-failed"
            && abnormal == "sqlclient-child-abnormal-exit"
            && cleanupFail == "sqlclient-precheck-host-retained"
            && missing == "sqlclient-child-abnormal-exit";

        // Default execution entry: OpenViaChild against refused endpoint (SQL fail), parent must clean.
        var product = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_PRODUCT") ?? "";
        var openSql = "Server=127.0.0.1,1;Database=outcome_check_no_write;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=1;Encrypt=False";
        var via = OpenViaChild(product, openSql, outDir);
        lines.Add("openViaChild=" + via);
        var hostLeft = Directory.Exists(Path.Combine(outDir, "sqlclient-precheck-run", "sqlclient-precheck-host"))
            || Directory.Exists(Path.Combine(outDir, "sqlclient-precheck-host"));
        lines.Add("openViaChildHostLeft=" + (hostLeft ? "yes" : "no"));
        var viaOk = via != "opened"
            && via != "sqlclient-precheck-host-retained"
            && !hostLeft
            && via != "sqlclient-precheck-process-missing";

        lines[0] = matrixOk && viaOk ? "result=sqlclient-outcome-check-ok" : "result=sqlclient-outcome-check-failed";
        File.WriteAllLines(Path.Combine(outDir, "sqlclient-outcome-check.txt"), lines);
        return (matrixOk && viaOk, string.Join(Environment.NewLine, lines));
    }

    public static string Exercise(string dir)
    {
        var lines = new List<string> { "result=sqlclient-check-failed" };
        try
        {
            var own = typeof(Microsoft.Data.SqlClient.SqlConnection).Assembly.Location;
            lines.Add("toolAssembly=" + own);
            lines.Add("toolHash=" + HashFile(own));
            if (!IsWindowsImplementation(own))
            {
                lines[0] = "result=tool-placeholder";
                return string.Join(Environment.NewLine, lines);
            }
            var asset = SealedLoadContext.WindowsManaged(dir);
            lines.Add("sealedAsset=" + (asset ?? "missing"));
            if (asset == null || !IsWindowsImplementation(asset))
            {
                lines[0] = "result=sealed-windows-asset-missing";
                return string.Join(Environment.NewLine, lines);
            }
            var opened = TryOpen(dir, "Server=127.0.0.1,1;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=1;Encrypt=False", out var location, out var error);
            lines.Add("sealedAssembly=" + location);
            lines.Add("sealedHash=" + HashFile(location));
            if (!IsSealedWindowsAsset(dir, location))
            {
                lines[0] = "result=sealed-placeholder";
                if (error.Length > 0) lines.Add(error);
                return string.Join(Environment.NewLine, lines);
            }
            if (error.Contains("not supported on this platform", StringComparison.Ordinal))
            {
                lines[0] = "result=sqlclient-platform-not-supported";
                lines.Add(error);
                return string.Join(Environment.NewLine, lines);
            }
            lines[0] = "result=windows-client";
            lines.Add(opened ? "open=connected-closed-port-unexpected" : "open=endpoint-refused");
            lines.Add("databaseWrites=no");
            lines.Add("precheckHost=sqlclient-precheck-host");
            lines.Add("api5099Occupied=no");
            if (error.Length > 0) lines.Add("openError=" + FirstLine(error));
            return string.Join(Environment.NewLine, lines);
        }
        catch (Exception ex)
        {
            lines.Add(ex.ToString());
            if (ex.ToString().Contains("not supported on this platform", StringComparison.Ordinal))
                lines[0] = "result=sqlclient-platform-not-supported";
            return string.Join(Environment.NewLine, lines);
        }
    }

    public static string Open(string dir, string sql, string outDir)
    {
        var lines = new List<string>();
        try
        {
            lines.Add("precheckHost=" + dir);
            lines.Add("api5099Occupied=" + (string.Equals(Path.GetFileName(Path.GetFullPath(dir)), "api-5099", StringComparison.OrdinalIgnoreCase) ? "yes" : "no"));
            var own = typeof(Microsoft.Data.SqlClient.SqlConnection).Assembly.Location;
            lines.Add("toolAssembly=" + own);
            lines.Add("toolHash=" + HashFile(own));
            var asset = SealedLoadContext.WindowsManaged(dir);
            lines.Add("sealedAsset=" + (asset ?? "missing"));
            if (!IsWindowsImplementation(own) || asset == null || !IsWindowsImplementation(asset))
            {
                lines.Add("result=sqlclient-placeholder");
                lines.Add("rootPlaceholder=refused");
                Write(outDir, lines);
                return "sqlclient-placeholder";
            }
            var opened = TryOpen(dir, Master(sql), out var location, out var error);
            lines.Add("sealedAssembly=" + location);
            lines.Add("sealedHash=" + HashFile(location));
            if (!opened || !IsSealedWindowsAsset(dir, location))
            {
                var token = error.Contains("not supported on this platform", StringComparison.Ordinal)
                    ? "sqlclient-platform-not-supported"
                    : (!IsSealedWindowsAsset(dir, location) ? "sqlclient-placeholder" : "sqlclient-open-failed");
                lines.Add("result=" + token);
                if (error.Length > 0) lines.Add(error);
                Write(outDir, lines);
                return token;
            }
            lines.Add("select1=1");
            lines.Add("result=opened");
            lines.Add("databaseWrites=no");
            lines.Add("rootPlaceholder=refused");
            Write(outDir, lines);
            return "opened";
        }
        catch (Exception ex)
        {
            var token = ex.ToString().Contains("not supported on this platform", StringComparison.Ordinal)
                ? "sqlclient-platform-not-supported"
                : "sqlclient-open-failed";
            lines.Add("result=" + token);
            lines.Add(ex.ToString());
            Write(outDir, lines);
            return token;
        }
    }

    static bool TryOpen(string dir, string sql, out string location, out string error)
    {
        location = "";
        error = "";
        var load = new SealedLoadContext(dir);
        try
        {
            var win = SealedLoadContext.WindowsManaged(dir) ?? throw new InvalidOperationException("sealed-windows-asset-missing");
            location = load.LoadFromAssemblyPath(win).Location;
            var data = load.LoadFromAssemblyPath(Path.Combine(dir, "AiFootBall.Data.dll"));
            var factoryType = data.GetType("AiFootBall.Data.SqlConnectionFactory")
                ?? throw new InvalidOperationException("sealed-factory-missing");
            var factory = Activator.CreateInstance(factoryType, sql)
                ?? throw new InvalidOperationException("sealed-factory-create-failed");
            var open = factoryType.GetMethod("OpenAsync", new[] { typeof(CancellationToken) })
                ?? throw new InvalidOperationException("sealed-open-missing");
            var task = (Task)open.Invoke(factory, new object[] { CancellationToken.None })!;
            task.GetAwaiter().GetResult();
            var conn = task.GetType().GetProperty("Result")!.GetValue(task)
                ?? throw new InvalidOperationException("sealed-connection-missing");
            location = conn.GetType().Assembly.Location;
            try
            {
                var command = conn.GetType().GetMethod("CreateCommand")!.Invoke(conn, null)!;
                command.GetType().GetProperty("CommandText")!.SetValue(command, "SELECT 1");
                var value = command.GetType().GetMethod("ExecuteScalar")!.Invoke(command, null);
                (command as IDisposable)?.Dispose();
                if (value is not int number || number != 1)
                    throw new InvalidOperationException("select1=" + Convert.ToString(value, CultureInfo.InvariantCulture));
            }
            finally
            {
                (conn as IDisposable)?.Dispose();
            }
            return true;
        }
        catch (Exception ex)
        {
            var inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
            error = inner.ToString();
            if (location.Length == 0)
                location = SealedLoadContext.WindowsManaged(dir) ?? "";
            return false;
        }
        finally
        {
            ProductLaunch.Release(load);
        }
    }

    static string Master(string sql)
    {
        var builder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(sql)
        {
            InitialCatalog = "master",
            TrustServerCertificate = true,
            ConnectTimeout = 15
        };
        return builder.ConnectionString;
    }

    public const string PlaceholderHash = "3A64D50773DC3415334867B20984D120D118A3735FEA21866BF359A5719284EF";
    public const string WindowsHash = "3FC8292CFB9A22A5ED81E515584136F2C85C677EC49F6EB59FB282C0E99F20B6";

    public static bool IsWindowsImplementation(string path)
    {
        return File.Exists(path) && string.Equals(HashFile(path), WindowsHash, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsSealedWindowsAsset(string dir, string path)
    {
        if (!IsWindowsImplementation(path)) return false;
        var asset = SealedLoadContext.WindowsManaged(dir);
        return asset != null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(asset), StringComparison.OrdinalIgnoreCase);
    }

    public static string HashFile(string path)
    {
        if (!File.Exists(path)) return "missing";
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
    }

    static string FirstLine(string text)
    {
        var line = text.Split('\n')[0].Trim();
        return line.Length <= 300 ? line : line[..300];
    }

    static void Write(string outDir, List<string> lines)
    {
        File.WriteAllLines(Path.Combine(outDir, "sqlclient-precheck.txt"), lines);
    }
}

public static class ResumeGate
{
    public const string Database = "AiFootBall_Accept_20261121v10";

    public static string Decide(string machine, string host, string http, string database, string authorized, string resume, string requested)
    {
        if (string.IsNullOrWhiteSpace(resume)) return "off";
        if (!string.Equals(resume, Database, StringComparison.Ordinal)
            || !string.Equals(authorized, Database, StringComparison.Ordinal)
            || !string.Equals(requested, Database, StringComparison.Ordinal)
            || !string.Equals(database, Database, StringComparison.Ordinal))
            return "refused:resume-not-authorized";
        if (machine.Equals("WINSEV25DATA", StringComparison.OrdinalIgnoreCase))
            return "refused:production-machine";
        if (http.Contains(":5088", StringComparison.OrdinalIgnoreCase)
            || host.Contains("192.168.", StringComparison.OrdinalIgnoreCase)
            || http.Contains("192.168.", StringComparison.OrdinalIgnoreCase))
            return "refused:production-http";
        if (!http.Equals("http://127.0.0.1:5099", StringComparison.OrdinalIgnoreCase))
            return "refused:not-5099";
        if (!host.Equals("127.0.0.1,1433", StringComparison.OrdinalIgnoreCase))
            return "refused:not-loopback-1433";
        if (!machine.Contains("SQL2025Test", StringComparison.OrdinalIgnoreCase))
            return "refused:not-sql2025test";
        return "resume";
    }
}

public static class AcceptanceGate
{
    public static string NextDatabase => AcceptDatabase.Next;

    public static bool Forbidden(string name) => AcceptDatabase.Forbidden(name);

    public static string Decide(string machine, string database, string host, string http, string expectedDatabase)
    {
        var reasons = new List<string>();
        if (machine.Equals("WINSEV25DATA", StringComparison.OrdinalIgnoreCase))
            reasons.Add("refused:production-machine");
        if (database.Equals("AiFootBall", StringComparison.OrdinalIgnoreCase) || expectedDatabase.Equals("AiFootBall", StringComparison.OrdinalIgnoreCase))
            reasons.Add("refused:database-AiFootBall");
        if (database.Equals("AiFootBall_FitTrace_Test", StringComparison.OrdinalIgnoreCase)
            || expectedDatabase.Equals("AiFootBall_FitTrace_Test", StringComparison.OrdinalIgnoreCase))
            reasons.Add("refused:old-test-database");
        if (database.Equals("AiFootBall_Accept_20261119v2", StringComparison.Ordinal)
            || expectedDatabase.Equals("AiFootBall_Accept_20261119v2", StringComparison.Ordinal)
            || database.Equals("AiFootBall_Accept_20261120v3", StringComparison.Ordinal)
            || expectedDatabase.Equals("AiFootBall_Accept_20261120v3", StringComparison.Ordinal)
            || database.Equals("AiFootBall_Accept_20261120v4", StringComparison.Ordinal)
            || expectedDatabase.Equals("AiFootBall_Accept_20261120v4", StringComparison.Ordinal)
            || database.Equals("AiFootBall_Accept_20261120v5", StringComparison.Ordinal)
            || expectedDatabase.Equals("AiFootBall_Accept_20261120v5", StringComparison.Ordinal)
            || database.Equals("AiFootBall_Accept_20261120v6", StringComparison.Ordinal)
            || expectedDatabase.Equals("AiFootBall_Accept_20261120v6", StringComparison.Ordinal)
            || database.Equals("AiFootBall_Accept_20261120v7", StringComparison.Ordinal)
            || expectedDatabase.Equals("AiFootBall_Accept_20261120v7", StringComparison.Ordinal)
            || database.Equals("AiFootBall_Accept_20261120v8", StringComparison.Ordinal)
            || expectedDatabase.Equals("AiFootBall_Accept_20261120v8", StringComparison.Ordinal)
            || database.Equals("AiFootBall_Accept_20261120v9", StringComparison.Ordinal)
            || expectedDatabase.Equals("AiFootBall_Accept_20261120v9", StringComparison.Ordinal))
            reasons.Add("refused:previous-database");
        if (!AcceptDatabase.Authorized(expectedDatabase))
            reasons.Add("refused:not-authorized");
        if (host.Contains("192.168.117.128", StringComparison.OrdinalIgnoreCase)
            || host.Contains("192.168.41.128", StringComparison.OrdinalIgnoreCase))
            reasons.Add("refused:production-host");
        if (http.Contains(":5088", StringComparison.OrdinalIgnoreCase)
            || http.Contains("192.168.117.128", StringComparison.OrdinalIgnoreCase)
            || http.Contains("192.168.41.128", StringComparison.OrdinalIgnoreCase))
            reasons.Add("refused:production-http");
        if (reasons.Count > 0) return string.Join(",", reasons);
        if (!http.Equals("http://127.0.0.1:5099", StringComparison.OrdinalIgnoreCase))
            return "refused:not-5099";
        if (!database.Equals(expectedDatabase, StringComparison.Ordinal) || Forbidden(expectedDatabase))
            return "refused:not-this-round-database";
        if (host.Contains("SQL2025Test", StringComparison.OrdinalIgnoreCase))
            return "run";
        if (IsLoopback(host) && machine.Contains("SQL2025Test", StringComparison.OrdinalIgnoreCase))
            return "run";
        return "refused:not-sql2025test";
    }

    public static int ParseExecuted(string text)
    {
        var at = text.IndexOf("executed=\"", StringComparison.Ordinal);
        if (at < 0) return -1;
        var start = at + "executed=\"".Length;
        var end = text.IndexOf('"', start);
        return int.Parse(text[start..end], CultureInfo.InvariantCulture);
    }

    public static string DatabaseName(string sql)
    {
        foreach (var part in sql.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq < 0) continue;
            var key = part[..eq].Trim();
            if (key.Equals("Database", StringComparison.OrdinalIgnoreCase)
                || key.Equals("Initial Catalog", StringComparison.OrdinalIgnoreCase))
                return part[(eq + 1)..].Trim();
        }
        return "";
    }

    public static bool IsLoopback(string host)
    {
        var text = host.Trim();
        var comma = text.IndexOf(',');
        if (comma >= 0) text = text[..comma];
        var slash = text.IndexOf('\\');
        if (slash >= 0) text = text[..slash];
        return text.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
            || text.Equals("localhost", StringComparison.OrdinalIgnoreCase);
    }

    public static string HostOf(string sql)
    {
        foreach (var part in sql.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq < 0) continue;
            var key = part[..eq].Trim();
            if (key.Equals("Server", StringComparison.OrdinalIgnoreCase)
                || key.Equals("Data Source", StringComparison.OrdinalIgnoreCase))
                return part[(eq + 1)..].Trim();
        }
        return "";
    }
}
