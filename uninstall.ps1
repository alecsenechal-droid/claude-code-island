<#
.SYNOPSIS
  Removes claude-code-island: its hooks from Claude Code, the running process, and its files.

.PARAMETER InstallDir    Default: ~\.claude-code-island
.PARAMETER SettingsPath  Default: ~\.claude\settings.json
.PARAMETER KeepConfig    Keep config.json (your preferences) in the install folder.
#>
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:USERPROFILE '.claude-code-island'),
    [string]$SettingsPath = (Join-Path $env:USERPROFILE '.claude\settings.json'),
    [switch]$KeepConfig
)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $InstallDir 'cci.exe'

if (Test-Path $exe) {
    & $exe uninstall-hooks --settings $SettingsPath
    try { & $exe quit | Out-Null } catch { }
    Start-Sleep -Milliseconds 800
} else {
    Write-Host "cci.exe not found in $InstallDir; skipping the settings cleanup."
    Write-Host "If hooks are still listed in $SettingsPath, remove the entries whose command ends with cci.exe."
}

if (Test-Path $InstallDir) {
    if ($KeepConfig) {
        Get-ChildItem -Path $InstallDir -Force | Where-Object { $_.Name -ne 'config.json' } | Remove-Item -Recurse -Force
    } else {
        Remove-Item -Recurse -Force $InstallDir
    }
    Write-Host "Removed $InstallDir"
}
Write-Host 'claude-code-island is uninstalled. You can re-enable the Claude notifications in Settings > System > Notifications.'
