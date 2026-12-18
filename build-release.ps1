# Builds C Tool and makes the installer (Releases\CTool-win-Setup.exe) and the update packages.
# Usage: .\build-release.ps1 -Version 2.1.0
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$publish = Join-Path $PSScriptRoot 'publish'
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

dotnet publish App\CTool.csproj -c Release -r win-x64 --self-contained -o $publish -p:Version=$Version
if ($LASTEXITCODE) { throw 'dotnet publish failed' }

# packId must never change after the first release, or installed copies stop getting updates.
vpk pack --packId CToolApp --packVersion $Version --packDir $publish --mainExe CTool.exe `
    --packTitle 'C Tool' --packAuthors 'C Tool' --icon App\Assets\ctool.ico `
    --shortcuts 'Desktop,StartMenuRoot' --outputDir Releases
if ($LASTEXITCODE) { throw 'vpk pack failed' }
