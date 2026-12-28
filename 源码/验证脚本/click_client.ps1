param([int]$X, [int]$Y, [string]$ProcName = '掌外')
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class ClientClick {
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
}
"@
$p = Get-Process -Name $ProcName -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero } | Select-Object -First 1
if (-not $p) { Write-Output 'NO_WINDOW'; exit 1 }
$h = $p.MainWindowHandle
$lp = [IntPtr](($Y -shl 16) -bor ($X -band 0xFFFF))
# WM_MOUSEMOVE=0x200, WM_LBUTTONDOWN=0x201, WM_LBUTTONUP=0x202
[ClientClick]::SendMessage($h, 0x200, [IntPtr]::Zero, $lp) | Out-Null
Start-Sleep -Milliseconds 60
[ClientClick]::SendMessage($h, 0x201, [IntPtr]1, $lp) | Out-Null
Start-Sleep -Milliseconds 90
[ClientClick]::SendMessage($h, 0x202, [IntPtr]::Zero, $lp) | Out-Null
Start-Sleep -Milliseconds 80
[ClientClick]::SendMessage($h, 0x2A3, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
Write-Output "sent click $X,$Y -> $($p.MainWindowHandle)"