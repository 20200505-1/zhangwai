# 掌外 ZhangwaiHub - 插件构建脚本（v18.68：插件清单新增 keywords 供统一设备自动匹配）
# 用法：pwsh -NoProfile -File .\build-plugins.ps1
# 产物：
#   掌外\plugins-repo\plugins-index.json
#   掌外\plugins-repo\apple-airpods-<version>.zip（含 usbip-win2 按需依赖元数据）
#   掌外\plugins-repo\jbl-portable-<version>.zip（JBL 便携音响品牌插件）
#   掌外\plugins-repo\xiaodu-brand-<version>.zip（小度智能音箱品牌插件，按需安装）
#   掌外\plugins-repo\xiberia-brand-<version>.zip（西伯利亚 XIBERIA 品牌插件；标准版免驱 / X HUB / 旧版 7.1 按型号匹配）
#   掌外\plugins-repo\oppo-brand-<version>.zip（OPPO / OnePlus / realme / vivo / iQOO 耳机型号资料插件）
# 说明：主程序 build.ps1 先编译出 掌外.exe；本脚本再编译 JBL / 小度 / 西伯利亚 / OPPO 插件 DLL 并打包插件。

$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$root = Split-Path -Parent $src
$appDir = Join-Path $root '掌外'
$repoDir = Join-Path $appDir 'plugins-repo'
$mainExe = Join-Path $appDir '掌外.exe'
if (-not (Test-Path -LiteralPath $mainExe)) { throw ('请先运行 build.ps1 编译主程序：' + $mainExe) }
New-Item -ItemType Directory -Force -Path $repoDir | Out-Null

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path -LiteralPath $csc)) { throw '找不到 .NET Framework 4.x 的 csc.exe' }
$fw = Split-Path -Parent $csc
$winMeta = Join-Path $env:WINDIR 'System32\WinMetadata'

# ---------- 1) JBL 插件 DLL ----------
$jblSrc = Join-Path $src 'Plugins\JblFlip6'
$jblBin = Join-Path $jblSrc 'bin'
New-Item -ItemType Directory -Force -Path $jblBin | Out-Null
$jblDll = Join-Path $jblBin 'JblPlugin.dll'
$jblArgs = @(
    '/nologo', '/target:library', '/platform:anycpu', '/optimize+', '/utf8output', '/codepage:65001', '/define:WINRT_BLE',
    ('/out:' + $jblDll),
    ('/r:' + (Join-Path $fw 'System.dll')),
    ('/r:' + (Join-Path $fw 'System.Core.dll')),
    ('/r:' + (Join-Path $fw 'System.Drawing.dll')),
    ('/r:' + (Join-Path $fw 'System.Windows.Forms.dll')),
    ('/r:' + (Join-Path $fw 'System.Web.Extensions.dll')),
    ('/r:' + (Join-Path $fw 'System.Runtime.dll')),
    ('/r:' + (Join-Path $fw 'System.Runtime.InteropServices.WindowsRuntime.dll')),
    ('/r:' + (Join-Path $winMeta 'Windows.Foundation.winmd')),
    ('/r:' + (Join-Path $winMeta 'Windows.Devices.winmd')),
    ('/r:' + (Join-Path $winMeta 'Windows.Storage.winmd')),
    ('/r:' + $mainExe)
)
$jblArgs += Get-ChildItem -LiteralPath $jblSrc -Filter '*.cs' | ForEach-Object { $_.FullName }
& $csc @jblArgs
if ($LASTEXITCODE -ne 0) { throw ('JBL 插件编译失败，退出码 ' + $LASTEXITCODE) }
Write-Host ('JBL 插件编译成功：' + $jblDll + ' (' + (Get-Item -LiteralPath $jblDll).Length + ' bytes)')

# ---------- 1b) 小度品牌插件 DLL（v18.67：原主程序内置小度发现/资料/设置页迁入插件） ----------
$xdSrc = Join-Path $src 'Plugins\XiaoduSpeaker'
$xdBin = Join-Path $xdSrc 'bin'
New-Item -ItemType Directory -Force -Path $xdBin | Out-Null
$xdDll = Join-Path $xdBin 'XiaoduPlugin.dll'
$xdArgs = @(
    '/nologo', '/target:library', '/platform:anycpu', '/optimize+', '/utf8output', '/codepage:65001',
    ('/out:' + $xdDll),
    ('/r:' + (Join-Path $fw 'System.dll')),
    ('/r:' + (Join-Path $fw 'System.Core.dll')),
    ('/r:' + (Join-Path $fw 'System.Drawing.dll')),
    ('/r:' + (Join-Path $fw 'System.Windows.Forms.dll')),
    ('/r:' + (Join-Path $fw 'System.Web.Extensions.dll')),
    ('/r:' + (Join-Path $fw 'System.Xml.dll')),
    ('/r:' + $mainExe)
)
$xdArgs += Get-ChildItem -LiteralPath $xdSrc -Filter '*.cs' | ForEach-Object { $_.FullName }
& $csc @xdArgs
if ($LASTEXITCODE -ne 0) { throw ('小度品牌插件编译失败，退出码 ' + $LASTEXITCODE) }
Write-Host ('小度品牌插件编译成功：' + $xdDll + ' (' + (Get-Item -LiteralPath $xdDll).Length + ' bytes)')

# ---------- 1c) 西伯利亚 XIBERIA 品牌插件 DLL（v1.0.3：型号识别 + 官方驱动匹配 + 播放/麦克风控制） ----------
$xbSrc = Join-Path $src 'Plugins\Xiberia'
$xbBin = Join-Path $xbSrc 'bin'
New-Item -ItemType Directory -Force -Path $xbBin | Out-Null
$xbDll = Join-Path $xbBin 'XiberiaPlugin.dll'
$xbArgs = @(
    '/nologo', '/target:library', '/platform:anycpu', '/optimize+', '/utf8output', '/codepage:65001',
    ('/out:' + $xbDll),
    ('/r:' + (Join-Path $fw 'System.dll')),
    ('/r:' + (Join-Path $fw 'System.Core.dll')),
    ('/r:' + (Join-Path $fw 'System.Drawing.dll')),
    ('/r:' + (Join-Path $fw 'System.Windows.Forms.dll')),
    ('/r:' + (Join-Path $fw 'System.Web.Extensions.dll')),
    ('/r:' + $mainExe)
)
$xbArgs += Get-ChildItem -LiteralPath $xbSrc -Filter '*.cs' | ForEach-Object { $_.FullName }
& $csc @xbArgs
if ($LASTEXITCODE -ne 0) { throw ('西伯利亚品牌插件编译失败，退出码 ' + $LASTEXITCODE) }
Write-Host ('西伯利亚品牌插件编译成功：' + $xbDll + ' (' + (Get-Item -LiteralPath $xbDll).Length + ' bytes)')

# ---------- 1d) OPPO / vivo 耳机品牌资料插件 DLL（oppo-brand v1.0.0） ----------
$opSrc = Join-Path $src 'Plugins\OppoBrand'
$opBin = Join-Path $opSrc 'bin'
New-Item -ItemType Directory -Force -Path $opBin | Out-Null
$opDll = Join-Path $opBin 'OppoPlugin.dll'
$opArgs = @(
    '/nologo', '/target:library', '/platform:anycpu', '/optimize+', '/utf8output', '/codepage:65001',
    ('/out:' + $opDll),
    ('/r:' + (Join-Path $fw 'System.dll')),
    ('/r:' + (Join-Path $fw 'System.Core.dll')),
    ('/r:' + (Join-Path $fw 'System.Drawing.dll')),
    ('/r:' + (Join-Path $fw 'System.Windows.Forms.dll')),
    ('/r:' + (Join-Path $fw 'System.Web.Extensions.dll')),
    ('/r:' + $mainExe)
)
$opArgs += Get-ChildItem -LiteralPath $opSrc -Filter '*.cs' | ForEach-Object { $_.FullName }
& $csc @opArgs
if ($LASTEXITCODE -ne 0) { throw ('OPPO 品牌插件编译失败，退出码 ' + $LASTEXITCODE) }
Write-Host ('OPPO 品牌插件编译成功：' + $opDll + ' (' + (Get-Item -LiteralPath $opDll).Length + ' bytes)')

# ---------- 1e) HECATE 耳机/音响/鼠标品牌资料插件 DLL（hecate-brand v1.0.0） ----------
$hcSrc = Join-Path $src 'Plugins\HecateBrand'
$hcBin = Join-Path $hcSrc 'bin'
New-Item -ItemType Directory -Force -Path $hcBin | Out-Null
$hcDll = Join-Path $hcBin 'HecatePlugin.dll'
$hcArgs = @(
    '/nologo', '/target:library', '/platform:anycpu', '/optimize+', '/utf8output', '/codepage:65001',
    ('/out:' + $hcDll),
    ('/r:' + (Join-Path $fw 'System.dll')),
    ('/r:' + (Join-Path $fw 'System.Core.dll')),
    ('/r:' + (Join-Path $fw 'System.Drawing.dll')),
    ('/r:' + (Join-Path $fw 'System.Windows.Forms.dll')),
    ('/r:' + (Join-Path $fw 'System.Web.Extensions.dll')),
    ('/r:' + $mainExe)
)
$hcArgs += Get-ChildItem -LiteralPath $hcSrc -Filter '*.cs' | ForEach-Object { $_.FullName }
$hcArgs += (Join-Path $src 'Plugins\Shared\BrandCatalogShared.cs')
& $csc @hcArgs
if ($LASTEXITCODE -ne 0) { throw ('HECATE 品牌插件编译失败，退出码 ' + $LASTEXITCODE) }
Write-Host ('HECATE 品牌插件编译成功：' + $hcDll + ' (' + (Get-Item -LiteralPath $hcDll).Length + ' bytes)')

# ---------- 1f) 小米 / REDMI 耳机品牌资料插件 DLL（xiaomi-brand v1.0.0） ----------
$xmSrc = Join-Path $src 'Plugins\XiaomiBrand'
$xmBin = Join-Path $xmSrc 'bin'
New-Item -ItemType Directory -Force -Path $xmBin | Out-Null
$xmDll = Join-Path $xmBin 'XiaomiPlugin.dll'
$xmArgs = @(
    '/nologo', '/target:library', '/platform:anycpu', '/optimize+', '/utf8output', '/codepage:65001',
    ('/out:' + $xmDll),
    ('/r:' + (Join-Path $fw 'System.dll')),
    ('/r:' + (Join-Path $fw 'System.Core.dll')),
    ('/r:' + (Join-Path $fw 'System.Drawing.dll')),
    ('/r:' + (Join-Path $fw 'System.Windows.Forms.dll')),
    ('/r:' + (Join-Path $fw 'System.Web.Extensions.dll')),
    ('/r:' + $mainExe)
)
$xmArgs += Get-ChildItem -LiteralPath $xmSrc -Filter '*.cs' | ForEach-Object { $_.FullName }
$xmArgs += (Join-Path $src 'Plugins\Shared\BrandCatalogShared.cs')
& $csc @xmArgs
if ($LASTEXITCODE -ne 0) { throw ('小米品牌插件编译失败，退出码 ' + $LASTEXITCODE) }
Write-Host ('小米品牌插件编译成功：' + $xmDll + ' (' + (Get-Item -LiteralPath $xmDll).Length + ' bytes)')

# ---------- 1g) 游戏手柄 / 游戏外设驱动与信息插件 DLL（gamepad-hub v1.0.0） ----------
$gpSrc = Join-Path $src 'Plugins\GamepadHub'
$gpBin = Join-Path $gpSrc 'bin'
New-Item -ItemType Directory -Force -Path $gpBin | Out-Null
$gpDll = Join-Path $gpBin 'GamepadPlugin.dll'
$gpArgs = @(
    '/nologo', '/target:library', '/platform:anycpu', '/optimize+', '/utf8output', '/codepage:65001',
    ('/out:' + $gpDll),
    ('/r:' + (Join-Path $fw 'System.dll')),
    ('/r:' + (Join-Path $fw 'System.Core.dll')),
    ('/r:' + (Join-Path $fw 'System.Drawing.dll')),
    ('/r:' + (Join-Path $fw 'System.Windows.Forms.dll')),
    ('/r:' + (Join-Path $fw 'System.Web.Extensions.dll')),
    ('/r:' + (Join-Path $fw 'System.Xml.dll')),
    ('/r:' + $mainExe)
)
$gpArgs += Get-ChildItem -LiteralPath $gpSrc -Filter '*.cs' | ForEach-Object { $_.FullName }
$gpArgs += (Join-Path $src 'Plugins\Shared\BrandCatalogShared.cs')
$gpArgs += (Join-Path $src 'Plugins\Shared\DriverLinksShared.cs')
& $csc @gpArgs
if ($LASTEXITCODE -ne 0) { throw ('游戏手柄插件编译失败，退出码 ' + $LASTEXITCODE) }
Write-Host ('游戏手柄插件编译成功：' + $gpDll + ' (' + (Get-Item -LiteralPath $gpDll).Length + ' bytes)')

# ---------- 2) stage 插件目录 ----------
$stageRoot = Join-Path $env:TEMP ('zw_plugin_stage_' + [Guid]::NewGuid().ToString('N'))
$stageApple = Join-Path $stageRoot 'apple-airpods'
$stageJbl = Join-Path $stageRoot 'jbl-portable'
$stageXiaodu = Join-Path $stageRoot 'xiaodu-brand'
$stageXiberia = Join-Path $stageRoot 'xiberia-brand'
$stageOppo = Join-Path $stageRoot 'oppo-brand'
$stageHecate = Join-Path $stageRoot 'hecate-brand'
$stageXiaomi = Join-Path $stageRoot 'xiaomi-brand'
$stageGamepad = Join-Path $stageRoot 'gamepad-hub'
New-Item -ItemType Directory -Force -Path $stageApple, $stageJbl, $stageXiaodu, $stageXiberia, $stageOppo, $stageHecate, $stageXiaomi, $stageGamepad | Out-Null

# Apple：v18.38 起把自研直连引擎（zw-airpods-engine.exe + 许可/NOTICE）作为 apple-airpods 插件打包，
# 由掌外识别到 AirPods 后按需下载安装到 plugins\apple-airpods，不再随基础包放在 掌外\AirPodsEngine。
$engineSrc = Join-Path $src 'AirPodsEngine\dist\AirPodsEngine'
$engineExe = Join-Path $engineSrc 'zw-airpods-engine.exe'
if (-not (Test-Path -LiteralPath $engineExe)) {
    throw '找不到 zw-airpods-engine.exe，请先运行 源码\AirPodsEngine\build.ps1 编译直连引擎'
}
Get-ChildItem -LiteralPath $engineSrc -Filter 'zw-airpods-engine*' -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'zw-airpods-engine.exe' } | Remove-Item -Force
Get-ChildItem -LiteralPath $engineSrc -Filter 'AirPodsNative.dll' -ErrorAction SilentlyContinue | Remove-Item -Force
Get-ChildItem -LiteralPath $engineSrc -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $stageApple $_.Name) -Force }
Copy-Item -LiteralPath (Join-Path $src 'Plugins\AppleAirPods\plugin.json') -Destination (Join-Path $stageApple 'plugin.json') -Force

# JBL：插件 DLL + 清单
Copy-Item -LiteralPath $jblDll -Destination (Join-Path $stageJbl 'JblPlugin.dll') -Force
Copy-Item -LiteralPath (Join-Path $jblSrc 'plugin.json') -Destination (Join-Path $stageJbl 'plugin.json') -Force

# 小度：插件 DLL + 清单
Copy-Item -LiteralPath $xdDll -Destination (Join-Path $stageXiaodu 'XiaoduPlugin.dll') -Force
Copy-Item -LiteralPath (Join-Path $xdSrc 'plugin.json') -Destination (Join-Path $stageXiaodu 'plugin.json') -Force

# 西伯利亚：插件 DLL + 清单（官方 X HUB 安装包由插件/主程序按需从官网下载，不随插件包分发）
Copy-Item -LiteralPath $xbDll -Destination (Join-Path $stageXiberia 'XiberiaPlugin.dll') -Force
Copy-Item -LiteralPath (Join-Path $xbSrc 'plugin.json') -Destination (Join-Path $stageXiberia 'plugin.json') -Force

# OPPO / vivo：插件 DLL + 清单 + 开源项目声明与 GPL-3.0 许可文本
Copy-Item -LiteralPath $opDll -Destination (Join-Path $stageOppo 'OppoPlugin.dll') -Force
Copy-Item -LiteralPath (Join-Path $opSrc 'plugin.json') -Destination (Join-Path $stageOppo 'plugin.json') -Force
Copy-Item -LiteralPath (Join-Path $opSrc 'NOTICE.txt') -Destination (Join-Path $stageOppo 'NOTICE.txt') -Force
Copy-Item -LiteralPath (Join-Path $opSrc 'LICENSE-GPL-3.0.txt') -Destination (Join-Path $stageOppo 'LICENSE-GPL-3.0.txt') -Force

# HECATE：插件 DLL + 清单 + 资料来源说明（不含官方驱动安装包，不静默安装驱动）
Copy-Item -LiteralPath $hcDll -Destination (Join-Path $stageHecate 'HecatePlugin.dll') -Force
Copy-Item -LiteralPath (Join-Path $hcSrc 'plugin.json') -Destination (Join-Path $stageHecate 'plugin.json') -Force
Copy-Item -LiteralPath (Join-Path $hcSrc 'NOTICE.txt') -Destination (Join-Path $stageHecate 'NOTICE.txt') -Force

# 小米 / REDMI：插件 DLL + 清单 + 资料来源说明（不含官方 App / 驱动）
Copy-Item -LiteralPath $xmDll -Destination (Join-Path $stageXiaomi 'XiaomiPlugin.dll') -Force
Copy-Item -LiteralPath (Join-Path $xmSrc 'plugin.json') -Destination (Join-Path $stageXiaomi 'plugin.json') -Force
Copy-Item -LiteralPath (Join-Path $xmSrc 'NOTICE.txt') -Destination (Join-Path $stageXiaomi 'NOTICE.txt') -Force

# 游戏手柄 / 游戏外设：插件 DLL + 清单 + 数据来源说明（不含驱动安装包，不静默安装驱动）
Copy-Item -LiteralPath $gpDll -Destination (Join-Path $stageGamepad 'GamepadPlugin.dll') -Force
Copy-Item -LiteralPath (Join-Path $gpSrc 'plugin.json') -Destination (Join-Path $stageGamepad 'plugin.json') -Force
Copy-Item -LiteralPath (Join-Path $gpSrc 'NOTICE.txt') -Destination (Join-Path $stageGamepad 'NOTICE.txt') -Force

# ---------- 3) 打包 zip ----------
Add-Type -AssemblyName System.IO.Compression.FileSystem
function New-PluginZip([string]$stageDir, [string]$zipPath) {
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)
}
$appleMeta = Get-Content -Raw -LiteralPath (Join-Path $src 'Plugins\AppleAirPods\plugin.json') -Encoding UTF8 | ConvertFrom-Json
$jblMeta = Get-Content -Raw -LiteralPath (Join-Path $jblSrc 'plugin.json') -Encoding UTF8 | ConvertFrom-Json
$xdMeta = Get-Content -Raw -LiteralPath (Join-Path $xdSrc 'plugin.json') -Encoding UTF8 | ConvertFrom-Json
$xbMeta = Get-Content -Raw -LiteralPath (Join-Path $xbSrc 'plugin.json') -Encoding UTF8 | ConvertFrom-Json
$opMeta = Get-Content -Raw -LiteralPath (Join-Path $opSrc 'plugin.json') -Encoding UTF8 | ConvertFrom-Json
$hcMeta = Get-Content -Raw -LiteralPath (Join-Path $hcSrc 'plugin.json') -Encoding UTF8 | ConvertFrom-Json
$xmMeta = Get-Content -Raw -LiteralPath (Join-Path $xmSrc 'plugin.json') -Encoding UTF8 | ConvertFrom-Json
$gpMeta = Get-Content -Raw -LiteralPath (Join-Path $gpSrc 'plugin.json') -Encoding UTF8 | ConvertFrom-Json
$appleZipName = $appleMeta.id + '-' + $appleMeta.version + '.zip'
$jblZipName = $jblMeta.id + '-' + $jblMeta.version + '.zip'
$xdZipName = $xdMeta.id + '-' + $xdMeta.version + '.zip'
$xbZipName = $xbMeta.id + '-' + $xbMeta.version + '.zip'
$opZipName = $opMeta.id + '-' + $opMeta.version + '.zip'
$hcZipName = $hcMeta.id + '-' + $hcMeta.version + '.zip'
$xmZipName = $xmMeta.id + '-' + $xmMeta.version + '.zip'
$gpZipName = $gpMeta.id + '-' + $gpMeta.version + '.zip'
$appleZip = Join-Path $repoDir $appleZipName
$jblZip = Join-Path $repoDir $jblZipName
$xdZip = Join-Path $repoDir $xdZipName
$xbZip = Join-Path $repoDir $xbZipName
$opZip = Join-Path $repoDir $opZipName
$hcZip = Join-Path $repoDir $hcZipName
$xmZip = Join-Path $repoDir $xmZipName
$gpZip = Join-Path $repoDir $gpZipName
New-PluginZip $stageApple $appleZip
New-PluginZip $stageJbl $jblZip
New-PluginZip $stageXiaodu $xdZip
New-PluginZip $stageXiberia $xbZip
New-PluginZip $stageOppo $opZip
New-PluginZip $stageHecate $hcZip
New-PluginZip $stageXiaomi $xmZip
New-PluginZip $stageGamepad $gpZip
Remove-Item -LiteralPath $stageRoot -Recurse -Force
# 清理旧版本插件包，避免离线仓库里残留过期 zip
Get-ChildItem -LiteralPath $repoDir -Filter '*.zip' | Where-Object { $_.Name -ne $appleZipName -and $_.Name -ne $jblZipName -and $_.Name -ne $xdZipName -and $_.Name -ne $xbZipName -and $_.Name -ne $opZipName -and $_.Name -ne $hcZipName -and $_.Name -ne $xmZipName -and $_.Name -ne $gpZipName } | Remove-Item -Force -ErrorAction SilentlyContinue

# ---------- 4) 生成 plugins-index.json ----------
function Get-Sha256([string]$path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $fs = [System.IO.File]::OpenRead($path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($fs)) -replace '-', '').ToLowerInvariant() }
    finally { $fs.Dispose(); $sha.Dispose() }
}

$appleEntry = [ordered]@{
    id = $appleMeta.id; name = $appleMeta.name; version = $appleMeta.version; vendor = $appleMeta.vendor
    description = $appleMeta.description; devices = @($appleMeta.devices)
    package = $appleZipName; url = ''
    sha256 = (Get-Sha256 $appleZip); size = (Get-Item -LiteralPath $appleZip).Length
    entryExe = $appleMeta.entryExe
}
if ($appleMeta.PSObject.Properties['dependencies']) {
    $appleEntry.dependencies = @($appleMeta.dependencies)
}
if ($appleMeta.PSObject.Properties['keywords']) { $appleEntry.keywords = @($appleMeta.keywords) }
$jblEntry = [ordered]@{
    id = $jblMeta.id; name = $jblMeta.name; version = $jblMeta.version; vendor = $jblMeta.vendor
    description = $jblMeta.description; devices = @($jblMeta.devices)
    package = $jblZipName; url = ''
    sha256 = (Get-Sha256 $jblZip); size = (Get-Item -LiteralPath $jblZip).Length
    assembly = $jblMeta.assembly; entryType = $jblMeta.entryType
}
if ($jblMeta.PSObject.Properties['dependencies']) {
    $jblEntry.dependencies = @($jblMeta.dependencies)
}
if ($jblMeta.PSObject.Properties['keywords']) { $jblEntry.keywords = @($jblMeta.keywords) }
$xdEntry = [ordered]@{
    id = $xdMeta.id; name = $xdMeta.name; version = $xdMeta.version; vendor = $xdMeta.vendor
    description = $xdMeta.description; devices = @($xdMeta.devices)
    package = $xdZipName; url = ''
    sha256 = (Get-Sha256 $xdZip); size = (Get-Item -LiteralPath $xdZip).Length
    assembly = $xdMeta.assembly; entryType = $xdMeta.entryType
}
if ($xdMeta.PSObject.Properties['keywords']) { $xdEntry.keywords = @($xdMeta.keywords) }
$xbEntry = [ordered]@{
    id = $xbMeta.id; name = $xbMeta.name; version = $xbMeta.version; vendor = $xbMeta.vendor
    description = $xbMeta.description; devices = @($xbMeta.devices)
    package = $xbZipName; url = ''
    sha256 = (Get-Sha256 $xbZip); size = (Get-Item -LiteralPath $xbZip).Length
    assembly = $xbMeta.assembly; entryType = $xbMeta.entryType
}
if ($xbMeta.PSObject.Properties['dependencies']) {
    $xbEntry.dependencies = @($xbMeta.dependencies)
}
if ($xbMeta.PSObject.Properties['keywords']) { $xbEntry.keywords = @($xbMeta.keywords) }
$opEntry = [ordered]@{
    id = $opMeta.id; name = $opMeta.name; version = $opMeta.version; vendor = $opMeta.vendor
    description = $opMeta.description; devices = @($opMeta.devices)
    package = $opZipName; url = ''
    sha256 = (Get-Sha256 $opZip); size = (Get-Item -LiteralPath $opZip).Length
    assembly = $opMeta.assembly; entryType = $opMeta.entryType
}
if ($opMeta.PSObject.Properties['dependencies']) {
    $opEntry.dependencies = @($opMeta.dependencies)
}
if ($opMeta.PSObject.Properties['keywords']) { $opEntry.keywords = @($opMeta.keywords) }
$hcEntry = [ordered]@{
    id = $hcMeta.id; name = $hcMeta.name; version = $hcMeta.version; vendor = $hcMeta.vendor
    description = $hcMeta.description; devices = @($hcMeta.devices)
    package = $hcZipName; url = ''
    sha256 = (Get-Sha256 $hcZip); size = (Get-Item -LiteralPath $hcZip).Length
    assembly = $hcMeta.assembly; entryType = $hcMeta.entryType
}
if ($hcMeta.PSObject.Properties['keywords']) { $hcEntry.keywords = @($hcMeta.keywords) }
$xmEntry = [ordered]@{
    id = $xmMeta.id; name = $xmMeta.name; version = $xmMeta.version; vendor = $xmMeta.vendor
    description = $xmMeta.description; devices = @($xmMeta.devices)
    package = $xmZipName; url = ''
    sha256 = (Get-Sha256 $xmZip); size = (Get-Item -LiteralPath $xmZip).Length
    assembly = $xmMeta.assembly; entryType = $xmMeta.entryType
}
if ($xmMeta.PSObject.Properties['keywords']) { $xmEntry.keywords = @($xmMeta.keywords) }
$gpEntry = [ordered]@{
    id = $gpMeta.id; name = $gpMeta.name; version = $gpMeta.version; vendor = $gpMeta.vendor
    description = $gpMeta.description; devices = @($gpMeta.devices)
    package = $gpZipName; url = ''
    sha256 = (Get-Sha256 $gpZip); size = (Get-Item -LiteralPath $gpZip).Length
    assembly = $gpMeta.assembly; entryType = $gpMeta.entryType
}
if ($gpMeta.PSObject.Properties['keywords']) { $gpEntry.keywords = @($gpMeta.keywords) }
$index = [ordered]@{
    version = 1
    plugins = @($appleEntry, $jblEntry, $xdEntry, $xbEntry, $opEntry, $hcEntry, $xmEntry, $gpEntry)
}
$json = $index | ConvertTo-Json -Depth 8
[System.IO.File]::WriteAllText((Join-Path $repoDir 'plugins-index.json'), $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Host ('插件仓库已生成：' + $repoDir)
Get-ChildItem -LiteralPath $repoDir | Select-Object Name, Length | Format-Table -AutoSize | Out-String
