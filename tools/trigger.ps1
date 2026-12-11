# 抓包期间自动触发「打开货币面板」，生成网络流量
# 由 capture.cmd 以管理员身份启动
$ErrorActionPreference = 'SilentlyContinue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$markers = Join-Path $here 'markers.txt'
$api = 'http://127.0.0.1:8737/api/cmd'

Add-Content $markers ('@{0}|start' -f (Get-Date -Format 'HH:mm:ss.fff'))

foreach ($i in 1..3) {
  Start-Sleep -Seconds 10
  Add-Content $markers ('@{0}|open-{1}-begin' -f (Get-Date -Format 'HH:mm:ss.fff'), $i)
  try { Invoke-WebRequest -Uri "$api`?c=verify&k=mmp" -UseBasicParsing -TimeoutSec 30 | Out-Null } catch { }
  Add-Content $markers ('@{0}|open-{1}-end' -f (Get-Date -Format 'HH:mm:ss.fff'), $i)
}
