# Switcher OS

### Windows, without putting the controller down

[![The start-up scene: a lever is thrown in a torch-lit stone room, the floor lights up green, and Home appears](docs/boot.gif)](https://claude.ai/artifact/Vn4pHm4ubUJ7ckoWd6rSLV)

Switcher OS replaces the taskbar and Start menu with a full-screen Home built for your controller. Your games, apps, browser, files and settings are all a few button presses away, with Windows 11 running underneath.

**[Download Setup](https://github.com/Lymphocytes/switcher-os/releases/download/v1.1.1/SwitcherOS-Setup.exe)** · [Which download?](#downloads) · [Controllers](#controllers) · [Help](#help) · [Report a problem](https://github.com/Lymphocytes/switcher-os/issues/new?template=test-report.yml) · [Full page with sound](https://claude.ai/artifact/Vn4pHm4ubUJ7ckoWd6rSLV)

**This is an early release.** We haven't confirmed a complete install with either download yet. Back up your PC first.

## From the couch to the game in two presses

Home sorts your games by what you played last. Press A for a game's page, then A again to play. The game's own art stays on screen until its window is ready.

![Opening a game from Home, then its page, then the loading screen](docs/play.gif)

## One controller that can be four

Press ••• on a Steam Controller, View and Menu on an Xbox pad, or the touchpad on a PlayStation one, then pick what your PC should see. Steam Input stays out of the way.

![The mode pop-up switching between Xbox, PlayStation, keyboard and mouse, and Steam Controller](docs/modes.gif)

- **Xbox:** works with almost every PC game that supports a controller.
- **PlayStation:** shows up as a DualShock 4, for PlayStation button prompts.
- **Keyboard & mouse:** for games with no controller support. Every game can have its own keys.
- **Steam Controller:** steps aside and hands your controller straight back to Steam.

## Press Home. Everything is in the menu.

<img align="right" width="300" src="docs/menu.gif" alt="The controller menu: main menu, quick settings, controller modes, power and media">

- **Quick settings:** Wi-Fi, Bluetooth, volume, night light, do not disturb, casting and a second screen.
- **Notifications:** open one with A, or dismiss it with X.
- **Media:** what's playing, your own music folder, volume, speakers and microphone.
- **Devices:** Bluetooth first, then your controller, Wi-Fi and wireless receivers.
- **This app:** close it, put it side by side with another, or give it its own controller settings.

<br clear="both">

## Typing that suits a thumbstick

The keyboard opens by itself when you land in a text box, and moves to the top if it would cover what you're writing. Press Y on Home to search apps, settings, files and the web together.

![Typing on the controller keyboard and choosing a search result](docs/search.gif)

## A browser that knows where LB and RB are

Switcher Browser is made for the controller and built on the Chromium engine already in Windows. The stick moves a cursor, and the D-pad jumps from link to link. It blocks ads and trackers with Brave's filter lists, skips ads before YouTube videos, and opens in a corner on top of your game.

| Start page | Open tabs |
|---|---|
| ![Switcher Browser's start page with a search bar and large tiles](docs/browser-start.jpg) | ![The tab switcher, with a card for each open tab](docs/browser-tabs.jpg) |

## Twelve wallpapers, or your own

You can also use plain colours, Windows' pictures, your screenshots or any image you have. When a game is highlighted, Home shows that game's art.

![The twelve wallpapers](docs/wallpapers.jpg)

## Tuned down to the paddles

Remap any button, including the ones on the back. Set dead zones, response curves and trigger travel. If your controller has a gyro or trackpads, you can tune those too. Profiles switch on by themselves when their game opens.

![The controls screen for a game, listing what every button does](docs/controls.jpg)

**Also inside:** live previews of recent apps, a file manager and full-screen settings made for the controller, saved replays with AMD's recorder, and a Steam Controller that yells "Matt" when you connect it. You can use your own sound, or turn it off.

## Downloads

Both files are on the [1.1.1 release page](https://github.com/Lymphocytes/switcher-os/releases/tag/v1.1.1). The links below download them directly.

| File | What it does |
|---|---|
| [`SwitcherOS-Setup.exe`](https://github.com/Lymphocytes/switcher-os/releases/download/v1.1.1/SwitcherOS-Setup.exe) (104 MB) | Adds Switcher OS to a PC that already runs Windows 11. It keeps your files and apps, and you can remove it in Settings > Apps > Switcher OS. |
| [`SwitcherOS-kit.iso`](https://github.com/Lymphocytes/switcher-os/releases/download/v1.1.1/SwitcherOS-kit.iso) (78 MB) | A kit for a fresh Windows 11 IoT Enterprise LTSC 2024 install. It doesn't contain Windows, so you need your own Windows image and licence. **Installing erases the drive you choose.** Steps are in the README inside. |

Windows may warn you about `SwitcherOS-Setup.exe`, because it isn't code-signed. You can check that your download is the original:

```
SwitcherOS-Setup.exe  SHA-256  f68af18d2b6fdd3cc7d01b4e6b167ae4e576b539ada257c8fccde4322010c5b9
SwitcherOS-kit.iso    SHA-256  31386d4a22133f8dd46e931373c44768e376f45ae322d31fbb753f3beafce887
```

In PowerShell: `Get-FileHash .\SwitcherOS-Setup.exe`

## What's new in 1.1.1: It's Not You, It's Xbox

- **Xbox controllers over USB.** On 1.1, an Xbox controller couldn't open the menu. The likely cause is that Switcher OS hid the controller from itself as well as from games. 1.1.1 should fix that, but nobody has tried it with a real Xbox controller yet.
- **Controller report.** If your controller still doesn't work, Switcher OS can write down what it sees. [Here's how](#controller-report).

Already on 1.1? Download the new Setup and run it over the old one. Your switcher settings are kept.

## What was new in 1.1: Now Seeing Other Controllers

- **More controllers.** Xbox, PlayStation, Switch Pro and most other controllers are now supported, as well as the Steam Controller.
- **Home brings it back.** The Home button can reopen Switcher OS from any supported controller, not only the Steam Controller.
- **No hardware-specific drivers.** Switcher OS no longer offers a graphics driver. If your PC is missing a driver, it can open the page for Snappy Driver Installer Origin, and you choose what to install.

**Not tested yet**
- Only the Steam Controller has worked with Switcher OS so far, and that was before 1.1. PlayStation, Switch Pro and other controllers have never been tried.
- We haven't confirmed a complete install with Setup, and the kit hasn't been started or used with a real Windows image.

**Tried it?** [Tell us what works and what doesn't](https://github.com/Lymphocytes/switcher-os/issues/new?template=test-report.yml). You need a GitHub account, and reports are public.

## Controllers

Every controller can act as an Xbox controller, a PlayStation controller, or a keyboard and mouse.

| Controller | Open the menu | Switch modes | Extras |
|---|---|---|---|
| Steam Controller (2026) | Home | ••• | Gyro, trackpads, back buttons, connect sound |
| Xbox (1.1.1 fix untested) | Guide | View + Menu | Rumble |
| DualShock 4, DualSense, DualSense Edge (untested) | PS | Touchpad click | Gyro, rumble, touchpad; paddles on the Edge |
| Switch Pro (untested) | Home | Capture | Gyro |
| Other controllers (untested) | 13th button, or View + Menu | From the menu | None |

Switcher OS hides your controller from Steam so that games don't see it twice. Hiding is less reliable with Xbox controllers. If a game sees two controllers, unplug yours and plug it back in. To use only a Steam Controller, turn off **Controller settings > App > Other controllers**.

## Drivers

Setup installs two small drivers that the controller modes need, ViGEmBus and HidHide. It installs no hardware drivers. If something on your PC isn't working, Switcher OS Extras can open [Snappy Driver Installer Origin](https://www.glenn.delahoy.com/snappy-driver-installer-origin/), a separate free program.

## What you need

- **For Setup:** Windows 11 Home or Pro on a 64-bit Intel or AMD PC, and an administrator account. It installs to `C:\SwitcherOS`.
- **For the kit:** your own Windows 11 IoT Enterprise LTSC 2024 image and licence, a USB stick of 16 GB or more, and a keyboard until Windows is installed.

## Help

**I want the normal desktop back.** Choose **Switch to Windows desktop** in the Power menu.

**Switcher OS won't start, or the screen is blank.** Press Ctrl+Alt+Del, open Task Manager, choose Run new task and type `explorer`. If you installed from the kit, the desktop opens by itself after 45 seconds.

**I want to uninstall it.** If you used Setup, go to Settings > Apps > Switcher OS. ViGEmBus and HidHide stay, and you can remove them from the same list. If you used the kit, run `C:\SwitcherOS\setup\Disable-SwitcherShell.ps1` as administrator and sign out.

**Setup stopped or something is missing.** Restart once, because a driver may need it. Then look in `C:\SwitcherOS\setup.log`, which lists every step.

**My controller does nothing.** Unplug it and plug it back in. If it isn't a Steam Controller, check that **Controller settings > App > Other controllers** is on, then restart the switcher. If you're on 1.1 with an Xbox controller, install 1.1.1. If that doesn't help, turn off **Controller settings > App > Cut Steam off from the controller**, then unplug the controller and plug it back in. Games may see two controllers while that's off.

<a name="controller-report"></a>**It still does nothing. How do I make a controller report?** You need 1.1.1.

1. Connect the controller, then press Win+R on a keyboard.
2. Type `C:\SwitcherOS\SC2Switcher\SC2Switcher.exe --controller-report` and press Enter.
3. Approve the permission prompt, then press a button on the controller within 3 seconds.
4. Attach `SwitcherOS-controller-report.txt` from your desktop to [a report](https://github.com/Lymphocytes/switcher-os/issues/new?template=test-report.yml). It lists your controllers, driver status and recent controller log lines, with serial numbers cut out. Reports are public, so read it first.

**A game sees two controllers.** Unplug yours and plug it back in.

**A game ignores my controller.** Switch to Xbox mode, or to Keyboard & mouse if the game has no controller support.

**The menu doesn't show over my game.** Set the game to borderless or windowed full screen.

**A Windows permission prompt ignores the controller.** Windows blocks controllers there on purpose. Press Alt+Y on a keyboard to allow it.

**Still stuck?** [Send a report](https://github.com/Lymphocytes/switcher-os/issues/new?template=test-report.yml). Reports are public, so leave out anything private.

## Included software

ViGEmBus (its makers retired it in 2023; this is the last release), HidHide, Magpie and the Breeze cursor. Licences and source links are in `THIRD-PARTY-NOTICES.txt` inside the kit.

Switcher OS is a personal project. It isn't made or endorsed by Microsoft, Valve, Sony or Nintendo.

Screens and videos are made from Switcher OS's own preview images, with a sample player name. Game names and art belong to their owners.
