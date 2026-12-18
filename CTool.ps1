<#
    C Tool - clean drive C and understand every option before you use it.

    Start it with "Run CTool.bat" (it asks for administrator rights).
    Report only, no admin and no changes:
        powershell -ExecutionPolicy Bypass -File CTool.ps1 -ReportOnly
#>
param([switch]$ReportOnly)

$Root        = $PSScriptRoot
$LogFile     = Join-Path $Root 'CTool-log.txt'
$ChangesFile = Join-Path $Root 'CTool-changes.json'
$L           = $env:LOCALAPPDATA
$script:Skipped = 0

# ---------------------------------------------------------------- admin

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not $ReportOnly -and -not (Test-Admin)) {
    try {
        Start-Process powershell.exe -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    } catch {
        Write-Host 'C Tool needs administrator rights to clean system folders. Nothing was changed.' -ForegroundColor Yellow
        Read-Host 'Press Enter to close' | Out-Null
    }
    exit
}

# ---------------------------------------------------------------- helpers

function Write-Log([string]$Message) {
    Add-Content -LiteralPath $LogFile -Value ("[{0}] {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message)
}

function Format-Size($Bytes) {
    if ($null -eq $Bytes) { return 'n/a' }
    $b = [double]$Bytes
    if ($b -ge 1GB) { return '{0:N2} GB' -f ($b / 1GB) }
    if ($b -ge 1MB) { return '{0:N0} MB' -f ($b / 1MB) }
    if ($b -ge 1KB) { return '{0:N0} KB' -f ($b / 1KB) }
    return "$b B"
}

# Turns text like "2.38 GB (1%)" into bytes.
function ConvertFrom-SizeText([string]$Text) {
    if ($Text -notmatch '([\d\.,]+)\s*(TB|GB|MB|KB|B)\b') { return $null }
    $n = [double]::Parse(($Matches[1] -replace ',', ''), [Globalization.CultureInfo]::InvariantCulture)
    switch ($Matches[2]) { 'TB' { $n * 1TB } 'GB' { $n * 1GB } 'MB' { $n * 1MB } 'KB' { $n * 1KB } default { $n } }
}

function Get-FreeSpace { (New-Object IO.DriveInfo 'C').AvailableFreeSpace }

# Never walks into links/junctions, so it cannot count or delete anything outside the folder.
function Get-DirBytes([IO.DirectoryInfo]$Dir) {
    $sum = [int64]0
    try {
        foreach ($c in $Dir.EnumerateFileSystemInfos()) {
            if ($c.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
            if ($c -is [IO.DirectoryInfo]) { $sum += Get-DirBytes $c } else { $sum += $c.Length }
        }
    } catch { }
    $sum
}

function Get-PathsSize([string[]]$Paths) {
    $sum = [int64]0
    foreach ($p in $Paths) {
        if (-not $p) { continue }
        $fi = Get-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue
        if (-not $fi) {
            # Get-Item cannot see files Windows keeps locked, like pagefile.sys and hiberfil.sys.
            $raw = New-Object IO.FileInfo $p
            if ($raw.Exists) { $sum += $raw.Length }
            continue
        }
        if ($fi.PSIsContainer) { $sum += Get-DirBytes $fi } else { $sum += $fi.Length }
    }
    $sum
}

function Remove-Safely([IO.FileSystemInfo]$Item) {
    try {
        if ($Item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            # Delete only the link itself, never what it points to.
            if ($Item -is [IO.DirectoryInfo]) { [IO.Directory]::Delete($Item.FullName) } else { $Item.Delete() }
            return
        }
        if ($Item -is [IO.DirectoryInfo]) {
            foreach ($c in @($Item.EnumerateFileSystemInfos())) { Remove-Safely $c }
            $Item.Delete()
        } else {
            if ($Item.IsReadOnly) { $Item.IsReadOnly = $false }
            $Item.Delete()
        }
    } catch {
        $script:Skipped++
    }
}

# Empties a folder but keeps the folder itself. A file path is deleted.
function Clear-PathContent([string]$Path) {
    $fi = Get-Item -LiteralPath $Path -Force -ErrorAction SilentlyContinue
    if (-not $fi) { return }
    if (-not $fi.PSIsContainer) { Remove-Safely $fi; return }
    try { $children = @($fi.EnumerateFileSystemInfos()) } catch { $script:Skipped++; return }
    foreach ($c in $children) { Remove-Safely $c }
}

function Resolve-Wildcards([string[]]$Patterns) {
    foreach ($p in $Patterns) {
        Get-Item -Path $p -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName }
    }
}

function Wait-Enter { Read-Host "`n  Press Enter to continue" | Out-Null }

function Confirm-Action([string]$Prompt, [switch]$Strong) {
    if ($Strong) {
        $a = Read-Host "  $Prompt Type YES to continue"
        return $a -ceq 'YES'
    }
    $a = Read-Host "  $Prompt (y/n)"
    return $a -match '^(y|yes)$'
}

$RiskColor = @{ Safe = 'Green'; Careful = 'Yellow'; Risky = 'Red' }

function Write-Paragraph([string]$Label, [string]$Text, [string]$Color = 'Gray') {
    $width = 80
    try { $width = [Math]::Max(40, $Host.UI.RawUI.WindowSize.Width - 8) } catch { }
    $lines = @(); $line = ''
    foreach ($word in ($Text -split ' ')) {
        if (($line.Length + $word.Length + 1) -gt $width -and $line) { $lines += $line; $line = $word }
        elseif ($line) { $line += " $word" } else { $line = $word }
    }
    if ($line) { $lines += $line }
    Write-Host "  $Label" -ForegroundColor Cyan
    foreach ($l in $lines) { Write-Host "    $l" -ForegroundColor $Color }
}

function Show-Info($Item) {
    Write-Host ''
    Write-Host "  $($Item.Name)" -ForegroundColor White -NoNewline
    if ($Item.Risk) { Write-Host "  [$($Item.Risk)]" -ForegroundColor $RiskColor[$Item.Risk] } else { Write-Host '' }
    Write-Paragraph 'What it is:'          $Item.What
    Write-Paragraph 'What happens to you:' $Item.Impact
    Write-Paragraph 'Can I undo it?'       $Item.Undo
}

function Show-Header {
    $d = New-Object IO.DriveInfo 'C'
    $used = $d.TotalSize - $d.AvailableFreeSpace
    Write-Host ''
    Write-Host '  ==================================================' -ForegroundColor DarkCyan
    Write-Host '    C TOOL  -  clean drive C, know what you change'   -ForegroundColor Cyan
    Write-Host '  ==================================================' -ForegroundColor DarkCyan
    Write-Host ("    Drive C:  {0} used  |  {1} free  |  {2} total" -f (Format-Size $used), (Format-Size $d.AvailableFreeSpace), (Format-Size $d.TotalSize))
    if (-not (Test-Admin)) { Write-Host '    Not running as admin: some numbers are incomplete.' -ForegroundColor Yellow }
    Write-Host ''
}

# ---------------------------------------------------------------- files you can clean

$FileItems = @(
    @{  Id = 'usertemp'; Name = 'Your temp files'; Risk = 'Safe'
        What   = 'Temporary files that apps create while they run (%TEMP%) and often forget to delete.'
        Impact = 'Nothing. Files that are in use right now are skipped. Apps recreate what they need.'
        Undo   = 'Not needed. These are throwaway files.'
        Paths  = { @($env:TEMP) } }

    @{  Id = 'wintemp'; Name = 'Windows temp files'; Risk = 'Safe'
        What   = 'Temporary files that Windows and installers leave in C:\Windows\Temp.'
        Impact = 'Nothing. Files in use are skipped.'
        Undo   = 'Not needed. These are throwaway files.'
        Paths  = { @("$env:windir\Temp") } }

    @{  Id = 'wucache'; Name = 'Downloaded Windows updates'; Risk = 'Safe'
        What   = 'Update files Windows already downloaded (SoftwareDistribution\Download). Once an update is installed they are not needed.'
        Impact = 'If an update is still waiting to install, Windows downloads it again. Nothing else changes.'
        Undo   = 'Not needed. Windows downloads again whatever it still needs.'
        Paths  = { @("$env:windir\SoftwareDistribution\Download") }
        Pre    = { Stop-Service wuauserv, bits -Force -ErrorAction SilentlyContinue }
        Post   = { Start-Service bits, wuauserv -ErrorAction SilentlyContinue } }

    @{  Id = 'docache'; Name = 'Delivery Optimization cache'; Risk = 'Safe'
        What   = 'Pieces of updates and Store apps that Windows keeps to share with other PCs.'
        Impact = 'Nothing you will notice.'
        Undo   = 'Not needed. Windows refills it only if it needs to.'
        Paths  = { @("$env:windir\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache") }
        Pre    = { if (Get-Command Delete-DeliveryOptimizationCache -ErrorAction SilentlyContinue) { Delete-DeliveryOptimizationCache -Force -ErrorAction SilentlyContinue } } }

    @{  Id = 'thumbs'; Name = 'Thumbnail and icon cache'; Risk = 'Safe'
        What   = 'Small preview pictures File Explorer saves so folders with photos and videos open faster.'
        Impact = 'The first time you open a photo folder the previews take a moment to appear again. Files Explorer is using are skipped.'
        Undo   = 'Not needed. Explorer rebuilds them by itself.'
        Paths  = { Resolve-Wildcards @("$L\Microsoft\Windows\Explorer\thumbcache_*.db", "$L\Microsoft\Windows\Explorer\iconcache_*.db") } }

    @{  Id = 'wer'; Name = 'Windows error reports'; Risk = 'Safe'
        What   = 'Reports Windows saved when an app crashed, waiting to be sent to Microsoft or already sent.'
        Impact = 'Nothing. These are only useful to Microsoft.'
        Undo   = 'Not needed.'
        Paths  = { @("$env:ProgramData\Microsoft\Windows\WER\ReportArchive", "$env:ProgramData\Microsoft\Windows\WER\ReportQueue", "$env:ProgramData\Microsoft\Windows\WER\Temp") } }

    @{  Id = 'dumps'; Name = 'Crash dump files'; Risk = 'Safe'
        What   = 'Memory snapshots saved after a blue screen or an app crash.'
        Impact = 'You lose the data someone would use to find out why your PC crashed in the past. If you have no crash problems, you lose nothing.'
        Undo   = 'Cannot be undone, but new dumps are created if a crash happens again.'
        Paths  = { @("$env:windir\Minidump", "$env:windir\MEMORY.DMP", "$L\CrashDumps") } }

    @{  Id = 'browser'; Name = 'Browser cache (Chrome, Edge, Brave, Firefox)'; Risk = 'Safe'
        What   = 'Copies of pictures and scripts from websites you visited, kept so pages load faster.'
        Impact = 'Websites load a little slower the first time. Passwords, history, cookies and logins are NOT touched. Close your browsers first, otherwise most files are in use and get skipped.'
        Undo   = 'Not needed. Browsers refill the cache as you browse.'
        Paths  = {
            $list = @()
            foreach ($b in 'Google\Chrome', 'Microsoft\Edge', 'BraveSoftware\Brave-Browser') {
                foreach ($sub in 'Cache', 'Code Cache', 'GPUCache') { $list += Resolve-Wildcards @("$L\$b\User Data\*\$sub") }
            }
            $list += Resolve-Wildcards @("$L\Mozilla\Firefox\Profiles\*\cache2")
            $list
        } }

    @{  Id = 'recycle'; Name = 'Recycle Bin'; Risk = 'Careful'
        What   = 'Files you deleted. They still take space until the Recycle Bin is emptied.'
        Impact = 'Everything in the Recycle Bin is deleted for good. Look inside it first.'
        Undo   = 'Cannot be undone.'
        Paths  = { @('C:\$Recycle.Bin') }
        Action = { Clear-RecycleBin -DriveLetter C -Force -ErrorAction SilentlyContinue } }

    @{  Id = 'components'; Name = 'Old update leftovers (component store)'; Risk = 'Careful'
        What   = 'Old copies of Windows system files kept after updates (the WinSxS folder). Windows asks itself to clean the ones it no longer needs.'
        Impact = 'Takes several minutes. Afterwards you cannot uninstall updates that were installed before the cleanup. The size is only known after it runs.'
        Undo   = 'Cannot be undone.'
        Action = { Dism.exe /Online /Cleanup-Image /StartComponentCleanup | Out-Host } }

    @{  Id = 'winold'; Name = 'Previous Windows install (Windows.old)'; Risk = 'Risky'
        What   = 'Your old Windows, kept after a big upgrade so you can go back. Windows deletes it by itself after about 10 days.'
        Impact = 'You can no longer go back to the previous Windows version. Check that nothing you need is in C:\Windows.old\Users first.'
        Undo   = 'Cannot be undone.'
        Paths  = { @('C:\Windows.old') }
        Action = {
            $p = 'C:\Windows.old'
            if (-not (Test-Path -LiteralPath $p)) { Write-Host '  Not found, nothing to do.'; return }
            takeown /F $p /R /A /D Y | Out-Null
            icacls $p /grant '*S-1-5-32-544:F' /T /C /Q | Out-Null
            cmd /c "rd /s /q `"$p`""
        } }
)

function Get-ItemSize($Item) {
    if (-not $Item.Paths) { return $null }
    Get-PathsSize @(& $Item.Paths)
}

function Invoke-FileItem($Item) {
    Write-Host "`n  > $($Item.Name)" -ForegroundColor Cyan
    $paths = if ($Item.Paths) { @(& $Item.Paths) } else { @() }
    $before = Get-PathsSize $paths
    $freeBefore = Get-FreeSpace
    $script:Skipped = 0

    if ($Item.Pre) { try { & $Item.Pre | Out-Null } catch { } }
    if ($Item.Action) {
        try { & $Item.Action | Out-Host } catch { Write-Host "    Error: $($_.Exception.Message)" -ForegroundColor Red }
    } else {
        foreach ($p in $paths) { Clear-PathContent $p }
    }
    if ($Item.Post) { try { & $Item.Post | Out-Null } catch { } }

    if ($paths.Count) { $freed = [Math]::Max(0, $before - (Get-PathsSize $paths)) }
    else              { $freed = [Math]::Max(0, (Get-FreeSpace) - $freeBefore) }

    Write-Host "    Freed: $(Format-Size $freed)" -ForegroundColor Green
    if ($script:Skipped) { Write-Host "    $($script:Skipped) items were in use or protected and were skipped (normal)." -ForegroundColor DarkGray }
    Write-Log "Cleaned '$($Item.Name)': freed $(Format-Size $freed), skipped $($script:Skipped)"
    $freed
}

# ---------------------------------------------------------------- Windows space settings

$Settings = @(
    @{  Id = 'hibernation'; Name = 'Hibernation file (hiberfil.sys)'
        What   = 'Windows saves everything in your RAM to this file so the PC can Hibernate, and so Fast Startup works. It is usually a big part of your RAM size.'
        Impact = 'Off: you lose Hibernate and Fast Startup. Sleep still works normally. Boot can take a few seconds longer. On a laptop, Windows can no longer hibernate when the battery is almost empty, so unsaved work is lost if the battery dies while sleeping.'
        Undo   = 'Yes. Choose Full or Reduced here again.'
        Status = {
            $p = Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Power' -ErrorAction SilentlyContinue
            $bytes = Get-PathsSize @('C:\hiberfil.sys')
            if (-not $p.HibernateEnabled)     { $key = 'Off' }
            elseif ($p.HiberFileType -eq 1)   { $key = 'Reduced' }
            else                              { $key = 'Full' }
            @{ Key = $key; Text = $key; Bytes = $bytes }
        }
        Options = @(
            @{ Key = 'Off';     Risk = 'Careful'; Undoable = $true; Label = 'Turn off (frees the most space)'
               Run = { powercfg /h off } }
            @{ Key = 'Reduced'; Risk = 'Safe';    Undoable = $true; Label = 'Reduced: keep Fast Startup, no Hibernate (about half the size)'
               Run = { powercfg /h on; powercfg /h /type reduced } }
            @{ Key = 'Full';    Risk = 'Safe';    Undoable = $true; Label = 'Full: Hibernate and Fast Startup (Windows default)'
               Run = { powercfg /h on; powercfg /h /type full } }
        ) }

    @{  Id = 'reserved'; Name = 'Reserved storage'
        What   = 'Space Windows keeps aside so updates can install even when the drive is almost full. Usually about 7 GB.'
        Impact = 'Off: you get the space back. If you update Windows later while the drive is nearly full, the update can fail.'
        Undo   = 'Yes. Choose Turn on here again.'
        Status = {
            $out = Dism.exe /Online /Get-ReservedStorageState 2>&1 | Out-String
            $r = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\ReserveManager' -ErrorAction SilentlyContinue
            $size = [int64]$r.BaseHardReserveSize + [int64]$r.BaseSoftReserveSize + [int64]$r.HardReserveAdjustment
            if ($out -match 'is enabled')      { @{ Key = 'On';  Text = 'On';  Bytes = $size } }
            elseif ($out -match 'is disabled') { @{ Key = 'Off'; Text = 'Off'; Bytes = [int64]0 } }
            else                               { @{ Key = 'Unknown'; Text = 'Unknown (needs admin)'; Bytes = $null } }
        }
        Options = @(
            @{ Key = 'Off'; Risk = 'Careful'; Undoable = $true; Label = 'Turn off'
               Run = {
                   $out = Dism.exe /Online /Set-ReservedStorageState /State:Disabled 2>&1 | Out-String
                   Write-Host $out.Trim() -ForegroundColor DarkGray
                   if ($out -match '0x800f0975') {
                       Write-Host ''
                       Write-Paragraph 'Why it failed:' 'Windows thinks an update is still using the reserved space. This often happens when an update started and was then paused. A registry value called ActiveScenario stays stuck.' 'Yellow'
                       if (Confirm-Action 'Reset ActiveScenario to 0? Then restart the PC and run this option again.') {
                           Set-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\ReserveManager' -Name ActiveScenario -Value 0 -Type DWord
                           Write-Log 'Reserved storage: ActiveScenario reset to 0'
                           Write-Host '  Done. Restart the PC, then choose Turn off again.' -ForegroundColor Green
                       }
                   }
               } }
            @{ Key = 'On'; Risk = 'Safe'; Undoable = $true; Label = 'Turn on (Windows default)'
               Run = { Dism.exe /Online /Set-ReservedStorageState /State:Enabled } }
        ) }

    @{  Id = 'restore'; Name = 'System Restore'
        What   = 'Restore points: snapshots of system files and settings. If a driver or update breaks Windows, you can go back to a snapshot. Your personal files are not affected either way.'
        Impact = 'Off or deleted: you have no way back if Windows breaks after a change. Keeping it on with a small limit (2-3%) is the best balance.'
        Undo   = 'Turning it on again is easy, but deleted restore points are gone for good.'
        Status = {
            $clients = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SPP\Clients' -ErrorAction SilentlyContinue).'{09F7EDC5-294E-4180-AF6A-FB0E6A0E9513}'
            $on  = (@($clients) -join ' ') -match 'C%3A'
            $vss = vssadmin list shadowstorage /for=C: 2>&1 | Out-String
            $used = $null; $max = $null
            if ($vss -match 'Used Shadow Copy Storage space:\s*([^\r\n]+)')    { $used = $Matches[1].Trim() }
            if ($vss -match 'Maximum Shadow Copy Storage space:\s*([^\r\n]+)') { $max  = $Matches[1].Trim() }
            $key  = if ($on) { 'On' } else { 'Off' }
            $text = $key
            if ($used) { $text += ", using $used, limit $max" }
            @{ Key = $key; Text = $text; Bytes = $(if ($used) { ConvertFrom-SizeText $used } else { [int64]0 }) }
        }
        Options = @(
            @{ Key = 'Create'; Risk = 'Safe'; Label = 'Create a restore point now (good idea before big changes)'
               Run = { Checkpoint-Computer -Description 'C Tool' -RestorePointType MODIFY_SETTINGS -WarningAction Continue } }
            @{ Key = 'On'; Risk = 'Safe'; Undoable = $true; Label = 'Turn on for drive C with a 3% limit'
               Run = { Enable-ComputerRestore -Drive 'C:\'; vssadmin resize shadowstorage /for=C: /on=C: /maxsize=3% } }
            @{ Key = 'Limit'; Risk = 'Safe'; Label = 'Change the space limit'
               Run = {
                   $n = Read-Host '  New limit in % of drive C (1-50)'
                   if ($n -match '^\d+$' -and [int]$n -ge 1 -and [int]$n -le 50) { vssadmin resize shadowstorage /for=C: /on=C: "/maxsize=$n%" }
                   else { Write-Host '  Not a valid number. Nothing changed.' -ForegroundColor Yellow }
               } }
            @{ Key = 'DeleteAll'; Risk = 'Risky'; Label = 'Delete all restore points (keeps the feature on)'
               Run = { vssadmin delete shadows /for=C: /all /quiet } }
            @{ Key = 'Off'; Risk = 'Risky'; Undoable = $true; Label = 'Turn off (also deletes all restore points)'
               Run = { Disable-ComputerRestore -Drive 'C:\' } }
        ) }

    @{  Id = 'pagefile'; Name = 'Virtual memory (pagefile.sys)'
        What   = 'Extra memory on the disk. Windows uses it when RAM is full and to save crash information.'
        Impact = 'Shrinking or turning it off can make apps and games crash with out-of-memory errors, and it saves little space. C Tool shows it for information only and does not change it.'
        Undo   = 'Nothing to undo. C Tool never changes this.'
        Status = {
            $bytes = Get-PathsSize @('C:\pagefile.sys', 'C:\swapfile.sys')
            $auto = (Get-CimInstance Win32_ComputerSystem -ErrorAction SilentlyContinue).AutomaticManagedPagefile
            $text = if ($auto) { 'Managed by Windows' } else { 'Custom size' }
            @{ Key = 'Info'; Text = $text; Bytes = $bytes }
        }
        Options = @() }
)

# ---------------------------------------------------------------- change history (for undo)

function Get-Changes {
    if (-not (Test-Path -LiteralPath $ChangesFile)) { return }
    $raw = Get-Content -LiteralPath $ChangesFile -Raw | ConvertFrom-Json
    $raw | ForEach-Object { $_ }   # unrolls the JSON array in PowerShell 5
}

function Add-Change($Setting, [string]$From, [string]$To) {
    $list = @(Get-Changes) + [pscustomobject]@{
        Time = (Get-Date -Format 'yyyy-MM-dd HH:mm'); Id = $Setting.Id; Name = $Setting.Name; From = $From; To = $To }
    ConvertTo-Json -InputObject $list | Set-Content -LiteralPath $ChangesFile -Encoding UTF8
}

function Invoke-SettingOption($Setting, $Option) {
    $before = (& $Setting.Status).Key
    Write-Host "`n  Running: $($Option.Label)" -ForegroundColor Cyan
    try   { $out = & $Option.Run 2>&1 | Out-String }
    catch { $out = "Error: $($_.Exception.Message)" }
    if ($out.Trim()) { Write-Host ('  ' + $out.Trim()) -ForegroundColor DarkGray }
    Write-Log "$($Setting.Name): '$($Option.Label)' (was $before) $(($out.Trim() -replace '\s+', ' '))"

    $after = & $Setting.Status
    if ($Option.Undoable -and $before -ne 'Unknown' -and $after.Key -ne $before) { Add-Change $Setting $before $after.Key }
    Write-Host "  Now: $($after.Text)   ($(Format-Size $after.Bytes))" -ForegroundColor Green
}

# ---------------------------------------------------------------- screens

function Write-ItemRow([string]$Num, [string]$Name, [string]$Size, [string]$Risk) {
    Write-Host ('  {0,4}  {1,-46} {2,10}   ' -f $Num, $Name, $Size) -NoNewline
    if ($Risk) { Write-Host $Risk -ForegroundColor $RiskColor[$Risk] } else { Write-Host '' }
}

function Measure-FileItems {
    Write-Host '  Measuring, this can take a minute...' -ForegroundColor DarkGray
    $sizes = @{}
    foreach ($it in $FileItems) { $sizes[$it.Id] = Get-ItemSize $it }
    $sizes
}

function Show-FileTable($Sizes) {
    Write-Host '  FILES YOU CAN CLEAN' -ForegroundColor White
    for ($i = 0; $i -lt $FileItems.Count; $i++) {
        $it = $FileItems[$i]
        Write-ItemRow "[$($i + 1)]" $it.Name (Format-Size $Sizes[$it.Id]) $it.Risk
    }
}

function Show-Analysis {
    Clear-Host; Show-Header
    $sizes = Measure-FileItems
    Show-FileTable $sizes

    Write-Host "`n  WINDOWS SPACE SETTINGS" -ForegroundColor White
    foreach ($s in $Settings) {
        $st = & $s.Status
        Write-Host ('  {0,-36} {1,-34} {2,10}' -f $s.Name, $st.Text, (Format-Size $st.Bytes))
    }

    $safe = 0
    foreach ($it in $FileItems) { if ($it.Risk -eq 'Safe' -and $sizes[$it.Id]) { $safe += $sizes[$it.Id] } }
    Write-Host "`n  You can free about $(Format-Size $safe) with the Safe items alone (menu 3)." -ForegroundColor Green
    Write-Host '  Nothing was changed.' -ForegroundColor DarkGray
}

function Show-CleanMenu {
    $sizes = $null
    while ($true) {
        Clear-Host; Show-Header
        if (-not $sizes) { $sizes = Measure-FileItems; Clear-Host; Show-Header }
        Show-FileTable $sizes
        Write-Host ''
        Write-Host '  Type numbers to clean, like 1,2,5   |   i3 = explain item 3   |   0 = back' -ForegroundColor DarkGray
        $in = (Read-Host '  Choice').Trim()
        if ($in -eq '0' -or $in -eq '') { return }

        if ($in -match '^i\s*(\d+)$') {
            $n = [int]$Matches[1]
            if ($n -ge 1 -and $n -le $FileItems.Count) { Show-Info $FileItems[$n - 1]; Wait-Enter }
            continue
        }

        $picked = @($in -split '[,\s]+' | Where-Object { $_ -match '^\d+$' } | ForEach-Object { [int]$_ } |
                    Where-Object { $_ -ge 1 -and $_ -le $FileItems.Count } | Select-Object -Unique |
                    ForEach-Object { $FileItems[$_ - 1] })
        if (-not $picked.Count) { continue }

        foreach ($it in $picked) { Show-Info $it }
        Write-Host ''
        $hasRisk = @($picked | Where-Object { $_.Risk -ne 'Safe' }).Count -gt 0
        if (-not (Confirm-Action "Clean these $($picked.Count) item(s)?" -Strong:$hasRisk)) { continue }

        $total = 0
        foreach ($it in $picked) { $total += Invoke-FileItem $it }
        Write-Host "`n  Total freed: $(Format-Size $total)" -ForegroundColor Green
        $sizes = $null
        Wait-Enter
    }
}

function Invoke-QuickClean {
    Clear-Host; Show-Header
    $safeItems = @($FileItems | Where-Object { $_.Risk -eq 'Safe' })
    Write-Host '  QUICK CLEAN - only items marked Safe' -ForegroundColor White
    Write-Host '  Measuring...' -ForegroundColor DarkGray
    $sum = 0
    foreach ($it in $safeItems) {
        $s = Get-ItemSize $it; $sum += [int64]$s
        Write-ItemRow '-' $it.Name (Format-Size $s) $it.Risk
    }
    Write-Host "`n  About $(Format-Size $sum) can be freed. Close your browsers first for the best result." -ForegroundColor Green
    Write-Host '  Use menu 2 and type i<number> there to read what each item is.' -ForegroundColor DarkGray
    if (-not (Confirm-Action 'Clean all of these?')) { return }
    $total = 0
    foreach ($it in $safeItems) { $total += Invoke-FileItem $it }
    Write-Host "`n  Total freed: $(Format-Size $total)" -ForegroundColor Green
    Wait-Enter
}

function Show-SettingsMenu {
    while ($true) {
        Clear-Host; Show-Header
        Write-Host '  WINDOWS SPACE SETTINGS' -ForegroundColor White
        $states = @{}
        for ($i = 0; $i -lt $Settings.Count; $i++) {
            $s = $Settings[$i]; $st = & $s.Status; $states[$s.Id] = $st
            Write-Host ('  {0,4}  {1,-36} {2,-34} {3,10}' -f "[$($i + 1)]", $s.Name, $st.Text, (Format-Size $st.Bytes))
        }
        Write-Host "`n  Pick a number to read about it and change it   |   0 = back" -ForegroundColor DarkGray
        $in = (Read-Host '  Choice').Trim()
        if ($in -notmatch '^\d+$' -or [int]$in -lt 1 -or [int]$in -gt $Settings.Count) { return }

        $s = $Settings[[int]$in - 1]
        Clear-Host; Show-Header
        Show-Info $s
        Write-Host "`n  Right now: $($states[$s.Id].Text)" -ForegroundColor White
        if (-not $s.Options.Count) { Wait-Enter; continue }

        Write-Host ''
        for ($j = 0; $j -lt $s.Options.Count; $j++) {
            $o = $s.Options[$j]
            $label = $o.Label
            if ($o.Key -eq $states[$s.Id].Key) { $label += '  (current)' }
            Write-ItemRow "[$($j + 1)]" $label '' $o.Risk
        }
        Write-Host '     0  Back' -ForegroundColor DarkGray
        $c = (Read-Host '  Choice').Trim()
        if ($c -notmatch '^\d+$' -or [int]$c -lt 1 -or [int]$c -gt $s.Options.Count) { continue }

        $o = $s.Options[[int]$c - 1]
        if (Confirm-Action "$($s.Name): $($o.Label)?" -Strong:($o.Risk -eq 'Risky')) { Invoke-SettingOption $s $o; Wait-Enter }
    }
}

function Show-UndoMenu {
    Clear-Host; Show-Header
    $changes = @(Get-Changes)
    Write-Host '  SETTING CHANGES MADE WITH C TOOL' -ForegroundColor White
    Write-Host '  (Deleted files cannot be brought back. Only settings can be undone.)' -ForegroundColor DarkGray
    if (-not $changes.Count) { Write-Host "`n  No setting changes recorded yet."; Wait-Enter; return }
    for ($i = 0; $i -lt $changes.Count; $i++) {
        $c = $changes[$i]
        Write-Host ('  {0,4}  {1}  {2}: {3} -> {4}' -f "[$($i + 1)]", $c.Time, $c.Name, $c.From, $c.To)
    }
    $in = (Read-Host "`n  Number to undo (go back to how it was before), 0 = back").Trim()
    if ($in -notmatch '^\d+$' -or [int]$in -lt 1 -or [int]$in -gt $changes.Count) { return }

    $c = $changes[[int]$in - 1]
    $s = $Settings | Where-Object { $_.Id -eq $c.Id }
    $o = $s.Options | Where-Object { $_.Key -eq $c.From }
    if (-not $o) { Write-Host '  This change cannot be undone automatically.' -ForegroundColor Yellow; Wait-Enter; return }
    if (Confirm-Action "Set $($s.Name) back to '$($c.From)'?") { Invoke-SettingOption $s $o }
    Wait-Enter
}

# ---------------------------------------------------------------- start

if ($ReportOnly) { Show-Analysis; return }

Write-Log 'C Tool started'
while ($true) {
    Clear-Host; Show-Header
    Write-Host '  [1]  Analyze drive C (changes nothing)'
    Write-Host '  [2]  Clean files (choose what, with explanations)'
    Write-Host '  [3]  Quick clean (only Safe items)'
    Write-Host '  [4]  Windows space settings (Hibernation, Reserved storage, System Restore...)'
    Write-Host '  [5]  Undo a setting change'
    Write-Host '  [6]  Open the log (everything C Tool did)'
    Write-Host '  [0]  Exit'
    switch ((Read-Host "`n  Choice").Trim()) {
        '1' { Show-Analysis; Wait-Enter }
        '2' { Show-CleanMenu }
        '3' { Invoke-QuickClean }
        '4' { Show-SettingsMenu }
        '5' { Show-UndoMenu }
        '6' { if (Test-Path -LiteralPath $LogFile) { notepad.exe $LogFile } }
        '0' { Write-Log 'C Tool closed'; return }
    }
}
