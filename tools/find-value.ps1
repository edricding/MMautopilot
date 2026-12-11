# 在抓包结果里搜索指定数值的各种编码
# 用法: powershell -File tools\find-value.ps1 -File capture1.txt -Value 247346
param(
  [string]$File,
  [long[]]$Value = @()
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $File)) { throw "找不到抓包文件: $File" }

function Encodings([long]$v) {
  $list = @()

  # 小端 uint32 / uint64
  $list += ,@('u32le', [BitConverter]::ToString([BitConverter]::GetBytes([uint32]$v)).Replace('-', ''))
  $list += ,@('u64le', [BitConverter]::ToString([BitConverter]::GetBytes([uint64]$v)).Replace('-', ''))

  # 大端 uint32
  $be = [BitConverter]::GetBytes([uint32]$v)
  [Array]::Reverse($be)
  $list += ,@('u32be', [BitConverter]::ToString($be).Replace('-', ''))

  # protobuf varint
  $n = [uint64]$v
  $bytes = @()
  do {
    $b = $n -band 0x7F
    $n = $n -shr 7
    if ($n -gt 0) { $b = $b -bor 0x80 }
    $bytes += [byte]$b
  } while ($n -gt 0)
  $list += ,@('varint', [BitConverter]::ToString($bytes).Replace('-', ''))

  # ASCII 十进制
  $list += ,@('ascii', [BitConverter]::ToString([System.Text.Encoding]::ASCII.GetBytes([string]$v)).Replace('-', ''))

  return $list
}

$lines = Get-Content $File
Write-Host ("抓包文件: {0}  共 {1} 行" -f $File, $lines.Count)

foreach ($v in $Value) {
  Write-Host ""
  Write-Host ("=== 搜索数值 {0} ===" -f $v)
  $encs = Encodings $v
  foreach ($e in $encs) {
    $name = $e[0]; $hex = $e[1]
    if ([string]::IsNullOrEmpty($hex)) { continue }
    $hits = $lines | Where-Object { $_.ToUpper().Contains($hex) }
    if ($hits) {
      Write-Host ("  [{0}] 命中 {1} 个包  hex={2}" -f $name, ($hits | Measure-Object).Count, $hex) -ForegroundColor Green
      $hits | Select-Object -First 3 | ForEach-Object {
        $parts = $_ -split '\|'
        Write-Host ("     t={0}ms  {1}" -f $parts[0], $parts[1])
        # 打印命中位置前后 60 字节
        $hexAll = $parts[3]
        $idx = $hexAll.ToUpper().IndexOf($hex)
        $from = [Math]::Max(0, $idx - 120)
        $len = [Math]::Min(240, $hexAll.Length - $from)
        Write-Host ("     ..." + $hexAll.Substring($from, $len) + "...") -ForegroundColor DarkGray
      }
    }
  }
}
