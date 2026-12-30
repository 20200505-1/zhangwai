param(
  [int]$WaitPid = 0,
  [string]$Source = '',
  [string]$Target = '',
  [string]$WorkDir = '',
  [string]$LogPath = '',
  [string]$RestartExe = '',
  [switch]$NoRestart
)

$ErrorActionPreference = 'Stop'

function Write-UpdateLog([string]$message) {
  try {
    if (-not $LogPath) { return }
    $dir = Split-Path -Parent $LogPath
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    $line = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss.fff') + ' ' + $message
    Add-Content -LiteralPath $LogPath -Value $line -Encoding UTF8
  } catch { }
}

try {
  Write-UpdateLog ('updater start waitPid=' + $WaitPid + ' source=' + $Source + ' target=' + $Target)
  if ($WaitPid -gt 0) {
    $deadline = (Get-Date).AddSeconds(35)
    while ((Get-Date) -lt $deadline) {
      $proc = Get-Process -Id $WaitPid -ErrorAction SilentlyContinue
      if (-not $proc) { break }
      Start-Sleep -Milliseconds 250
    }
  }

  if (-not $Source -or -not (Test-Path -LiteralPath (Join-Path $Source '掌外.exe'))) {
    throw ('staged exe missing: ' + $Source)
  }
  if (-not $Target -or -not (Test-Path -LiteralPath $Target)) {
    throw ('target dir missing: ' + $Target)
  }
  if (-not $WorkDir) { throw 'work dir missing' }
  if (-not (Test-Path -LiteralPath $WorkDir)) { New-Item -ItemType Directory -Force -Path $WorkDir | Out-Null }

  $backup = Join-Path $WorkDir ('backup-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
  New-Item -ItemType Directory -Force -Path $backup | Out-Null

  # 备份旧程序文件；data 目录属于用户数据，不参与覆盖与备份还原
  $oldItems = Get-ChildItem -LiteralPath $Target -Force | Where-Object { $_.Name -ne 'data' }
  foreach ($item in $oldItems) {
    try { Copy-Item -LiteralPath $item.FullName -Destination $backup -Recurse -Force } catch { }
  }

  try {
    $newItems = Get-ChildItem -LiteralPath $Source -Force | Where-Object { $_.Name -ne 'data' }
    foreach ($item in $newItems) {
      Copy-Item -LiteralPath $item.FullName -Destination $Target -Recurse -Force
    }
    Write-UpdateLog 'copy ok'
  } catch {
    Write-UpdateLog ('copy failed: ' + $_.Exception.Message + '; restoring backup')
    try {
      $backupItems = Get-ChildItem -LiteralPath $backup -Force
      foreach ($item in $backupItems) {
        Copy-Item -LiteralPath $item.FullName -Destination $Target -Recurse -Force
      }
      Write-UpdateLog 'restore ok'
    } catch {
      Write-UpdateLog ('restore failed: ' + $_.Exception.Message)
    }
    throw
  }

  # 更新成功后清理旧安装包、半成品下载、旧解压目录、备份与待更新标记
  try {
    if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction SilentlyContinue }
    Get-ChildItem -LiteralPath $WorkDir -Force | ForEach-Object {
      if ($_.PSIsContainer) {
        if ($_.Name -like 'staging*' -or $_.Name -like 'backup-*') {
          Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue
        }
      } else {
        if ($_.Name -like '*.zip' -or $_.Name -like '*.7z' -or $_.Name -like '*.part' -or $_.Name -eq 'pending.json') {
          Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
        }
      }
    }
    Write-UpdateLog 'cleanup ok'
  } catch {
    Write-UpdateLog ('cleanup warn: ' + $_.Exception.Message)
  }

  Write-UpdateLog 'update applied ok'
  if (-not $NoRestart) {
    if ($RestartExe -and (Test-Path -LiteralPath $RestartExe)) {
      Start-Process -FilePath $RestartExe -WorkingDirectory (Split-Path -Parent $RestartExe)
      Write-UpdateLog 'restarted'
    } else {
      Write-UpdateLog ('restart exe missing: ' + $RestartExe)
    }
  }
  exit 0
} catch {
  Write-UpdateLog ('update failed: ' + $_.Exception.Message)
  if (-not $NoRestart -and $RestartExe -and (Test-Path -LiteralPath $RestartExe)) {
    try { Start-Process -FilePath $RestartExe -WorkingDirectory (Split-Path -Parent $RestartExe) } catch { }
  }
  exit 1
}