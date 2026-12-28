$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$llvm = 'D:\Software\LLVM\bin'
$clang = Join-Path $llvm 'clang-cl.exe'
$link  = Join-Path $llvm 'lld-link.exe'
$wdkInc = 'D:\Software\WDK\wdk\c\Include\10.0.26100.0'
$wdfInc = 'D:\Software\WDK\wdk\c\Include\wdf\kmdf\1.15'
$sdkInc = 'D:\Software\WDK\sdkmeta\c\Include\10.0.26100.0'
$kmLib  = 'D:\Software\WDK\wdk\c\Lib\10.0.26100.0\km\x64'
$wdfLib = 'D:\Software\WDK\wdk\c\Lib\wdf\kmdf\x64\1.15'

$out = Join-Path $root 'dist'
$obj = Join-Path $root 'obj'
New-Item -ItemType Directory -Force -Path $out, $obj | Out-Null

$sources = @(
  (Join-Path $root 'common\clisrv.c'),
  (Join-Path $root 'common\connection.c'),
  (Join-Path $root 'sys\driver.c'),
  (Join-Path $root 'sys\device.c'),
  (Join-Path $root 'sys\client.c'),
  (Join-Path $root 'sys\queue.c')
)

$includes = @(
  "/I", (Join-Path $root 'common'),
  "/I", (Join-Path $root 'sys'),
  "/I", (Join-Path $wdkInc 'km'),
  "/I", (Join-Path $wdkInc 'km\crt'),
  "/I", (Join-Path $wdkInc 'shared'),
  "/I", $wdfInc,
  "/I", (Join-Path $sdkInc 'um'),
  "/I", (Join-Path $sdkInc 'shared'),
  "/I", (Join-Path $sdkInc 'ucrt')
)

$defs = @(
  '/D_KERNEL_MODE', '/D_AMD64_', '/DAMD64', '/D_WIN64', '/DWIN32', '/DUNICODE', '/D_UNICODE',
  '/DNTDDI_VERSION=0x0A00000C', '/D_WIN32_WINNT=0x0A00', '/DDBG=0',
  '/D_CRT_SECURE_NO_WARNINGS'
)

$cflags = @(
  '/nologo', '/c', '/kernel', '/std:c11', '/GS-', '/Zl', '/Oi', '/Gy', '/W3', '/WX-',
  '/Zm300', '/utf-8',
  '-Wno-unknown-pragmas', '-Wno-ignored-pragma-intrinsic', '-Wno-nonportable-include-path',
  '-Wno-ignored-pragma-optimize', '-Wno-unused-value', '-Wno-switch', '-Wno-unused-variable',
  '-Wno-unused-but-set-variable', '-Wno-unused-local-typedef', '-Wno-deprecated-declarations',
  '-Wno-missing-field-initializers', '-Wno-sign-compare', '-Wno-pointer-sign'
) + $defs + $includes

$objs = @()
foreach ($src in $sources) {
  $o = Join-Path $obj ([IO.Path]::GetFileNameWithoutExtension($src) + '.obj')
  Write-Host "[clang-cl] $src"
  & $clang @cflags "/Fo$o" $src
  if ($LASTEXITCODE -ne 0) { throw "compile failed: $src ($LASTEXITCODE)" }
  $objs += $o
}

$sys = Join-Path $out 'ZwAap.sys'
Write-Host "[lld-link] $sys"
& $link /nologo /machine:x64 /subsystem:native /entry:FxDriverEntry /nodefaultlib /opt:ref /opt:icf /out:$sys `
  @objs `
  (Join-Path $wdfLib 'wdfdriverentry.lib') `
  (Join-Path $wdfLib 'wdfldr.lib') `
  (Join-Path $kmLib 'ntoskrnl.lib') `
  (Join-Path $kmLib 'BufferOverflowK.lib')
if ($LASTEXITCODE -ne 0) { throw "link failed ($LASTEXITCODE)" }

# Generate the real INF (ASCII) from the template.
$inx = Join-Path $root 'ZwAap.inx'
$inf = Join-Path $out 'ZwAap.inf'
$text = (Get-Content -LiteralPath $inx -Raw) -replace '\$KMDFVERSION\$', '1.15'
[IO.File]::WriteAllText($inf, $text, [Text.Encoding]::ASCII)

Get-Item $sys, $inf | Select-Object FullName, Length, LastWriteTime