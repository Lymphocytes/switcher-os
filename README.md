# Switcher OS

### The PC you have, as easy as a console.

![Before and after: starting a game and turning the volume down on a normal desktop, then the same with Switcher OS](docs/before-after.gif)

Sit down, press Home, play. Switcher OS puts your games, apps, browser and settings on one screen made for a controller. It runs on top of Windows 11.

**[Download for Windows](https://github.com/Lymphocytes/switcher-os/releases/download/v2.0/SwitcherOS-Setup.exe)** · [What's been tested](#whats-been-tested) · [Help](docs/help.md) · [Website](https://claude.ai/artifact/Vn4pHm4ubUJ7ckoWd6rSLV)

Your PC still starts on the normal Windows desktop. Open **Game mode** when you want Home, or choose to start there. Only a fresh PC set up from the USB stick starts on Home by itself.

**This is an early release.** Back up your PC first.

## Before and after

### Starting a game

**Before:** you find the mouse, then the launcher, then the game.<br>
**After:** Home shows your games, the one you played last first. Pick one and play.

![Opening a game from Home](docs/play.gif)

### A game ignores your controller

**Before:** you look up a fix, install a tool and restart the game.<br>
**After:** a pop-up opens over the game. Pick what the game expects: Xbox, PlayStation, or keyboard and mouse. It's remembered for that game.

![The controller mode pop-up over a game](docs/modes.gif)

### Turning the volume down mid-game

**Before:** you leave the game to get to it.<br>
**After:** press Home, and the menu slides in over the game. Volume, Wi-Fi, Bluetooth, music, notifications and power are all there.

![The Home button menu over a game](docs/menu.gif)

### Typing

**Before:** you get up for the keyboard.<br>
**After:** pick a text box, and a keyboard made for the controller opens.

![Typing with the controller](docs/type.gif)

### Reading from the couch

**Before:** you lean in to read text made for a desk.<br>
**After:** big text, one lit item, and hints that match the controller in your hands. Five themes, or let the controller decide.

![The five themes](docs/themes.gif)

[See every feature on the website](https://claude.ai/artifact/Vn4pHm4ubUJ7ckoWd6rSLV).

## Downloads

The file is on the [2.0 release page](https://github.com/Lymphocytes/switcher-os/releases/tag/v2.0).

| File | What it does |
|---|---|
| [`SwitcherOS-Setup.exe`](https://github.com/Lymphocytes/switcher-os/releases/download/v2.0/SwitcherOS-Setup.exe) (197 MB) | Adds Switcher OS to a PC with Windows 11, and keeps your files and apps. It can also make a USB install drive for a fresh PC, from a Windows 11 file you download from Microsoft. **That erases the stick, and installing from it erases the disk you pick.** You need your own Windows licence. |

Setup needs no internet connection, except to add Steam and Brave.

**A Linux version is coming.** It's the same Home, menu and themes, as a system of its own. It isn't ready to download yet.

**Check your download.** Setup isn't code-signed, so Windows shows "Windows protected your PC". First check that your copy is the original, then choose **More info** and **Run anyway**. To check, run `Get-FileHash .\SwitcherOS-Setup.exe` in PowerShell and compare:

```
SwitcherOS-Setup.exe  SHA-256  fc135f905ab0498fffeaa896342bf8a12a6f9a10189aa33fc2acd8db04c7a061
```

## What's been tested

| | | |
|---|---|---|
| Home, menu, themes and controller modes on Windows | Works | Used on one real PC, with a Steam Controller (2026) |
| Setup: install, update and uninstall | Partly tested | Passed on a fresh Windows 11 in a virtual PC. Not on a real one yet |
| A fresh Windows PC from the USB stick | Partly tested | Passed in a virtual PC, without internet. Never from a real stick, and not with a controller on the install pages |
| Updating by itself from 1.2 or 1.3 | Partly tested | Going from 1.3 to 2.0 worked and kept its settings, but the update was started by hand |
| Steam's row, and its performance display | Partly tested | The row works. The display's setting was checked with the real Steam, but not over a real game |
| Rows for the ten other launchers | Partly tested | Only with made-up games |
| Xbox, PlayStation, Switch and other controllers | Not tested | Not confirmed on a real one |

**Tried it?** On Windows, send controller problems from **Report a problem** in the app. For everything else, [tell us on GitHub](https://github.com/Lymphocytes/switcher-os/issues/new?template=test-report.yml). You need an account there, and reports are public.

## Controllers

Every controller can act as an Xbox controller, a PlayStation controller, or a keyboard and mouse.

| Controller | Open the menu | Switch modes |
|---|---|---|
| Steam Controller (2026) | Home | ••• |
| Xbox (not confirmed) | Guide | Share, or View + Menu |
| DualShock 4, DualSense, DualSense Edge (not confirmed) | PS | Touchpad click |
| Switch Pro (not confirmed) | Home | Capture |
| Others (not confirmed) | 13th button, or View + Menu | From the menu |

## What you need for Windows

Windows 11 on a 64-bit Intel or AMD PC, and an administrator account. Setup adds two small drivers that the controller modes need, ViGEmBus and HidHide. For a fresh PC you also need a USB stick, and a keyboard or a wired controller. Xbox controllers don't work on the install pages yet.

<a name="controller-help"></a>
## Help

Uninstalling, controllers that do nothing, sending a report, what's in a report: it's all on the [help page](docs/help.md).

## Included software

Switcher OS uses other people's work, and each part keeps its own licence. The Windows version includes ViGEmBus, HidHide, the Breeze cursor and several open fonts. [Full list, licences and source links](docs/included-software.md).

Windows isn't included. Switcher OS is a personal project, and isn't made or endorsed by Microsoft, Valve, Sony, Nintendo, Brave, AMD or CachyOS. Pictures and videos show Switcher OS's own screens with made-up games. The "before" scenes are drawn.
