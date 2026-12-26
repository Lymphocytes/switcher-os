KDE Breeze cursor + "shake to find it"

Cursors: BreezeX Black v2.0.1 (a Windows port of KDE's Breeze cursor) by ful1e5, GPL-3.0.
  Source and releases: https://github.com/ful1e5/BreezeX_Cursor   Licence: ..\..\licenses\GPL-3.0.txt
  Installed as the scheme "KDE Breeze" (Mouse Properties > Pointers). Your pointer size setting is kept.

Shake helper: ShakeCursor.exe (source in src\ShakeCursor.cs). Wiggle the mouse fast and the pointer grows to
  about 2x, then shrinks back half a second after you stop. No window or tray icon.
  Starts at sign-in via the scheduled task "Shake cursor to find it".

Undo:
  Turn off shake helper:   powershell -ExecutionPolicy Bypass -File shake-startup.ps1 -Disable
  Turn it back on:         powershell -ExecutionPolicy Bypass -File shake-startup.ps1 -Enable
  Old cursors back:        powershell -ExecutionPolicy Bypass -File restore-original-cursors.ps1
                           (uses the backup made when the cursor was installed, in %LOCALAPPDATA%\SwitcherOS)
