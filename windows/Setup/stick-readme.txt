Switcher OS install stick
=========================

Start a PC from this stick (usually F12, F11, F8 or Esc right after switching it on, then pick the USB stick).
Controller pages ask which Windows edition and which disk, then install Windows and Switcher OS by themselves.

Controllers on the install pages: wired PlayStation, Switch Pro and most other USB controllers work directly, and
a Steam Controller works as arrow keys. Xbox controllers and Bluetooth controllers don't work until Windows is
installed (the installer's small Windows has no drivers for them). A keyboard always works.

The new Windows gets the time zone, keyboard layout and date format of the PC this stick was made on. You can change
them later in Settings > Time & language.

Your Windows licence: this stick was made from the Windows file you downloaded from Microsoft, and Switcher OS
adds nothing of Windows itself. Windows activates with the licence that belongs to the PC, or asks for a key
later in Settings > System > Activation. Windows 11 IoT Enterprise LTSC needs its own licence.

If the PC's disk isn't listed: put the disk controller's driver (a folder with an .inf file) into
SwitcherOS\pe\drivers on this stick and start again.

To use Windows' own setup instead, pick that on the first page, or delete autounattend.xml from the stick.
