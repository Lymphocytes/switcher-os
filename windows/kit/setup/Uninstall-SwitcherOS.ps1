# Removes Switcher OS that SwitcherOS-Setup.exe installed over Windows 11. Your files and the switcher's settings stay.
#  - stops the switcher and brings the taskbar and desktop back
#  - puts back the sign-in task you had before setup (if there was one), otherwise removes it and turns shell mode off
#  - removes Link to Switch (the phone program): its folder, settings and paired phones, start-up entry and firewall rule
#  - puts back the mouse pointer, if it is still the Breeze one, and the controller's Xbox button for Game Bar
#  - removes downloaded updates, and the corner browser's sign-ins and history if you say so at the end
#  - removes the Settings > Apps entry; the C:\SwitcherOS folder is left for you to delete
$me = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Start-Process powershell.exe -Verb RunAs -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`""
    return
}
$root = Split-Path $PSScriptRoot -Parent
$task = 'SC2 Switcher at logon'
try { $e = [Threading.EventWaitHandle]::OpenExisting('Global\SC2Switcher.WatcherStop'); $e.Set() | Out-Null; $e.Dispose() } catch {}
Start-Sleep -Milliseconds 800
Get-Process SC2Switcher -ErrorAction SilentlyContinue | Stop-Process -Force
& "$root\SC2Switcher\SC2Switcher.exe" --restore | Out-Null          # every Windows part game mode turned off, the taskbar and the desktop: back
# The starter that stood in for the desktop in game mode: stop it and take it out of sign-in, so Windows starts its own desktop again.
Get-Process SwitcherSignal -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process LinkToSwitch -ErrorAction SilentlyContinue | Stop-Process -Force
# The shake-to-find helper runs from the program folder: stop it and take it out of sign-in.
if (Get-ScheduledTask -TaskName 'Shake cursor to find it' -ErrorAction SilentlyContinue) { & "$root\payload\breeze-cursor\shake-startup.ps1" -Disable | Out-Null }
Start-Sleep -Milliseconds 500
foreach ($link in (Join-Path $root 'SC2Switcher\Link to Switch'), (Join-Path $root 'SC2Switcher.previous\Link to Switch')) {
    if ((Test-Path $link) -and -not ((Get-Item $link).Attributes -band [IO.FileAttributes]::ReparsePoint)) { Remove-Item $link -Recurse -Force -ErrorAction SilentlyContinue }
}
Remove-Item (Join-Path $env:LOCALAPPDATA 'LinkToSwitch') -Recurse -Force -ErrorAction SilentlyContinue
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Link to Switch' -ErrorAction SilentlyContinue
& netsh advfirewall firewall delete rule name="Link to Switch" 2>$null | Out-Null
# The mouse pointer: only when it is still the one from the program folder. Another one you picked since then stays.
$cur = 'HKCU:\Control Panel\Cursors'
if ((Get-ItemProperty $cur -ErrorAction SilentlyContinue).Arrow -like "$root\*") {
    & "$root\payload\breeze-cursor\restore-original-cursors.ps1" | Out-Null
    $now = Get-ItemProperty $cur
    $left = @($now.PSObject.Properties | Where-Object { $_.Value -is [string] -and $_.Value -like "$root\*" })
    if ($left) {                                                             # no backup, or one without these: Windows' own pointers
        foreach ($c in $left) { Set-ItemProperty $cur -Name $c.Name -Value '' }
        if ($now.'(default)' -eq 'KDE Breeze') { Set-ItemProperty $cur -Name '(default)' -Value '' }
        Add-Type -Namespace W -Name C -MemberDefinition '[DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, System.IntPtr c, uint d);'
        [W.C]::SystemParametersInfo(0x57, 0, [IntPtr]::Zero, 3) | Out-Null
    }
}
if ((Get-ItemProperty "$cur\Schemes" -ErrorAction SilentlyContinue).'KDE Breeze' -like "$root\*") { Remove-ItemProperty "$cur\Schemes" -Name 'KDE Breeze' }
# The switcher turned off "Open Game Bar with a controller's Xbox button" the first time it ran.
$cfg = Join-Path $env:APPDATA 'SC2Switcher\config.json'
if ((Test-Path $cfg) -and ([IO.File]::ReadAllText($cfg) -match '"GameBarFixApplied":\s*true')) {
    if ((Get-ItemProperty 'HKCU:\Software\Microsoft\GameBar' -ErrorAction SilentlyContinue).UseNexusForGameBarEnabled -eq 0) { Set-ItemProperty 'HKCU:\Software\Microsoft\GameBar' -Name UseNexusForGameBarEnabled -Value 1 -Type DWord }
    [IO.File]::WriteAllText($cfg, ([IO.File]::ReadAllText($cfg) -replace '"GameBarFixApplied":\s*true', '"GameBarFixApplied": false'))   # so a later install does it again
}
foreach ($u in "$env:ProgramData\SwitcherOS\updates", "$root\updates") {
    if ((Test-Path $u) -and -not ((Get-Item $u).Attributes -band [IO.FileAttributes]::ReparsePoint)) { Remove-Item $u -Recurse -Force -ErrorAction SilentlyContinue }
}
$wl = 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\Winlogon'
if ((Get-ItemProperty $wl -ErrorAction SilentlyContinue).Shell -like '*SwitcherSignal*') { Remove-ItemProperty $wl -Name Shell }
Unregister-ScheduledTask -TaskName 'SC2 Switcher put Windows back' -Confirm:$false -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:APPDATA 'SC2Switcher\restore-task.txt') -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:APPDATA 'SC2Switcher\windows-parts.json*'), (Join-Path $env:APPDATA 'SC2Switcher\startup-held.txt') -ErrorAction SilentlyContinue
if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }

$prev = Join-Path $root 'previous-logon-task.xml'
$prevIsOurs = (Test-Path $prev) -and ((Get-Content $prev -Raw) -like "*$root\*")
if ((Test-Path $prev) -and -not $prevIsOurs) {
    Register-ScheduledTask -TaskName $task -Xml (Get-Content $prev -Raw) -Force | Out-Null
    'Put back the sign-in task you had before Switcher OS Setup.'
} else {
    Unregister-ScheduledTask -TaskName $task -Confirm:$false -ErrorAction SilentlyContinue
    if (Test-Path $cfg) {
        $t = [IO.File]::ReadAllText($cfg)
        [IO.File]::WriteAllText($cfg, [regex]::Replace($t, '"ShellMode":\s*true', '"ShellMode": false'))
    }
    'Removed the sign-in task and turned shell mode off.'
}
# "Start with Windows" in the switcher's settings made a task of its own.
$own = Get-ScheduledTask -TaskName 'SC2Switcher' -ErrorAction SilentlyContinue
if ($own -and ($own.Actions[0].Execute.Trim('"') -like "$root\*")) { Unregister-ScheduledTask -TaskName 'SC2Switcher' -Confirm:$false }
$prev2 = Join-Path $root 'previous-startwithwindows-task.xml'
if (Test-Path $prev2) { Register-ScheduledTask -TaskName 'SC2Switcher' -Xml (Get-Content $prev2 -Raw) -Force | Out-Null }
Remove-Item 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\SwitcherOS' -ErrorAction SilentlyContinue
Remove-Item "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\Switcher OS Extras.lnk" -ErrorAction SilentlyContinue
foreach ($place in "$env:PUBLIC\Desktop", "$env:ProgramData\Microsoft\Windows\Start Menu\Programs") {
    foreach ($n in 'Game mode', 'Controller menu', 'Fix controller', 'Report a controller problem') { Remove-Item "$place\$n.lnk" -ErrorAction SilentlyContinue }
}
"Switcher OS is removed. You can delete $root yourself; the drivers (ViGEmBus, HidHide) stay installed and can be removed in Settings > Apps."
$web = Join-Path $env:LOCALAPPDATA 'SwitcherBrowser'
if (Test-Path $web) {
    "The corner browser's sign-ins, bookmarks and history are still in $web."
    if ((Read-Host 'Type DELETE and press Enter to delete them too, or just press Enter to keep them and close') -ceq 'DELETE') {
        Get-Process SwitcherBrowser -ErrorAction SilentlyContinue | Stop-Process -Force
        Start-Sleep -Seconds 2
        Remove-Item $web -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path $web) { "Some of it is still in use. Restart the PC and delete $web yourself." } else { 'Deleted.' }
        Read-Host 'Press Enter to close'
    }
} else { Read-Host 'Press Enter to close' }
