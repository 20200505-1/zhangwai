# 掌外 ZhangwaiHub - 构建脚本
# 用法：在本目录打开 PowerShell 7 / Windows PowerShell，执行  .\build.ps1
# 依赖：Windows 自带的 .NET Framework 4.x 编译器 csc.exe（无需安装 Visual Studio 或 SDK）

$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$out = Join-Path (Split-Path -Parent $src) '掌外'
New-Item -ItemType Directory -Force -Path $out | Out-Null

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $csc)) { throw '找不到 .NET Framework 4.x 的 csc.exe' }

$fw = Split-Path -Parent $csc
$refs = @('System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Web.Extensions.dll',
    'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll') |
    ForEach-Object { '/r:' + (Join-Path $fw $_) }
$files = Get-ChildItem -LiteralPath $src -Filter *.cs | ForEach-Object { $_.FullName }

$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/utf8output', '/codepage:65001',
    ('/out:' + (Join-Path $out '掌外.exe')),
    ('/win32manifest:' + (Join-Path $src 'app.manifest'))
)
# JBL 蓝牙 LE 广播读取（移植自 Rateur/sumi）使用 Windows 自带的 WinRT 元数据，无需安装 Windows SDK。
$winMeta = Join-Path $env:WINDIR 'System32\WinMetadata'
$winrtRefs = @(
    (Join-Path $fw 'System.Runtime.dll'),
    (Join-Path $fw 'System.Runtime.InteropServices.WindowsRuntime.dll'),
    (Join-Path $winMeta 'Windows.Foundation.winmd'),
    (Join-Path $winMeta 'Windows.Devices.winmd'),
    (Join-Path $winMeta 'Windows.Storage.winmd')
)
$winrtReady = $true
foreach ($r in $winrtRefs) { if (-not (Test-Path -LiteralPath $r)) { $winrtReady = $false } }
if ($winrtReady) {
    $cscArgs += '/define:WINRT_BLE'
    $cscArgs += $winrtRefs | ForEach-Object { '/r:' + $_ }
    # v18.44.6：任务栏播放状态读取 Windows 媒体会话（SMTC），同样使用系统自带 WinMetadata
    $mediaWinMd = Join-Path $winMeta 'Windows.Media.winmd'
    if (Test-Path -LiteralPath $mediaWinMd) {
        $cscArgs += '/define:WINRT_MEDIA'
        $cscArgs += '/r:' + $mediaWinMd
    } else {
        Write-Host '提示：未找到 Windows.Media WinRT 元数据，任务栏播放状态将只显示桌面歌词开启提示（不读取曲目）。'
    }
} else {
    Write-Host '提示：未找到 WinRT 元数据，将不启用 JBL 蓝牙 LE 广播读取（退回旧版读取路径）。'
}
# v18.44.6：读取桌面歌词窗口当前歌词行（UI Automation，.NET Framework 4 自带程序集）
$uiaFiles = @()
foreach ($uiaName in @('UIAutomationClient', 'UIAutomationTypes', 'WindowsBase')) {
    $uiaDir = Join-Path $env:WINDIR ('Microsoft.NET\assembly\GAC_MSIL\' + $uiaName)
    $uiaDll = Get-ChildItem -LiteralPath $uiaDir -Recurse -Filter ($uiaName + '.dll') -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\v4\.0_4\.0\.0\.0_' } | Select-Object -First 1
    if ($uiaDll) { $uiaFiles += $uiaDll.FullName }
}
if ($uiaFiles.Count -eq 3) {
    $cscArgs += '/define:UIA_LYRICS'
    $cscArgs += $uiaFiles | ForEach-Object { '/r:' + $_ }
} else {
    Write-Host '提示：未找到 UI Automation 程序集，任务栏播放状态将不读取桌面歌词行文本。'
}
if (Test-Path -LiteralPath (Join-Path $src 'app.ico')) {
    $cscArgs += ('/win32icon:' + (Join-Path $src 'app.ico'))
    $cscArgs += ('/resource:' + (Join-Path $src 'app.ico') + ',PeripheralBattery.app.ico')
}
if (Test-Path -LiteralPath (Join-Path $src 'app_logo.png')) {
    $cscArgs += ('/resource:' + (Join-Path $src 'app_logo.png') + ',PeripheralBattery.app_logo.png')
}
if (Test-Path -LiteralPath (Join-Path $src 'donate_wechat.png')) {
    $cscArgs += ('/resource:' + (Join-Path $src 'donate_wechat.png') + ',PeripheralBattery.donate_wechat.png')
}
if (Test-Path -LiteralPath (Join-Path $src 'donate_alipay.png')) {
    $cscArgs += ('/resource:' + (Join-Path $src 'donate_alipay.png') + ',PeripheralBattery.donate_alipay.png')
}
$cscArgs += $refs
$cscArgs += $files

$cscOutput = & $csc @cscArgs 2>&1
$cscOutput | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0) { throw ('编译失败，退出码 ' + $LASTEXITCODE) }

Write-Host ('编译成功：' + (Join-Path $out '掌外.exe'))
$compatSeed = Join-Path $src 'compat-index-seed.txt'
if (Test-Path -LiteralPath $compatSeed) {
    Copy-Item -LiteralPath $compatSeed -Destination (Join-Path $out 'compat-index-seed.txt') -Force
    Write-Host '已同步兼容型号索引（BatteryHub / HeadsetControl）：compat-index-seed.txt'
}
if (-not (Test-Path -LiteralPath (Join-Path $out 'CompatEngine\headsetcontrol.exe'))) {
    Write-Host '提示：未找到 CompatEngine\headsetcontrol.exe，HeadsetControl 耳机电量兼容不可用。'
}
if (-not (Test-Path -LiteralPath (Join-Path $out 'CompatEngine\WirelessBattery.exe'))) {
    Write-Host '提示：未找到 CompatEngine\WirelessBattery.exe，多品牌扩展引擎不可用（内置驱动不受影响）。'
}
