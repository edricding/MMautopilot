param([string]$Path, [string]$Out)

# Windows 内置 OCR。输出每个词的坐标，便于按位置取字段。
# 不用 StorageFile（WinRT 文件代理会拒绝），改用 FileStream + AsRandomAccessStream。
$ErrorActionPreference = 'Stop'
$lines = @()
try {
  Add-Type -AssemblyName System.Runtime.WindowsRuntime | Out-Null
  $null = [Windows.Media.Ocr.OcrEngine, Windows.Media.Ocr, ContentType = WindowsRuntime]
  $null = [Windows.Globalization.Language, Windows.Globalization, ContentType = WindowsRuntime]
  $null = [Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics.Imaging, ContentType = WindowsRuntime]

  $asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and
    $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]

  function Await($op, $type) {
    $t = $asTask.MakeGenericMethod($type).Invoke($null, @($op))
    [void]$t.GetAwaiter().GetResult()
    return $t.Result
  }

  $fs = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
  $ras = [System.IO.WindowsRuntimeStreamExtensions]::AsRandomAccessStream($fs)
  $decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($ras)) ([Windows.Graphics.Imaging.BitmapDecoder])
  $bitmap = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])

  $lang = New-Object Windows.Globalization.Language 'zh-Hans'
  $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage($lang)
  if (-not $engine) { $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages() }

  if (-not $engine) {
    $lines += 'OCR_NO_ENGINE'
  } else {
    $result = Await ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
    $lines += ('OCR_SIZE ' + $bitmap.PixelWidth + 'x' + $bitmap.PixelHeight)
    foreach ($line in $result.Lines) {
      foreach ($wd in $line.Words) {
        $r = $wd.BoundingRect
        $lines += ('{0},{1},{2},{3}|{4}' -f [int]$r.X, [int]$r.Y, [int]$r.Width, [int]$r.Height, $wd.Text)
      }
    }
  }
  $fs.Close()
}
catch {
  $lines += ('OCR_ERR ' + $_.Exception.Message)
}

if ($Out) {
  [System.IO.File]::WriteAllLines($Out, [string[]]$lines, [System.Text.Encoding]::UTF8)
} else {
  $lines | ForEach-Object { Write-Output $_ }
}
