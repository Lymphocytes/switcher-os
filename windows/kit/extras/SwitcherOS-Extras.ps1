# Switcher OS Extras: optional drivers. Offers Snappy Driver Installer Origin, which you run yourself; nothing installs automatically.
# Start it from "Switcher OS Extras" in the switcher's Apps, or run Extras.cmd.
param([string]$Preview)   # -Preview <png>: draw the window to a picture and exit (for checking its look)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$ErrorActionPreference = 'Continue'
$root = Split-Path $PSScriptRoot -Parent
$payload = Join-Path $root 'payload'

# Runs as you: it only opens a web page, so it needs no admin rights.

# --- window (dark)
$bg = [Drawing.Color]::FromArgb(32, 32, 32); $fg = [Drawing.Color]::White; $acc = [Drawing.Color]::FromArgb(16, 124, 16)
$f = New-Object Windows.Forms.Form -Property @{ Text = 'Switcher OS Extras'; Size = New-Object Drawing.Size(760, 600); StartPosition = 'CenterScreen'; BackColor = $bg; ForeColor = $fg; Font = New-Object Drawing.Font('Segoe UI', 11); FormBorderStyle = 'FixedDialog'; MaximizeBox = $false }
$title = New-Object Windows.Forms.Label -Property @{ Text = 'Drivers for your PC'; Font = New-Object Drawing.Font('Segoe UI Semibold', 18); AutoSize = $true; Location = New-Object Drawing.Point(24, 18) }
$info = New-Object Windows.Forms.Label -Property @{ Text = "Switcher OS doesn't install drivers for your graphics card, Wi-Fi or other hardware. Windows Update finds most of them. For the rest you can use Snappy Driver Installer Origin (SDIO): a free, open-source tool by Glenn Delahoy that finds drivers for your hardware. You pick which ones it installs."; Location = New-Object Drawing.Point(28, 70); Size = New-Object Drawing.Size(690, 80) }
$cbSdi = New-Object Windows.Forms.CheckBox -Property @{ Text = 'Open the Snappy Driver Installer Origin download page'; AutoSize = $true; Location = New-Object Drawing.Point(28, 150); Checked = $false }
$log = New-Object Windows.Forms.TextBox -Property @{ Multiline = $true; ScrollBars = 'Vertical'; ReadOnly = $true; BackColor = [Drawing.Color]::FromArgb(20, 20, 20); ForeColor = [Drawing.Color]::FromArgb(220, 220, 220); BorderStyle = 'None'; Location = New-Object Drawing.Point(28, 190); Size = New-Object Drawing.Size(690, 286); Font = New-Object Drawing.Font('Consolas', 10) }
$go = New-Object Windows.Forms.Button -Property @{ Text = 'Go'; Size = New-Object Drawing.Size(160, 46); Location = New-Object Drawing.Point(398, 494); BackColor = $acc; FlatStyle = 'Flat' }
$close = New-Object Windows.Forms.Button -Property @{ Text = 'Close'; Size = New-Object Drawing.Size(160, 46); Location = New-Object Drawing.Point(568, 494); BackColor = [Drawing.Color]::FromArgb(60, 60, 60); FlatStyle = 'Flat' }
$f.Controls.AddRange(@($title, $info, $cbSdi, $log, $go, $close))
$f.AcceptButton = $go; $f.CancelButton = $close
$close.Add_Click({ $f.Close() })

function Say($m) { $log.AppendText("$m`r`n"); [Windows.Forms.Application]::DoEvents() }
function Ask($m, $t = 'Switcher OS Extras') { [Windows.Forms.MessageBox]::Show($f, $m, $t, 'OKCancel', 'Information') -eq 'OK' }
# Opens a page or app as you (not as admin), through the switcher's launch service when it's there.
function Open-AsUser($target) {
    try {
        $pipe = New-Object System.IO.Pipes.NamedPipeClientStream('.', 'SC2SwitcherLaunch', [System.IO.Pipes.PipeDirection]::Out)
        $pipe.Connect(400)
        $w = New-Object System.IO.StreamWriter($pipe); $w.WriteLine("$target`t`t"); $w.Flush(); $w.Dispose(); $pipe.Dispose()
    } catch { Start-Process explorer.exe "`"$target`"" }
}
function Tell($m) { [void][Windows.Forms.MessageBox]::Show($f, $m, 'Switcher OS Extras', 'OK', 'Information') }

# --- Snappy Driver Installer Origin: only a link. The download and every driver install are the user's own choice.
function Open-Sdi {
    if (-not (Ask "The Snappy Driver Installer Origin page opens in your browser.`n`nDownload the SDIO zip from there, unzip it and run SDIO_x64. It can download driver packs and shows what it found; tick only the drivers you want. Make a restore point first (SDIO offers to).`n`nOpen the page?")) { Say 'SDIO: skipped.'; return }
    Open-AsUser 'https://www.glenn.delahoy.com/snappy-driver-installer-origin/'
    Say 'SDIO: opened glenn.delahoy.com (the author''s page; the project is also at sourceforge.net/projects/snappy-driver-installer-origin).'
}

$go.Add_Click({
    $go.Enabled = $false
    if ($cbSdi.Checked) { Open-Sdi }
    Say 'Done.'
    $go.Enabled = $true
})

Say 'Ready. Tick the box and press Go to open the page, or Close.'
Add-Type -Namespace W -Name Dwm -MemberDefinition '[DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);'
$f.Add_HandleCreated({ $one = 1; [void][W.Dwm]::DwmSetWindowAttribute($f.Handle, 20, [ref]$one, 4) })   # dark title bar
if ($Preview) { $f.StartPosition = 'Manual'; $f.Location = New-Object Drawing.Point(-4000, 0); $f.Show(); [Windows.Forms.Application]::DoEvents(); $bmp = New-Object Drawing.Bitmap($f.Width, $f.Height); $f.DrawToBitmap($bmp, (New-Object Drawing.Rectangle(0, 0, $f.Width, $f.Height))); $bmp.Save($Preview); $f.Close(); return }
$f.Add_Shown({ $f.Activate() })
[void]$f.ShowDialog()
