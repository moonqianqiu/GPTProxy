param(
    [Parameter(Mandatory = $true)]
    [string]$PublishDir
)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $PublishDir 'ChatGptProxy.exe'
$log = Join-Path $PublishDir 'app.log'

if (-not (Test-Path $exe)) {
    throw "未找到 $exe"
}
if (-not (Test-Path (Join-Path $PublishDir 'resources.pri'))) {
    throw "resources.pri 未发布：$PublishDir"
}

$p = Start-Process -FilePath $exe -ArgumentList '--test' -PassThru -Wait -WindowStyle Hidden
if ($p.ExitCode -ne 2) {
    throw "启动冒烟失败，退出码 $($p.ExitCode)（预期 2：代理未运行）"
}
if (-not (Test-Path $log)) {
    throw "app.log 未写入 exe 所在目录"
}

$p = Start-Process -FilePath $exe -ArgumentList '--ui-smoke' -PassThru -Wait
if ($p.ExitCode -ne 0) {
    Get-Content $log -ErrorAction SilentlyContinue
    throw "UI 冒烟失败，退出码 $($p.ExitCode)"
}

if ((Get-Content $log -Raw) -notmatch 'UI smoke') {
    throw "UI 冒烟日志缺失"
}
