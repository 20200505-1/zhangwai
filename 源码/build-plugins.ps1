# 掌外 ZhangwaiHub - 插件构建脚本（v18.68：插件清单新增 keywords 供统一设备自动匹配）
# 用法：pwsh -NoProfile -File .\build-plugins.ps1
# 产物：
#   掌外\plugins-repo\plugins-index.json
#   掌外\plugins-repo\apple-airpods-<version>.zip（含 usbip-win2 按需依赖元数据）
#   掌外\plugins-repo\jbl-portable-<version>.zip（JBL 便携音响品牌插件）
#   掌外\plugins-repo\xiaodu-brand-<version>.zip（小度智能音箱品牌插件，按需安装）
#   掌外\plugins-repo\xiberia-brand-<version>.zip（西伯利亚 XIBERIA 品牌插件；标准版免驱 / X HUB / 旧版 7.1 按型号匹配）
# 说明：主程序 build.ps1 先编译出 掌外.exe；本脚本再编译 JBL / 小度 / 西伯利亚 插件 DLL 并打包插件。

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

# ---------- 2) stage 插件目录 ----------
$stageRoot = Join-Path $env:TEMP ('zw_plugin_stage_' + [Guid]::NewGuid().ToString('N'))
$stageApple = Join-Path $stageRoot 'apple-airpods'
$stageJbl = Join-Path $stageRoot 'jbl-portable'
$stageXiaodu = Join-Path $stageRoot 'xiaodu-brand'
$stageXiberia = Join-Path $stageRoot 'xiberia-brand'
New-Item -ItemType Directory -Force -Path $stageApple, $stageJbl, $stageXiaodu, $stageXiberia | Out-Null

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
$appleZipName = $appleMeta.id + '-' + $appleMeta.version + '.zip'
$jblZipName = $jblMeta.id + '-' + $jblMeta.version + '.zip'
$xdZipName = $xdMeta.id + '-' + $xdMeta.version + '.zip'
$xbZipName = $xbMeta.id + '-' + $xbMeta.version + '.zip'
$appleZip = Join-Path $repoDir $appleZipName
$jblZip = Join-Path $repoDir $jblZipName
$xdZip = Join-Path $repoDir $xdZipName
$xbZip = Join-Path $repoDir $xbZipName
New-PluginZip $stageApple $appleZip
New-PluginZip $stageJbl $jblZip
New-PluginZip $stageXiaodu $xdZip
New-PluginZip $stageXiberia $xbZip
Remove-Item -LiteralPath $stageRoot -Recurse -Force
# 清理旧版本插件包，避免离线仓库里残留过期 zip
Get-ChildItem -LiteralPath $repoDir -Filter '*.zip' | Where-Object { $_.Name -ne $appleZipName -and $_.Name -ne $jblZipName -and $_.Name -ne $xdZipName -and $_.Name -ne $xbZipName } | Remove-Item -Force -ErrorAction SilentlyContinue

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
$index = [ordered]@{
    version = 1
    plugins = @($appleEntry, $jblEntry, $xdEntry, $xbEntry)
}
$json = $index | ConvertTo-Json -Depth 8
[System.IO.File]::WriteAllText((Join-Path $repoDir 'plugins-index.json'), $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Host ('插件仓库已生成：' + $repoDir)
Get-ChildItem -LiteralPath $repoDir | Select-Object Name, Length | Format-Table -AutoSize | Out-String
