# -Enable  : start ShakeCursor.exe now and at every sign-in (scheduled task "Shake cursor to find it")
# -Disable : stop it, remove the sign-in task, and reset the pointer to normal size
param([switch]$Enable, [switch]$Disable)
$exe  = Join-Path $PSScriptRoot 'ShakeCursor.exe'
$name = 'Shake cursor to find it'
if ($Enable) {
  $a = New-ScheduledTaskAction -Execute $exe
  $t = New-ScheduledTaskTrigger -AtLogOn -User "$env:USERDOMAIN\$env:USERNAME"
  $s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit 0 -Priority 7
  Register-ScheduledTask -TaskName $name -Action $a -Trigger $t -Settings $s -Force | Out-Null
  Start-ScheduledTask -TaskName $name
  "Enabled: '$name' runs at sign-in and is running now."
}
if ($Disable) {
  Get-Process ShakeCursor -ErrorAction SilentlyContinue | Stop-Process -Force
  Unregister-ScheduledTask -TaskName $name -Confirm:$false -ErrorAction SilentlyContinue
  Add-Type -Namespace W -Name U -MemberDefinition '[DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, System.IntPtr c, uint d);'
  [W.U]::SystemParametersInfo(0x57, 0, [IntPtr]::Zero, 0) | Out-Null
  "Disabled: shake helper stopped and removed from sign-in."
}
