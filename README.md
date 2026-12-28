# Switcher OS

### The PC you have, as easy as a console.

![Before and after: starting a game and turning the volume down on a normal desktop, then the same with Switcher OS](docs/before-after.gif)

Sit down, press Home, play. Switcher OS puts your games, apps, browser and settings on one screen made for a controller. It runs on top of Windows 11, or as its own system based on Linux.

**[Download for Windows](https://github.com/Lymphocytes/switcher-os/releases/download/v2.1.0/SwitcherOS-Setup.exe)** · **[Download for Linux](https://github.com/Lymphocytes/switcher-os/releases/download/v2.0.1/switcher-os-linux-2.0.0.iso)** · [Which one?](#windows-or-linux) · [What's been tested](#whats-been-tested) · [Help](docs/help.md) · [Source code](#source-code) · [Website](https://claude.ai/artifact/Vn4pHm4ubUJ7ckoWd6rSLV)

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

### Your phone rings while you play

**Before:** you put the controller down and look for the phone.<br>
**After:** open the menu's Phone section. Read notifications, answer texts, take a call, or look through your photos on the TV.

<img src="docs/menu-phone.jpg" width="420" alt="The Phone section of the menu, with a phone linked">

That's **Link to Switch**, our own app for Android phones, new in 2.0.1. It also turns the phone into a spare controller, a touchpad and keyboard, or a microphone. It works over your own Wi-Fi, with no account and no cloud. [How to set it up](docs/help.md#link-to-switch). It has been used with two real phones so far.

[See every feature on the website](https://claude.ai/artifact/Vn4pHm4ubUJ7ckoWd6rSLV).

## Windows or Linux?

| | Windows | Linux |
|---|---|---|
| **What it is** | A game mode on top of Windows 11 | A whole system, based on CachyOS |
| **What happens to your PC** | Setup keeps your files and apps | **Erases the whole drive you pick** |
| **Pick it if** | You want Game Pass, or games with strict anti-cheat | You want a PC that's only a console |
| **Graphics** | Whatever Windows supports | AMD or Intel. NVIDIA isn't supported |
| **Windows programs** | All of them | Many, through Proton and Wine |
| **Your old desktop** | One choice in the Power menu | An optional desktop. If Windows is on another drive, Restart to Windows |
| **Updates** | Installs new versions by itself | The system updates from CachyOS. Switcher OS itself can't update yet |

## Downloads

Setup is on the [2.1.0 release page](https://github.com/Lymphocytes/switcher-os/releases/tag/v2.1.0). The Linux and Link to Switch files haven't changed since 2.0.1, so they're on the [2.0.1 page](https://github.com/Lymphocytes/switcher-os/releases/tag/v2.0.1).

| File | What it does |
|---|---|
| [`SwitcherOS-Setup.exe`](https://github.com/Lymphocytes/switcher-os/releases/download/v2.1.0/SwitcherOS-Setup.exe) (268 MB) | Adds Switcher OS to a PC with Windows 11, and keeps your files and apps. It can also make a USB install drive for a fresh PC, from a Windows 11 file you download from Microsoft. **That erases the stick, and installing from it erases the disk you pick.** You need your own Windows licence. |
| [`switcher-os-linux-2.0.0.iso`](https://github.com/Lymphocytes/switcher-os/releases/download/v2.0.1/switcher-os-linux-2.0.0.iso) (2.1 GB) | Starts a PC from a USB stick. You can look around first, then install it. **Installing erases the whole drive you pick.** |
| [`switcher-os-linux-2.0.0-source.zip`](https://github.com/Lymphocytes/switcher-os/releases/download/v2.0.1/switcher-os-linux-2.0.0-source.zip) | The source of the Linux version, for people who want to read or build it. You don't need it to install. |
| [`LinkToSwitch-1.2.apk`](https://github.com/Lymphocytes/switcher-os/releases/download/v2.0.1/LinkToSwitch-1.2.apk) (4.3 MB) | Link to Switch for the phone, Android 10 or newer. The PC gives it to your phone when you add one, so you rarely need this link. |
| [`LinkToSwitch-PC-1.2.zip`](https://github.com/Lymphocytes/switcher-os/releases/download/v2.0.1/LinkToSwitch-PC-1.2.zip) | The PC side of Link to Switch by itself. Setup already includes it, so you don't need this. |

Setup needs no internet connection, except to add Steam and Brave.

**Before you install the Linux version**
- Installing erases everything on the drive you pick, Windows included if it's there.
- Turn Secure Boot off in the PC's BIOS. Some anti-cheat games on Windows need it back on.
- Write the file to a USB stick of 4 GB or more with balenaEtcher, or Rufus in DD mode. The stick is erased.
- On an AMD BC-250 board, it adds a separate program for speed, fans and memory. The optional speed and voltage settings are at your own risk.

**Check your download.** Setup isn't code-signed, so Windows shows "Windows protected your PC". First check that your copy is the original, then choose **More info** and **Run anyway**. To check, run `Get-FileHash .\SwitcherOS-Setup.exe` in PowerShell and compare:

```
SwitcherOS-Setup.exe  SHA-256  a0e77102cd3a2266cb19f8b906ed311090bdf2d370844865d20fbcd85abf3486
LinkToSwitch-1.2.apk  SHA-256  18167d788be66ac04e2364abbefa0546444992dfe8c6df31b2c3d34dbb9c7118
LinkToSwitch-PC-1.2.zip  SHA-256  b215a9297db173c1022dbbb9c8ddc2fb6c332399e40934ba95136461e6edd088
switcher-os-linux-2.0.0.iso  SHA-256  45f32484068cad1c4df7085749d8d61968e83936eca1e7822a56691a20e38c24
switcher-os-linux-2.0.0-source.zip  SHA-256  286c5b821242f8e33a1c2217b6b8d259e79f1f238f63109601577152625b9bc9
```

## What's been tested

| | | |
|---|---|---|
| Home, menu, themes and controller modes on Windows | Works | Used on one real PC, with a Steam Controller (2026) |
| Setup: install, update and uninstall | Partly tested | Passed on a fresh Windows 11 in a virtual PC. A test build of 2.1.0 was also installed over an older version on one real PC |
| A fresh Windows PC from the USB stick | Partly tested | Passed in a virtual PC, without internet. Never from a real stick, and not with a controller on the install pages |
| Updating by itself | Partly tested | 2.0 and 2.0.1 found, downloaded and installed 2.0.2 by themselves in a virtual PC. Not on a real one yet |
| Steam's row, and its performance display | Partly tested | The row works. The display's setting was checked with the real Steam, but not over a real game |
| Link to Switch | Partly tested | Used with two real phones so far. Not every feature has been checked on them |
| Rows for the ten other launchers | Partly tested | Only with made-up games |
| Xbox, PlayStation, Switch and other controllers | Not tested | Not confirmed on a real one |
| The Linux version | Partly tested | **It has never run on a real PC or graphics card.** Starting, installing and adding apps worked in a virtual PC |
| Steam sign-in, games, sound, Wi-Fi, Bluetooth, sleep and connecting with NordVPN on Linux | Not tested | |
| The BC-250 program | Not tested | Only with a pretend board |

**Tried it?** On Windows, send controller problems from **Report a problem** in the app. For everything else, [tell us on GitHub](https://github.com/Lymphocytes/switcher-os/issues/new?template=test-report.yml). You need an account there, and reports are public.

## Controllers

Every controller can act as an Xbox controller, a PlayStation controller, or a keyboard and mouse. The buttons below are for Windows.

| Controller | Open the menu | Switch modes |
|---|---|---|
| Steam Controller (2026) | Home | ••• |
| Xbox (not confirmed) | Guide | Share, or View + Menu |
| DualShock 4, DualSense, DualSense Edge (not confirmed) | PS | Touchpad click |
| Switch Pro (not confirmed) | Home | Capture |
| Others (not confirmed) | 13th button, or View + Menu | From the menu |

The button that opens the menu can be changed for each kind of controller, and every other button can do anything you like in each game. See [Controller layouts](docs/controller-layouts.md). This is new. It has been used with a Steam Controller on one real PC, but gyro, trackpads and grips are little tested.

## What you need for Windows

Windows 11 on a 64-bit Intel or AMD PC, and an administrator account. Setup adds two small drivers that the controller modes need, ViGEmBus and HidHide. For a fresh PC you also need a USB stick, and a keyboard or a wired controller. Xbox controllers don't work on the install pages yet.

<a name="controller-help"></a>
## Help

Uninstalling, controllers that do nothing, sending a report, what's in a report: it's all on the [help page](docs/help.md).

<a name="source-code"></a>
## Source code

Switcher OS is open source. You can read it, build it, change it and pass it on.

| Folder | What's in it |
|---|---|
| [`windows/`](windows) | The Windows version and its setup |
| [`link-to-switch/`](link-to-switch) | Link to Switch, the PC app and the Android app |
| [`linux/`](linux) | The Linux version and its USB image |

Each folder's README says how to build it. The code we wrote is under the [GNU General Public License, version 3](LICENSE) or later: if you pass on your own version, its source has to be open too.

## Included software

Switcher OS uses other people's work, and each part keeps its own licence. The Windows version includes ViGEmBus, HidHide, the Breeze cursor and several open fonts. Link to Switch includes AndroidX, ZXing, QRCoder and Bouncy Castle. The Linux image includes CachyOS and Arch Linux packages, Proton, Wine, firmware and the Steam installer. Our own code is under GPL-3.0-or-later. [Full list, licences and source links](docs/included-software.md).

Windows isn't included. Switcher OS is a personal project, and isn't made or endorsed by Microsoft, Valve, Sony, Nintendo, Brave, AMD or CachyOS. Pictures and videos show Switcher OS's own screens with made-up games. The "before" scenes are drawn.
