# Removes Switcher OS that SwitcherOS-Setup.exe installed over Windows 11. Your files and the switcher's settings stay.
#  - stops the switcher and brings the taskbar and desktop back
#  - puts back the sign-in task you had before setup (if there was one), otherwise removes it and turns shell mode off
#  - removes Link to Switch (the phone program): its folder, settings and paired phones, start-up entry and firewall rule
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
    $cfg = Join-Path $env:APPDATA 'SC2Switcher\config.json'
    if (Test-Path $cfg) {
        $t = [IO.File]::ReadAllText($cfg)
        [IO.File]::WriteAllText($cfg, [regex]::Replace($t, '"ShellMode":\s*true', '"ShellMode": false'))
    }
    'Removed the sign-in task and turned shell mode off.'
}
$prev2 = Join-Path $root 'previous-startwithwindows-task.xml'
if (Test-Path $prev2) { Register-ScheduledTask -TaskName 'SC2Switcher' -Xml (Get-Content $prev2 -Raw) -Force | Out-Null }
Remove-Item 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\SwitcherOS' -ErrorAction SilentlyContinue
Remove-Item "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\Switcher OS Extras.lnk" -ErrorAction SilentlyContinue
foreach ($place in "$env:PUBLIC\Desktop", "$env:ProgramData\Microsoft\Windows\Start Menu\Programs") {
    foreach ($n in 'Game mode', 'Controller menu', 'Fix controller', 'Report a controller problem') { Remove-Item "$place\$n.lnk" -ErrorAction SilentlyContinue }
}
"Switcher OS is removed. You can delete $root yourself; the drivers (ViGEmBus, HidHide) stay installed and can be removed in Settings > Apps."
Read-Host 'Press Enter to close'
