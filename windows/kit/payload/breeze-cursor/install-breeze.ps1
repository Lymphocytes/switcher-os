# Switches the mouse pointer to KDE Breeze (BreezeX Black v2.0.1, github.com/ful1e5/BreezeX_Cursor).
# Backs up the current cursor settings first (once) to backup-original-cursors.reg.
# Current-user only, no admin needed. Undo: restore-original-cursors.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src  = Join-Path $root 'download\x\BreezeX-Black-Regular-Windows'
$dst  = Join-Path $root 'BreezeX-Black'
$bak  = Join-Path $env:LOCALAPPDATA 'SwitcherOS\backup-original-cursors.reg'; New-Item -ItemType Directory -Force (Split-Path $bak) | Out-Null

if (-not (Test-Path $bak)) { reg export 'HKCU\Control Panel\Cursors' $bak /y | Out-Null; "Backed up current cursors to $bak" }

New-Item -ItemType Directory -Force $dst | Out-Null
if (Test-Path $src) { Copy-Item "$src\*.cur","$src\*.ani" $dst -Force }   # otherwise the kit's BreezeX-Black folder is used as is

$map = [ordered]@{
  Arrow='Pointer.cur'; Help='Help.cur'; AppStarting='Work.ani'; Wait='Busy.ani'; Crosshair='Cross.cur'
  IBeam='Text.cur'; NWPen='Handwriting.cur'; No='Unavailiable.cur'; SizeNS='Vert.cur'; SizeWE='Horz.cur'
  SizeNWSE='Dng1.cur'; SizeNESW='Dng2.cur'; SizeAll='Move.cur'; UpArrow='Alternate.cur'; Hand='Link.cur'
  Pin='Pin.cur'; Person='Person.cur'
}
$key = 'HKCU:\Control Panel\Cursors'
foreach ($n in $map.Keys) { Set-ItemProperty $key -Name $n -Value (Join-Path $dst $map[$n]) }
Set-ItemProperty $key -Name '(default)' -Value 'KDE Breeze'
Set-ItemProperty $key -Name 'Scheme Source' -Value 1 -Type DWord

# Save it as a named scheme too, so it shows in Mouse Properties > Pointers
$order = 'Arrow','Help','AppStarting','Wait','Crosshair','IBeam','NWPen','No','SizeNS','SizeWE','SizeNWSE','SizeNESW','SizeAll','UpArrow','Hand','Pin','Person'
$val = ($order | ForEach-Object { Join-Path $dst $map[$_] }) -join ','
if (-not (Test-Path "$key\Schemes")) { New-Item "$key\Schemes" | Out-Null }   # never -Force: that empties a key that is there, with your own saved schemes
Set-ItemProperty "$key\Schemes" -Name 'KDE Breeze' -Value $val

Add-Type -Namespace W -Name U -MemberDefinition '[DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, System.IntPtr c, uint d);'
[W.U]::SystemParametersInfo(0x57, 0, [IntPtr]::Zero, 3) | Out-Null   # reload cursors now
'KDE Breeze cursors applied.'
