# MMautopilot packet sniffer (WinDivert, sniff mode). Requires Administrator.
param(
  [string]$Out = 'capture.txt',
  [int]$Seconds = 60,
  [string]$Filter = 'tcp.DstPort == 16000 or tcp.SrcPort == 16000',
  [string]$Dll = ''
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$LogFile = $Out + '.log'
function Log([string]$m) {
  try { Add-Content -LiteralPath $LogFile -Value ((Get-Date -Format 'HH:mm:ss.fff') + '  ' + $m) -ErrorAction SilentlyContinue } catch { }
}

try {
  if (-not $Dll) { $Dll = Join-Path (Split-Path -Parent $here) 'lib\WinDivert.dll' }
  if (-not (Test-Path $Dll)) { $Dll = 'D:\Program Files\Score2\WinDivert.dll' }
  if (-not (Test-Path $Dll)) { throw 'WinDivert.dll not found' }
  Log ('DLL: ' + $Dll)

  $src = @'
using System;
using System.Runtime.InteropServices;
public static class WD
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibrary(string path);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr GetProcAddress(IntPtr h, string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi, SetLastError = true)]
    delegate IntPtr OpenFn(string filter, int layer, short priority, ulong flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, SetLastError = true)]
    delegate bool RecvFn(IntPtr handle, IntPtr packet, uint packetLen, out uint recvLen, IntPtr addr);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, SetLastError = true)]
    delegate bool CloseFn(IntPtr handle);
    static OpenFn _open; static RecvFn _recv; static CloseFn _close;
    public static bool Init(string dllPath)
    {
        IntPtr h = LoadLibrary(dllPath);
        if (h == IntPtr.Zero) return false;
        IntPtr a = GetProcAddress(h, "WinDivertOpen");
        IntPtr b = GetProcAddress(h, "WinDivertRecv");
        IntPtr c = GetProcAddress(h, "WinDivertClose");
        if (a == IntPtr.Zero || b == IntPtr.Zero || c == IntPtr.Zero) return false;
        _open = (OpenFn)Marshal.GetDelegateForFunctionPointer(a, typeof(OpenFn));
        _recv = (RecvFn)Marshal.GetDelegateForFunctionPointer(b, typeof(RecvFn));
        _close = (CloseFn)Marshal.GetDelegateForFunctionPointer(c, typeof(CloseFn));
        return true;
    }
    public static IntPtr SniffOpen(string f, int l, short p, ulong fl) { return _open(f, l, p, fl); }
    public static bool SniffRecv(IntPtr h, IntPtr pkt, uint len, out uint recvLen, IntPtr addr) { return _recv(h, pkt, len, out recvLen, addr); }
    public static bool SniffClose(IntPtr h) { return _close(h); }
}
'@
  Add-Type -TypeDefinition $src -Language CSharp
  if (-not [WD]::Init($Dll)) { throw 'WinDivert init failed (need Administrator)' }

  $handle = [WD]::SniffOpen($Filter, 0, 0, 1)
  if ($handle -eq [IntPtr]::Zero) {
    $err = [System.Runtime.InteropServices.Marshal]::GetLastWin32Error()
    throw ('WinDivertOpen failed, win32 error ' + $err)
  }
  Log ('Filter: ' + $Filter)
  Log ('Output: ' + $Out + '  ' + $Seconds + 's')

  $packet = [System.Runtime.InteropServices.Marshal]::AllocHGlobal(65535)
  $addr = [System.Runtime.InteropServices.Marshal]::AllocHGlobal(128)
  $sw = [System.Diagnostics.Stopwatch]::StartNew()
  $fs = [System.IO.File]::Create($Out)
  $bw = New-Object System.IO.BinaryWriter($fs)
  $count = 0
  $last = 0

  try {
    while ($sw.Elapsed.TotalSeconds -lt $Seconds) {
      $recvLen = 0
      $ok = [WD]::SniffRecv($handle, $packet, 65535, [ref]$recvLen, $addr)
      if (-not $ok) { Start-Sleep -Milliseconds 5; continue }
      if ($recvLen -lt 20) { continue }
      $bytes = New-Object byte[] $recvLen
      [System.Runtime.InteropServices.Marshal]::Copy($packet, $bytes, 0, $recvLen)
      if (($bytes[0] -shr 4) -ne 4) { continue }
      $ihl = ($bytes[0] -band 0x0F) * 4
      if ($bytes.Length -lt $ihl + 20) { continue }
      if ($bytes[9] -ne 6) { continue }
      $srcPort = ($bytes[$ihl] -shl 8) -bor $bytes[$ihl + 1]
      $dstPort = ($bytes[$ihl + 2] -shl 8) -bor $bytes[$ihl + 3]
      $srcIp = "$($bytes[12]).$($bytes[13]).$($bytes[14]).$($bytes[15])"
      $dstIp = "$($bytes[16]).$($bytes[17]).$($bytes[18]).$($bytes[19])"
      $seq = [BitConverter]::ToUInt32($bytes, $ihl + 4)
      $dataOff = ($bytes[$ihl + 12] -shr 4) * 4
      $payloadStart = $ihl + $dataOff
      $payloadLen = $bytes.Length - $payloadStart
      if ($payloadLen -le 0) { continue }
      $hex = [BitConverter]::ToString($bytes, $payloadStart, $payloadLen).Replace('-', '')
      $line = ('@{0}|{1}|{2}:{3}>{4}:{5}|seq={6}|{7}' -f (Get-Date -Format 'HH:mm:ss.fff'), $sw.ElapsedMilliseconds, $srcIp, $srcPort, $dstIp, $dstPort, $seq, $hex)
      $bw.Write($line)
      $bw.Write([byte]10)
      $count++
      if (($sw.Elapsed.TotalSeconds - $last) -ge 5) {
        $last = $sw.Elapsed.TotalSeconds
        Log ('  ' + [int]$sw.Elapsed.TotalSeconds + 's packets=' + $count)
      }
    }
  }
  finally {
    $bw.Flush(); $bw.Close(); $fs.Close()
    [WD]::SniffClose($handle) | Out-Null
    [System.Runtime.InteropServices.Marshal]::FreeHGlobal($packet)
    [System.Runtime.InteropServices.Marshal]::FreeHGlobal($addr)
  }
  Log ('Done. packets=' + $count + ' -> ' + $Out)
}
catch {
  Log ('ERROR: ' + $_.Exception.Message)
  throw
}
