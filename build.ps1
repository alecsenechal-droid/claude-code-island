<#
.SYNOPSIS
  Builds cci.exe (console) and cci-island.exe (windowless twin) with the C# compiler that ships with Windows.

.DESCRIPTION
  No SDK, no NuGet, no admin rights: csc.exe from .NET Framework 4.x is part of every Windows 10/11 install.
  Both executables come from the same sources; only the subsystem differs.

.PARAMETER OutDir
  Where to write the executables. Default: .\bin
#>
[CmdletBinding()]
param(
    [string]$OutDir = (Join-Path $PSScriptRoot 'bin')
)

$ErrorActionPreference = 'Stop'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe (.NET Framework 4.x) was not found. It ships with Windows 10/11.' }

$sources = Get-ChildItem -Path (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
if (-not $sources) { throw 'No sources found in .\src' }

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$refs = @(
    'System.dll', 'System.Core.dll', 'System.Drawing.dll',
    'System.Windows.Forms.dll', 'System.Web.Extensions.dll'
) | ForEach-Object { "/r:$_" }

foreach ($target in @(@{ Name = 'cci.exe'; Kind = 'exe' }, @{ Name = 'cci-island.exe'; Kind = 'winexe' })) {
    $out = Join-Path $OutDir $target.Name
    $args = @('/nologo', '/optimize+', '/warnaserror+', "/target:$($target.Kind)", "/out:$out") + $refs + $sources
    & $csc @args
    if ($LASTEXITCODE -ne 0) { throw "Compilation of $($target.Name) failed." }
    Write-Host "built $out"
}
