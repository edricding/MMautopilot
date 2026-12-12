$ErrorActionPreference = 'Stop'

# MMAutopilot 编译脚本
# 不需要 Visual Studio / MSBuild，直接用系统自带的 .NET Framework 编译器

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw   = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$wpf  = Join-Path $fw 'WPF'
$csc  = Join-Path $fw 'csc.exe'
$lib  = Join-Path $here 'lib'
$bin  = Join-Path $here 'bin'
$out  = Join-Path $bin 'MMAutopilot.exe'

if (-not (Test-Path $csc)) {
  throw "找不到 csc.exe: $csc (需要 .NET Framework 4.x)"
}

New-Item -ItemType Directory -Force -Path $bin | Out-Null

$refs = @()
$refs += '/r:"' + (Join-Path $wpf 'PresentationFramework.dll') + '"'
$refs += '/r:"' + (Join-Path $wpf 'PresentationCore.dll') + '"'
$refs += '/r:"' + (Join-Path $wpf 'WindowsBase.dll') + '"'
$refs += '/r:"' + (Join-Path $fw  'System.Xaml.dll') + '"'
$refs += '/r:"' + (Join-Path $fw  'System.Drawing.dll') + '"'
$refs += '/r:"' + (Join-Path $fw  'System.dll') + '"'
$refs += '/r:"' + (Join-Path $fw  'System.Core.dll') + '"'
$refs += '/r:"' + (Join-Path $fw  'System.Web.Extensions.dll') + '"'
$refs += '/r:"' + (Join-Path $lib 'Microsoft.Web.WebView2.Core.dll') + '"'
$refs += '/r:"' + (Join-Path $lib 'Microsoft.Web.WebView2.Wpf.dll') + '"'

$srcs = @()
foreach ($f in Get-ChildItem (Join-Path $here 'src\*.cs')) {
  $srcs += '"' + $f.FullName + '"'
}

$cargs = @()
$cargs += '/nologo'
$cargs += '/target:winexe'
$cargs += '/platform:x64'
$cargs += '/optimize+'
$cargs += '/out:"' + $out + '"'
$cargs += '/win32manifest:"' + (Join-Path $here 'src\app.manifest') + '"'
$cargs += '/win32icon:"' + (Join-Path $here 'assets\icon\app.ico') + '"'
$cargs += $refs
$cargs += $srcs

Write-Host 'compiling...' -ForegroundColor DarkGray
& $csc $cargs | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0) {
  Write-Host 'BUILD FAILED' -ForegroundColor Red
  exit 1
}


# ---- MMRecorder（独立录制工具）----
$recOut = Join-Path $bin 'MMRecorder.exe'
$recSrcs = @()
foreach ($f in Get-ChildItem (Join-Path $here 'src\recorder\*.cs')) {
  $recSrcs += '"' + $f.FullName + '"'
}
$recArgs = @()
$recArgs += '/nologo'
$recArgs += '/target:winexe'
$recArgs += '/platform:x64'
$recArgs += '/optimize+'
$recArgs += '/out:"' + $recOut + '"'
$recArgs += '/win32manifest:"' + (Join-Path $here 'src\app.manifest') + '"'
$recArgs += '/win32icon:"' + (Join-Path $here 'assets\icon\recorder.ico') + '"'
$recArgs += '/r:"' + (Join-Path $wpf 'PresentationFramework.dll') + '"'
$recArgs += '/r:"' + (Join-Path $wpf 'PresentationCore.dll') + '"'
$recArgs += '/r:"' + (Join-Path $wpf 'WindowsBase.dll') + '"'
$recArgs += '/r:"' + (Join-Path $fw  'System.Xaml.dll') + '"'
$recArgs += '/r:"' + (Join-Path $fw  'System.dll') + '"'
$recArgs += '/r:"' + (Join-Path $fw  'System.Core.dll') + '"'
$recArgs += '/r:"' + (Join-Path $fw  'System.Web.Extensions.dll') + '"'
$recArgs += '/r:"' + (Join-Path $lib 'Microsoft.Web.WebView2.Core.dll') + '"'
$recArgs += '/r:"' + (Join-Path $lib 'Microsoft.Web.WebView2.Wpf.dll') + '"'
$recArgs += $recSrcs
Write-Host 'compiling MMRecorder...' -ForegroundColor DarkGray
& $csc $recArgs | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0) {
  Write-Host 'MMRecorder BUILD FAILED' -ForegroundColor Red
  exit 1
}

# ---- 运行时所需文件 ----
Copy-Item (Join-Path $lib 'WebView2Loader.dll')              (Join-Path $bin 'WebView2Loader.dll') -Force
Copy-Item (Join-Path $lib 'Microsoft.Web.WebView2.Core.dll') (Join-Path $bin 'Microsoft.Web.WebView2.Core.dll') -Force
Copy-Item (Join-Path $lib 'Microsoft.Web.WebView2.Wpf.dll')  (Join-Path $bin 'Microsoft.Web.WebView2.Wpf.dll') -Force
Copy-Item (Join-Path $here 'assets\icon\app.ico')            (Join-Path $bin 'app.ico') -Force
Copy-Item (Join-Path $here 'assets\icon\recorder.ico')       (Join-Path $bin 'recorder.ico') -Force
Copy-Item (Join-Path $here 'ocr.ps1')                        (Join-Path $bin 'ocr.ps1') -Force
Copy-Item (Join-Path $here 'tools\capture-template.cmd')    (Join-Path $bin 'capture-template.cmd') -Force
Copy-Item (Join-Path $here 'tools\api.cmd')                 (Join-Path $bin 'api.cmd') -Force

# WinDivert（抓包驱动）：dll 与 sys 必须放在同一目录
if (Test-Path (Join-Path $lib 'WinDivert.dll')) {
  New-Item -ItemType Directory -Force -Path (Join-Path $bin 'driver') | Out-Null
  Copy-Item (Join-Path $lib 'WinDivert.dll') (Join-Path $bin 'driver\WinDivert.dll') -Force
  if (Test-Path (Join-Path $lib 'WinDivert64.sys')) {
    Copy-Item (Join-Path $lib 'WinDivert64.sys') (Join-Path $bin 'driver\WinDivert64.sys') -Force
  }
}

if (Test-Path (Join-Path $lib 'interception.dll')) {
  New-Item -ItemType Directory -Force -Path (Join-Path $bin 'driver') | Out-Null
  Copy-Item (Join-Path $lib 'interception.dll') (Join-Path $bin 'driver\interception.dll') -Force
}

foreach ($d in @('templates', 'scripts')) {
  $srcDir = Join-Path $here $d
  $dstDir = Join-Path $bin $d
  if (Test-Path $srcDir) {
    Remove-Item $dstDir -Recurse -Force -ErrorAction SilentlyContinue
    Copy-Item $srcDir $dstDir -Recurse -Force
  }
}

Remove-Item (Join-Path $bin 'recorder-ui') -Recurse -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $here 'src\recorder\ui') (Join-Path $bin 'recorder-ui') -Recurse -Force
Copy-Item (Join-Path $here 'src\ui\style.css') (Join-Path $bin 'recorder-ui\style.css') -Force


# 脚本复制校验：避免出现 bin\scripts 只有空文件夹的情况
$srcCount = 0
Get-ChildItem (Join-Path $here 'scripts') -Recurse -Filter '*.mmap' -ErrorAction SilentlyContinue | ForEach-Object { $srcCount = $srcCount + 1 }
$dstCount = 0
Get-ChildItem (Join-Path $bin 'scripts') -Recurse -Filter '*.mmap' -ErrorAction SilentlyContinue | ForEach-Object { $dstCount = $dstCount + 1 }
if ($srcCount -ne $dstCount) {
  Write-Host ('script check FAILED: src=' + $srcCount + ' bin=' + $dstCount) -ForegroundColor Red
  exit 1
}
Write-Host ('script check OK: ' + $dstCount + ' mmap files') -ForegroundColor DarkGray

Remove-Item (Join-Path $bin 'ui') -Recurse -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $here 'src\ui') (Join-Path $bin 'ui') -Recurse -Force

$kb = [math]::Round((Get-Item $out).Length / 1KB)
Write-Host ('OK -> ' + $out + '  (' + $kb + ' KB)') -ForegroundColor Green
Write-Host '运行: 进入 bin 目录执行 MMAutopilot.exe' -ForegroundColor DarkGray
