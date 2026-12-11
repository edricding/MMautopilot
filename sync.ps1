# MMautopilot 一键同步脚本
# 用法:
#   .\sync.ps1                      自动生成提交信息并推送
#   .\sync.ps1 "fix: 修复面板读取"   使用指定提交信息

param(
  [string]$Message = ""
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Push-Location $here
try {
  # 没有改动就直接结束
  $changes = git status --porcelain
  if (-not $changes) {
    Write-Host '没有需要同步的改动。' -ForegroundColor DarkGray
    return
  }

  if (-not $Message) {
    $count = ($changes | Measure-Object).Count
    $Message = 'chore: 同步改动 (' + $count + ' 个文件) ' + (Get-Date -Format 'yyyy-MM-dd HH:mm')
  }

  git add -A
  git commit -m $Message | Out-Null
  git push origin HEAD 2>&1 | ForEach-Object { Write-Host $_ }

  Write-Host ('已同步到 GitHub: ' + $Message) -ForegroundColor Green
}
finally {
  Pop-Location
}
