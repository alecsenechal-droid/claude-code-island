<#
.SYNOPSIS
  Full local test run: ASCII check, parse every script, build, built-in selftest, render previews,
  and an install/uninstall round trip into temporary folders. Exits non-zero on any failure.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$failed = 0

# Never touch a real running island or its config while testing.
$env:CCI_PIPE = 'cci-test-' + [Guid]::NewGuid().ToString('N')
$env:CCI_HOME = Join-Path ([IO.Path]::GetTempPath()) ('cci-test-home-' + [Guid]::NewGuid().ToString('N'))

function Step([string]$name, [scriptblock]$body) {
    Write-Host "== $name" -ForegroundColor Cyan
    try { & $body; Write-Host "   ok" -ForegroundColor Green }
    catch { Write-Host "   FAILED: $_" -ForegroundColor Red; $script:failed++ }
}

Step 'PowerShell and C# sources are ASCII-only' {
    # Windows PowerShell 5.1 reads BOM-less files as ANSI; the C# compiler is fed escapes, so keep both clean.
    $bad = Get-ChildItem -Recurse -Include *.ps1, *.cs -File | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } | Where-Object {
        [IO.File]::ReadAllBytes($_.FullName) | Where-Object { $_ -gt 127 } | Select-Object -First 1
    }
    if ($bad) { throw ('non-ASCII bytes in: ' + (($bad | ForEach-Object Name) -join ', ')) }
}

Step 'Every .ps1 parses' {
    Get-ChildItem -Recurse -Filter *.ps1 -File | ForEach-Object {
        $errors = $null; $tokens = $null
        [void][Management.Automation.Language.Parser]::ParseFile($_.FullName, [ref]$tokens, [ref]$errors)
        if ($errors) { throw "$($_.Name): $($errors[0].Message)" }
    }
}

Step 'Build' { & (Join-Path $root 'build.ps1') | Out-Null }

Step 'Built-in selftest' {
    $out = & (Join-Path $root 'bin\cci.exe') selftest
    $out | Where-Object { $_ -match 'FAIL' } | ForEach-Object { Write-Host "   $_" -ForegroundColor Red }
    if ($LASTEXITCODE -ne 0) { throw 'cci selftest reported failures' }
}

Step 'Preview rendering' {
    $dir = Join-Path ([IO.Path]::GetTempPath()) ('cci-previews-' + [Guid]::NewGuid().ToString('N'))
    & (Join-Path $root 'bin\cci.exe') dump --out $dir | Out-Null
    & (Join-Path $root 'bin\cci.exe') dump --out $dir --lang fr | Out-Null
    $pngs = Get-ChildItem $dir -Filter *.png
    if ($pngs.Count -ne 8 -or ($pngs | Where-Object Length -lt 5000)) { throw 'previews missing or empty' }
    Remove-Item -Recurse -Force $dir
}

Step 'Installer round trip (temp folders, no hooks in your real settings)' {
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('cci-install-test-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path $tmp | Out-Null
    $settings = Join-Path $tmp 'settings.json'
    Set-Content -Path $settings -Value '{"model":"opus"}' -Encoding ASCII
    $dir = Join-Path $tmp 'install'
    & (Join-Path $root 'install.ps1') -InstallDir $dir -SettingsPath $settings -NoDemo | Out-Null
    if (-not (Test-Path (Join-Path $dir 'cci.exe')) -or -not (Test-Path (Join-Path $dir 'cci-island.exe'))) { throw 'install did not produce both executables' }
    $json = Get-Content $settings -Raw | ConvertFrom-Json
    if ($json.model -ne 'opus') { throw 'install lost an unrelated setting' }
    if (-not $json.hooks.PermissionRequest) { throw 'install did not register the hooks' }
    & (Join-Path $root 'uninstall.ps1') -InstallDir $dir -SettingsPath $settings | Out-Null
    $json = Get-Content $settings -Raw | ConvertFrom-Json
    if ($json.hooks) { throw 'uninstall left hooks behind' }
    if (Test-Path $dir) { throw 'uninstall left the install folder' }
    Remove-Item -Recurse -Force $tmp
}

Write-Host ''
if ($failed) { Write-Host "$failed step(s) failed." -ForegroundColor Red; exit 1 }
Write-Host 'All steps passed.' -ForegroundColor Green
