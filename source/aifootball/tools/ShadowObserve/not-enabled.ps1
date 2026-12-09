# 影子观测脚本。默认拒绝。不采集，不写库，不启动服务。
if ($env:AIFOOTBALL_SHADOW_CONFIRM -ne 'user-confirmed-shadow') {
    Write-Output 'status=not-enabled'
    exit 2
}
Write-Output 'status=plan-only-no-collect'
exit 2
