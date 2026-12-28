param(
    [string]$Title = '掌外 ZhangwaiHub',
    [string]$Out = "$env:TEMP\ew_main.png"
)
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class ShotApi {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
"@
$p = Get-Process -Name '掌外' -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero } | Select-Object -First 1
if (-not $p) {
    $p = Get-Process -Name '掌外' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($p) {
        Start-Sleep -Milliseconds 600
        $p.Refresh()
    }
}
if (-not $p) { Write-Output 'NO_PROCESS'; exit 1 }
$h = $p.MainWindowHandle
if ($h -eq [IntPtr]::Zero) { Write-Output 'NO_WINDOW'; exit 1 }
# 不修改置顶属性，仅提到前景：HWND_TOP=0, SWP_NOMOVE|SWP_NOSIZE|SWP_NOACTIVATE
[ShotApi]::SetWindowPos($h, [IntPtr]::Zero, 0, 0, 0, 0, 2 -bor 1 -bor 0x10) | Out-Null
[ShotApi]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 600
$r = New-Object ShotApi+RECT
[ShotApi]::GetWindowRect($h, [ref]$r) | Out-Null
$w = $r.R - $r.L; $ht = $r.B - $r.T
$bmp = New-Object System.Drawing.Bitmap($w, $ht, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
# PW_RENDERFULLCONTENT = 2
$ok = [ShotApi]::PrintWindow($h, $hdc, 2)
$g.ReleaseHdc($hdc)
$g.Dispose()
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Output ("OK {0} {1}x{2} at {3},{4}" -f $ok, $w, $ht, $r.L, $r.T)