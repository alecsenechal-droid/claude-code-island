<#
.SYNOPSIS
  Installs claude-code-island: builds it from source on your machine and registers its hooks in Claude Code.

.DESCRIPTION
  One line, no admin rights, nothing to download except this repository's source:

      irm https://raw.githubusercontent.com/alecsenechal-droid/claude-code-island/main/install.ps1 | iex

  What it does, in order:
    1. Downloads the repository source (or uses the local checkout it is run from).
    2. Compiles it with the C# compiler that ships with Windows (csc.exe) into ~\.claude-code-island.
    3. Backs up ~\.claude\settings.json, then adds the island's hooks (cci.exe install-hooks).
    4. Plays a short demo so you can see it work.

  It never touches anything outside ~\.claude-code-island and ~\.claude\settings.json.

.PARAMETER Repo        GitHub "owner/name" to download. Default: alecsenechal-droid/claude-code-island
.PARAMETER Ref         Branch or tag to download. Default: main
.PARAMETER InstallDir  Where to put cci.exe. Default: ~\.claude-code-island
.PARAMETER SettingsPath  Claude Code settings file to edit. Default: ~\.claude\settings.json
.PARAMETER NoHooks     Build only; do not edit Claude Code settings.
.PARAMETER NoDemo      Do not play the demo at the end.

.EXAMPLE
  & ([scriptblock]::Create((irm https://raw.githubusercontent.com/alecsenechal-droid/claude-code-island/main/install.ps1))) -NoDemo
#>
[CmdletBinding()]
param(
    [string]$Repo = 'alecsenechal-droid/claude-code-island',
    [string]$Ref = 'main',
    [string]$InstallDir = (Join-Path $env:USERPROFILE '.claude-code-island'),
    [string]$SettingsPath = (Join-Path $env:USERPROFILE '.claude\settings.json'),
    [switch]$NoHooks,
    [switch]$NoDemo
)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

function Write-Step([string]$text) { Write-Host "==> $text" -ForegroundColor Cyan }

# --- 1. find the source: a local checkout, or a fresh download --------------------------------
$tmp = $null
$source = $null
if ($PSScriptRoot -and (Test-Path (Join-Path $PSScriptRoot 'src\Program.cs'))) {
    $source = $PSScriptRoot
    Write-Step "Using the local checkout at $source"
} else {
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('cci-install-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path $tmp | Out-Null
    $zip = Join-Path $tmp 'source.zip'
    $url = "https://github.com/$Repo/archive/$Ref.zip"
    Write-Step "Downloading $url"
    Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
    Expand-Archive -Path $zip -DestinationPath $tmp -Force
    $source = (Get-ChildItem -Path $tmp -Directory | Select-Object -First 1).FullName
    if (-not (Test-Path (Join-Path $source 'src\Program.cs'))) { throw "The downloaded archive does not look like claude-code-island ($source)." }
}

try {
    # --- 2. stop a running island so its files can be replaced ------------------------------
    $old = Join-Path $InstallDir 'cci.exe'
    if (Test-Path $old) {
        Write-Step 'Stopping the running island'
        try { & $old quit | Out-Null } catch { }
        Start-Sleep -Milliseconds 800
    }

    # --- 3. build -----------------------------------------------------------------------------
    Write-Step "Building into $InstallDir"
    & (Join-Path $source 'build.ps1') -OutDir $InstallDir | ForEach-Object { Write-Host "    $_" }
    $exe = Join-Path $InstallDir 'cci.exe'
    if (-not (Test-Path $exe)) { throw 'The build finished but cci.exe is missing.' }

    Copy-Item -Path (Join-Path $source 'uninstall.ps1') -Destination $InstallDir -Force

    # --- 4. hooks ------------------------------------------------------------------------------
    if (-not $NoHooks) {
        Write-Step 'Registering the hooks in Claude Code'
        & $exe install-hooks --settings $SettingsPath
        if ($LASTEXITCODE -ne 0) { throw 'Could not edit the Claude Code settings (see the message above). Nothing was changed.' }
    }

    # --- 5. demo ------------------------------------------------------------------------------
    if (-not $NoDemo) {
        Write-Step 'Playing a short demo: look at the top of your screen'
        & $exe demo
    }

    Write-Host ''
    Write-Host 'Done. Claude Code now shows its notifications through the island.' -ForegroundColor Green
    Write-Host 'One more thing only you can do: to avoid seeing every alert twice, turn off Claude (and Claude Code) in'
    Write-Host 'Settings > System > Notifications.   Open it with:  start ms-settings:notifications'
    Write-Host 'Check everything any time with:  ~\.claude-code-island\cci.exe doctor'
}
finally {
    if ($tmp -and (Test-Path $tmp)) { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }
}
