using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public class SqlClientPrecheckGateTests
{
    [Fact]
    public void Open_parent_accepts_opened_when_child_exit_4_after_cleanup_success()
    {
        // Production bug: child wrote result=opened/select1=1 but exited 4 on self-delete;
        // parent ReleaseCopy succeeded and must not refuse solely on exit code.
        Assert.Equal("opened", SqlClientPrecheckGate.DecideOpen(
            exitCode: 4, reportResult: "opened", hostCleaned: true, reportPresent: true));
        Assert.Equal("opened", SqlClientPrecheckGate.DecideOpen(
            exitCode: 0, reportResult: "opened", hostCleaned: true, reportPresent: true));
    }

    [Fact]
    public void Open_parent_rejects_sql_failure_abnormal_exit_and_cleanup_failure()
    {
        Assert.Equal("sqlclient-open-failed", SqlClientPrecheckGate.DecideOpen(
            4, "sqlclient-open-failed", hostCleaned: true, reportPresent: true));
        Assert.Equal("sqlclient-platform-not-supported", SqlClientPrecheckGate.DecideOpen(
            4, "sqlclient-platform-not-supported", hostCleaned: true, reportPresent: true));
        Assert.Equal("sqlclient-child-abnormal-exit", SqlClientPrecheckGate.DecideOpen(
            1, "opened", hostCleaned: true, reportPresent: true));
        Assert.Equal("sqlclient-child-abnormal-exit", SqlClientPrecheckGate.DecideOpen(
            -1, "opened", hostCleaned: true, reportPresent: true));
        Assert.Equal("sqlclient-precheck-host-retained", SqlClientPrecheckGate.DecideOpen(
            0, "opened", hostCleaned: false, reportPresent: true));
        Assert.Equal("sqlclient-child-abnormal-exit", SqlClientPrecheckGate.DecideOpen(
            4, null, hostCleaned: true, reportPresent: false));
    }

    [Fact]
    public void Check_parent_same_cleanup_vs_sql_split()
    {
        Assert.Equal("windows-client", SqlClientPrecheckGate.DecideCheck(
            4, windowsClient: true, hostCleaned: true, reportPresent: true));
        Assert.Equal("sqlclient-check-failed", SqlClientPrecheckGate.DecideCheck(
            4, windowsClient: false, hostCleaned: true, reportPresent: true));
        Assert.Equal("sqlclient-precheck-host-retained", SqlClientPrecheckGate.DecideCheck(
            0, windowsClient: true, hostCleaned: false, reportPresent: true));
        Assert.Equal("sqlclient-child-abnormal-exit", SqlClientPrecheckGate.DecideCheck(
            137, windowsClient: true, hostCleaned: true, reportPresent: true));
    }

    [Fact]
    public void ReadResultLine_reads_structured_child_report()
    {
        Assert.Equal("opened", SqlClientPrecheckGate.ReadResultLine("select1=1\r\nresult=opened\r\n"));
        Assert.Equal("opened", SqlClientPrecheckGate.ReadResultLine("result=opened\ntoolHash=ABC"));
        Assert.Null(SqlClientPrecheckGate.ReadResultLine("select1=1\n"));
    }
}
