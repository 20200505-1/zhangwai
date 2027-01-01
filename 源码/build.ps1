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
$refs = @('System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Web.Extensions.dll', 'System.Security.dll') |
    ForEach-Object { '/r:' + (Join-Path $fw $_) }
# System.IO.Compression(.FileSystem) 在 GAC 中，不在 Framework 目录；供内置在线更新的 zip 校验/解压使用
foreach ($zipRefName in @('System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll')) {
    $zipRefPath = Join-Path $fw $zipRefName
    if (-not (Test-Path -LiteralPath $zipRefPath)) {
        $zipRefDir = Join-Path $env:WINDIR ('Microsoft.NET\assembly\GAC_MSIL\' + [IO.Path]::GetFileNameWithoutExtension($zipRefName))
        $zipRefDll = Get-ChildItem -LiteralPath $zipRefDir -Recurse -Filter $zipRefName -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\v4\.0_4\.0\.0\.0_' } | Select-Object -First 1
        if ($zipRefDll) { $zipRefPath = $zipRefDll.FullName }
    }
    if (-not (Test-Path -LiteralPath $zipRefPath)) { throw ('找不到程序集引用：' + $zipRefName) }
    $refs += '/r:' + $zipRefPath
}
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
# 在线更新替换脚本：内嵌到主程序，用户更新/重启安装时释放到 data\update 执行
$applyScriptAsset = Join-Path $src 'apply-update.ps1'
if (-not (Test-Path -LiteralPath $applyScriptAsset)) {
    throw '找不到在线更新脚本 源码\apply-update.ps1'
}
$cscArgs += ('/resource:' + $applyScriptAsset + ',PeripheralBattery.apply-update.ps1')
Write-Host ('已内嵌更新脚本：' + $applyScriptAsset)
# 信通院「全球网测」官方节点表：内嵌到主程序，在线匹配接口不可用时仍可自动选点测速
$caictNodesAsset = Join-Path $src 'caict-nodes.json'
if (Test-Path -LiteralPath $caictNodesAsset) {
    $cscArgs += ('/resource:' + $caictNodesAsset + ',PeripheralBattery.caict-nodes.json')
    Write-Host ('已内嵌信通院官方节点表：' + $caictNodesAsset)
} else {
    throw '找不到信通院官方节点表 源码\caict-nodes.json'
}
# 任务栏透明引擎 DLL 内嵌到主程序：即使发布包解压不完整或 DLL 被杀毒软件隔离，也能在运行时自动还原。
$taskbarDllAsset = Join-Path $src 'engine\ZweiTaskbarTap.dll'
if (-not (Test-Path -LiteralPath $taskbarDllAsset)) {
    $taskbarDllAsset = Join-Path $out 'engine\taskbar\ZweiTaskbarTap.dll'
}
if (Test-Path -LiteralPath $taskbarDllAsset) {
    $cscArgs += ('/resource:' + $taskbarDllAsset + ',PeripheralBattery.ZweiTaskbarTap.dll')
    Write-Host ('已内嵌任务栏引擎：' + $taskbarDllAsset)
} else {
    throw '找不到任务栏引擎 ZweiTaskbarTap.dll（源码\engine\ZweiTaskbarTap.dll 或 掌外\engine\taskbar\ZweiTaskbarTap.dll）'
}

# 单文件版运行时资源包：把随包引擎、兼容驱动程序、插件仓库（全部插件 zip + 索引）与索引压缩为一个 zip 内嵌到主程序；
# 插件本体不预装：用户只下载 掌外.exe 时，首次运行由 RuntimeBundle 自动释放所需运行时，插件市场默认全部未安装，
# 仅在识别到对应设备或用户手动点击「安装」时从 plugins-repo / 在线索引按需安装（避免把开发机已装插件打进发布包）。
Add-Type -AssemblyName System.IO.Compression.FileSystem
$bundleStage = Join-Path $src 'obj\runtime_bundle'
if (Test-Path -LiteralPath $bundleStage) { Remove-Item -LiteralPath $bundleStage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $bundleStage | Out-Null
foreach ($relDir in @('engine', 'CompatEngine', 'plugins-repo')) {
    $fromDir = Join-Path $out $relDir
    if (-not (Test-Path -LiteralPath $fromDir)) { throw ('单文件资源包缺少目录：' + $fromDir) }
    Copy-Item -LiteralPath $fromDir -Destination (Join-Path $bundleStage $relDir) -Recurse -Force
}
$bundlePluginsDir = Join-Path $bundleStage 'plugins'
New-Item -ItemType Directory -Force -Path $bundlePluginsDir | Out-Null
[System.IO.File]::WriteAllText((Join-Path $bundlePluginsDir '.bundled-empty'), 'Plugins are installed on demand from plugins-repo.', [System.Text.UTF8Encoding]::new($false))
foreach ($relFile in @('letmedrive-index.txt', 'compat-index-seed.txt', '使用说明.txt', '第三方开源声明.txt')) {
    $fromFile = Join-Path $out $relFile
    if (Test-Path -LiteralPath $fromFile) { Copy-Item -LiteralPath $fromFile -Destination (Join-Path $bundleStage $relFile) -Force }
}
$runtimeZip = Join-Path $src 'obj\runtime.zip'
if (Test-Path -LiteralPath $runtimeZip) { Remove-Item -LiteralPath $runtimeZip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory($bundleStage, $runtimeZip, [System.IO.Compression.CompressionLevel]::Optimal, $false, [System.Text.Encoding]::UTF8)
$cscArgs += ('/resource:' + $runtimeZip + ',PeripheralBattery.runtime.zip')
Write-Host ('已内嵌单文件运行时资源包：' + $runtimeZip + ' (' + [Math]::Round((Get-Item -LiteralPath $runtimeZip).Length / 1MB, 2) + ' MB)')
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
$outTaskbarDll = Join-Path $out 'engine\taskbar\ZweiTaskbarTap.dll'
if (-not (Test-Path -LiteralPath $outTaskbarDll)) {
    $assetDll = Join-Path $src 'engine\ZweiTaskbarTap.dll'
    if (Test-Path -LiteralPath $assetDll) {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $outTaskbarDll) | Out-Null
        Copy-Item -LiteralPath $assetDll -Destination $outTaskbarDll -Force
        Write-Host '已补全运行目录任务栏引擎：engine\taskbar\ZweiTaskbarTap.dll'
    }
}
if (-not (Test-Path -LiteralPath (Join-Path $out 'CompatEngine\headsetcontrol.exe'))) {
    Write-Host '提示：未找到 CompatEngine\headsetcontrol.exe，HeadsetControl 耳机电量兼容不可用。'
}
if (-not (Test-Path -LiteralPath (Join-Path $out 'CompatEngine\WirelessBattery.exe'))) {
    Write-Host '提示：未找到 CompatEngine\WirelessBattery.exe，多品牌扩展引擎不可用（内置驱动不受影响）。'
}
