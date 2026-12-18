# Builds C Tool, the update packages (Velopack) and the installer wizard (Releases\CTool-Setup.exe).
# Usage: .\build-release.ps1 -Version 2.2.0
# CI runs it in two steps (-Step publish, then -Step pack) so the program files can be code-signed in between.
param(
    [Parameter(Mandatory)][string]$Version,
    [ValidateSet('all', 'publish', 'pack')][string]$Step = 'all'
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$publish = Join-Path $PSScriptRoot 'publish'

if ($Step -in 'all', 'publish') {
    if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
    dotnet publish App\CTool.csproj -c Release -r win-x64 --self-contained -o $publish -p:Version=$Version
    if ($LASTEXITCODE) { throw 'dotnet publish failed' }
}

if ($Step -in 'all', 'pack') {
    # This version's CHANGELOG.md section becomes the release notes.
    $log = Get-Content CHANGELOG.md -Raw -Encoding UTF8
    $m = [regex]::Match($log, '(?ms)^## ' + [regex]::Escape($Version) + '\s*$(.*?)(?=^## |\z)')
    $notes = Join-Path $PSScriptRoot 'release-notes.md'
    Set-Content $notes ($(if ($m.Success) { $m.Groups[1].Value.Trim() } else { "C Tool $Version" })) -Encoding UTF8

    # packId must never change after the first release, or installed copies stop getting updates.
    vpk pack --packId CToolApp --packVersion $Version --packDir $publish --mainExe CTool.exe `
        --packTitle 'C Tool' --packAuthors 'C Tool' --icon App\Assets\ctool.ico `
        --shortcuts 'Desktop,StartMenuRoot' --outputDir Releases --releaseNotes $notes
    if ($LASTEXITCODE) { throw 'vpk pack failed' }

    # The classic installer wraps the portable package, which updates itself.
    $portable = Join-Path $PSScriptRoot 'portable'
    if (Test-Path $portable) { Remove-Item $portable -Recurse -Force }
    Expand-Archive Releases\CToolApp-win-Portable.zip -DestinationPath $portable
    $iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw 'Inno Setup 6 is not installed (winget install JRSoftware.InnoSetup)' }
    & $iscc /Q "/DAppVersion=$Version" "/DSourceDir=$portable" installer\CTool.iss
    if ($LASTEXITCODE) { throw 'Inno Setup failed' }
}
