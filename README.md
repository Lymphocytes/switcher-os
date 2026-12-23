# Switcher OS

A controller-first Home screen for Windows 11. It replaces the taskbar and Start menu with a full-screen Home for your games, apps, browser, files and settings.

**This is a preview.** Neither download has been through a complete real install yet. Back up your PC first.

## What's new in 1.1: Now Seeing Other Controllers

- **More controllers.** Xbox, PlayStation, Switch Pro and most other controllers are now supported, as well as the Steam Controller.
- **Home brings it back.** The Home button can reopen Switcher OS from any supported controller, not only the Steam Controller.
- **No hardware-specific drivers.** Switcher OS no longer offers a graphics driver. If your PC is missing a driver, it can open the page for Snappy Driver Installer Origin, and you choose what to install.

**Not tested yet**
- Version 1.1 hasn't been run with any controller yet. Earlier versions were used with the Steam Controller. Xbox, PlayStation, Switch Pro and other controllers have never been tried.
- Setup hasn't done a full install on a PC, and the kit hasn't been started or used with a real Windows image.

**Tried it?** [Tell us what works and what doesn't](https://github.com/Lymphocytes/switcher-os/issues/new?template=test-report.yml). You need a GitHub account, and reports are public.

## Downloads

Both files are on the [Releases page](https://github.com/Lymphocytes/switcher-os/releases).

| File | What it does |
|---|---|
| `SwitcherOS-Setup.exe` (104 MB) | Adds Switcher OS to a PC that already runs Windows 11. It keeps your files and apps, and you can remove it in Settings > Apps > Switcher OS. |
| `SwitcherOS-kit.iso` (78 MB) | A kit for a fresh Windows 11 IoT Enterprise LTSC 2024 install. It doesn't contain Windows, so you need your own Windows image and licence. **Installing erases the drive you choose.** Steps are in the README inside. |

Windows may warn you about `SwitcherOS-Setup.exe`, because it isn't code-signed. You can check that your download is the original:

```
SwitcherOS-Setup.exe  SHA-256  e3b5ae8328e2f4075844eb4b79ad631f935557dc2c60aaab02321e7a35331e5a
SwitcherOS-kit.iso    SHA-256  275c3259ccab8f6e12f72dcdf47950e96ee6f3e62a7630ca47c245dda7afa226
```

In PowerShell: `Get-FileHash .\SwitcherOS-Setup.exe`

## Controllers

Every controller can act as an Xbox controller, a PlayStation controller, or a keyboard and mouse.

| Controller | Open the menu | Switch modes | Extras |
|---|---|---|---|
| Steam Controller (2026) | Home | ••• | Gyro, trackpads, back buttons, connect sound |
| Xbox (untested) | Guide | View + Menu | Rumble |
| DualShock 4, DualSense, DualSense Edge (untested) | PS | Touchpad click | Gyro, rumble, touchpad; paddles on the Edge |
| Switch Pro (untested) | Home | Capture | Gyro |
| Other controllers (untested) | 13th button, or View + Menu | From the menu | None |

Switcher OS hides your controller from Steam so that games don't see it twice. Hiding is less reliable with Xbox controllers. If a game sees two controllers, unplug yours and plug it back in. To use only a Steam Controller, turn off **Controller settings > App > Other controllers**.

## Drivers

Setup installs two small drivers that the controller modes need, ViGEmBus and HidHide. It installs no hardware drivers. If something on your PC isn't working, Switcher OS Extras can open [Snappy Driver Installer Origin](https://www.glenn.delahoy.com/snappy-driver-installer-origin/), a separate free program.

## Getting back to the normal desktop

Choose **Switch to Windows desktop** in the Power menu. If Switcher OS doesn't start, press Ctrl+Alt+Del, open Task Manager, choose Run new task and type `explorer`.

## Included software

ViGEmBus (its makers retired it in 2023; this is the last release), HidHide, Magpie and the Breeze cursor. Licences and source links are in `THIRD-PARTY-NOTICES.txt` inside the kit.

Switcher OS is a personal project. It isn't made or endorsed by Microsoft, Valve, Sony or Nintendo.
