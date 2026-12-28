# 掌外 AirPods 直连引擎构建脚本（工具链固定在 D:\Software\Rust）
# 产物：源码\AirPodsEngine\dist\AirPodsEngine\zw-airpods-engine.exe（由 build-plugins.ps1 打进 apple-airpods 插件包）
$ErrorActionPreference = 'Stop'
$root = 'D:\Software\Rust'
$env:RUSTUP_HOME = Join-Path $root 'rustup'
$env:CARGO_HOME = Join-Path $root 'cargo'
$env:CARGO_TARGET_DIR = Join-Path $root 'target\airpods-engine'
$env:Path = (Join-Path $root 'cargo\bin') + ';' + (Join-Path $root 'w64devkit\bin') + ';' + $env:Path

$cargo = Join-Path $root 'cargo\bin\cargo.exe'
$src = $PSScriptRoot
$appOut = Join-Path $src 'dist\AirPodsEngine'
New-Item -ItemType Directory -Force -Path $appOut | Out-Null

Set-Location -LiteralPath $src
& $cargo test --workspace
if ($LASTEXITCODE -ne 0) { throw 'Rust 单元测试失败' }
& $cargo build --release
if ($LASTEXITCODE -ne 0) { throw 'Rust 发布版编译失败' }

# v18.38 起控制核心是独立 GUI 子系统 exe（无控制台），作为 apple-airpods 插件包内容分发
$exeName = 'zw-airpods-engine.exe'
$exe = Join-Path $env:CARGO_TARGET_DIR ('release\' + $exeName)
if (-not (Test-Path -LiteralPath $exe)) { throw ('未找到引擎产物：' + $exe) }
Get-ChildItem -LiteralPath $appOut -Filter 'AirPodsNative.dll' -ErrorAction SilentlyContinue | Remove-Item -Force
Get-ChildItem -LiteralPath $appOut -Filter '*.pdb' -ErrorAction SilentlyContinue | Remove-Item -Force
$dst = Join-Path $appOut $exeName
Copy-Item -LiteralPath $exe -Destination $dst -Force
Write-Host ('已更新：' + $dst + ' (' + (Get-Item -LiteralPath $dst).Length + ' B)')