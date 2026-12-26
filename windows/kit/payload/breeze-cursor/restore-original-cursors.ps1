# Puts back the cursors you had before KDE Breeze (from backup-original-cursors.reg).
$bak = Join-Path $env:LOCALAPPDATA 'SwitcherOS\backup-original-cursors.reg'
if (-not (Test-Path $bak)) { 'No backup found.'; exit 1 }
reg import $bak
Add-Type -Namespace W -Name U -MemberDefinition '[DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, System.IntPtr c, uint d);'
[W.U]::SystemParametersInfo(0x57, 0, [IntPtr]::Zero, 3) | Out-Null
'Original cursors restored.'
