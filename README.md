# Switcher OS

### Windows, without putting the controller down

[![The start-up scene: a lever is thrown in a torch-lit stone room, the floor lights up green, and Home appears](docs/boot.gif)](https://claude.ai/artifact/Vn4pHm4ubUJ7ckoWd6rSLV)

Switcher OS adds a game mode to Windows 11. It swaps the taskbar and Start menu for a full-screen Home built for your controller, with your games, apps, browser, files and settings a few button presses away. Your PC still starts on the normal desktop, and a shortcut takes you to Home.

**[Download Setup](https://github.com/Lymphocytes/switcher-os/releases/download/v1.3/SwitcherOS-Setup.exe)** · [Which download?](#downloads) · [Controllers](#controllers) · [Help](#help) · [Report a problem](https://github.com/Lymphocytes/switcher-os/issues/new?template=test-report.yml) · [Full page with sound](https://claude.ai/artifact/Vn4pHm4ubUJ7ckoWd6rSLV)

**This is an early release.** We haven't confirmed a complete install with either download yet. Back up your PC first.

## From the couch to the game in two presses

Home sorts your games by what you played last. Press A for a game's page, then A again to play. The game's own art stays on screen until its window is ready.

![Opening a game from Home, then its page, then the loading screen](docs/play.gif)

## One controller that can be four

Press ••• on a Steam Controller, Share (or View and Menu together) on an Xbox pad, or the touchpad on a PlayStation one, then pick what your PC should see. Steam Input stays out of the way.

![The mode pop-up switching between Xbox, PlayStation, keyboard and mouse, and Steam Controller](docs/modes.gif)

- **Xbox:** works with almost every PC game that supports a controller.
- **PlayStation:** shows up as a DualShock 4, for PlayStation button prompts.
- **Keyboard & mouse:** for games with no controller support. Every game can have its own keys.
- **Steam Controller:** steps aside and hands your controller straight back to Steam.

## Press Home. Everything is in the menu.

<img align="right" width="300" src="docs/menu.gif" alt="The controller menu: main menu, quick settings, controller modes, power and media">

- **Quick settings:** Wi-Fi, Bluetooth, volume, night light, do not disturb, casting and a second screen.
- **Notifications:** open one with A, or dismiss it with X.
- **Recent apps:** at the top, to switch to what's open or close it.
- **Media:** what's playing, your own music folder, HDR, volume, speakers and microphone.
- **Devices:** Bluetooth first, then your controller, Wi-Fi and wireless receivers.
- **This app:** close it, put it side by side with another, or give it its own controller settings.

<br clear="both">

## Typing that suits a thumbstick

The keyboard pops up when you pick a text box, and moves to the top if it would cover what you're writing. Press Y on Home to search apps, settings, files and the web together.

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

Both files are on the [1.3 release page](https://github.com/Lymphocytes/switcher-os/releases/tag/v1.3). The links below download them directly.

| File | What it does |
|---|---|
| [`SwitcherOS-Setup.exe`](https://github.com/Lymphocytes/switcher-os/releases/download/v1.3/SwitcherOS-Setup.exe) (94 MB) | Adds Switcher OS to a PC that already runs Windows 11. It keeps your files and apps, and you can remove it in Settings > Apps > Switcher OS. |
| [`SwitcherOS-kit.iso`](https://github.com/Lymphocytes/switcher-os/releases/download/v1.3/SwitcherOS-kit.iso) (51 MB) | A kit for a fresh Windows 11 IoT Enterprise LTSC 2024 install. It doesn't contain Windows, so you need your own Windows image and licence. **Installing erases the drive you choose.** Steps are in the README inside. |

Windows may warn you about `SwitcherOS-Setup.exe`, because it isn't code-signed. You can check that your download is the original:

```
SwitcherOS-Setup.exe  SHA-256  0ed448ee863bad3c902b2d6e5fe8635340d81240f9ab81e528344e284394df65
SwitcherOS-kit.iso    SHA-256  25e761f8916b511b3393d76985c7fe54f3bdf5fb7b78e23c0d570fbfde1b47a3
```

In PowerShell: `Get-FileHash .\SwitcherOS-Setup.exe`

## What's new in 1.3: Have You Tried Turning It Off and On Again

- **A more colourful menu.** The controller menu has a new look, with Recent Apps on top.
- **Fix controller.** A menu of quick fixes to try one at a time, such as finding your controller again or reading Xbox controllers another way. Each one can be undone. [More in Help](#controller-help).
- **Report a problem.** Send a controller problem to us straight from the app, without a GitHub account. You see everything in the report first, and nothing goes until you choose **Send it**.
- **HDR.** Turn it on or off from the Media tab of the menu.
- **Share opens the mode switcher** on Xbox controllers that report their Share button to Windows. It's untested on a real one. With an Xbox or PlayStation controller, the menu also has a **Controller switcher** row near the top.
- **A quieter keyboard.** It no longer pops up while you're using the menu.
- **Magpie is gone.** Switcher OS no longer includes it to scale up small windows.

**Already on 1.2?** It can update itself, or you can run the 1.3 Setup over it. From 1.1 or 1.1.1, run Setup once by hand. Your settings are kept either way. Notes for older versions are on the [Releases page](https://github.com/Lymphocytes/switcher-os/releases).

**Not tested yet**
- Only the Steam Controller has worked with Switcher OS so far, and that was before 1.1. PlayStation, Switch Pro and other controllers have never been tried.
- The Share button, the Controller switcher row and the Fix controller menu haven't been tried with a real Xbox or PlayStation controller.
- An automatic update hasn't been tried from start to finish.
- We haven't confirmed a complete install with Setup, and the kit hasn't been started or used with a real Windows image.

**Tried it?** Send controller problems from **Report a problem** in the app. For everything else, [tell us what works and what doesn't](https://github.com/Lymphocytes/switcher-os/issues/new?template=test-report.yml). You need a GitHub account, and reports are public.

## Controllers

Every controller can act as an Xbox controller, a PlayStation controller, or a keyboard and mouse.

| Controller | Open the menu | Switch modes | Extras |
|---|---|---|---|
| Steam Controller (2026) | Home | ••• | Gyro, trackpads, back buttons, connect sound |
| Xbox (untested on a real one since 1.2) | Guide | Share (untested), or View + Menu | Rumble |
| DualShock 4, DualSense, DualSense Edge (untested) | PS | Touchpad click | Gyro, rumble, touchpad; paddles on the Edge |
| Switch Pro (untested) | Home | Capture | Gyro |
| Other controllers (untested) | 13th button, or View + Menu | From the menu | None |

Switcher OS hides your controller from Steam so that games don't see it twice. Hiding is less reliable with Xbox controllers. If a game sees two controllers, unplug yours and plug it back in. On an Xbox controller, Home+Y can't switch the controller off, and there's no battery reading. To use only a Steam Controller, turn off **Controller settings > App > Other controllers**.

## Drivers

Setup installs two small drivers that the controller modes need, ViGEmBus and HidHide. It installs no hardware drivers. If something on your PC isn't working, Switcher OS Extras can open [Snappy Driver Installer Origin](https://www.glenn.delahoy.com/snappy-driver-installer-origin/), a separate free program.

## What you need

- **For Setup:** Windows 11 Home or Pro on a 64-bit Intel or AMD PC, and an administrator account. It installs to `C:\SwitcherOS`.
- **For the kit:** your own Windows 11 IoT Enterprise LTSC 2024 image and licence, a USB stick of 16 GB or more, and a keyboard until Windows is installed.

## Help

**How do I get to Home?** Open the **Game mode** shortcut on the desktop or in the Start menu, or press Ctrl+Alt+Home on a keyboard.

**I want the normal desktop back.** Choose **Switch to Windows desktop** in the Power menu. Switcher OS remembers, and starts where you left it.

**Switcher OS won't start, or the screen is blank.** Press Ctrl+Alt+Del, open Task Manager, choose Run new task and type `explorer`. On a PC installed from the 1.1 kit, the desktop opens by itself after 45 seconds.

**I want to uninstall it.** If you used Setup, go to Settings > Apps > Switcher OS. ViGEmBus and HidHide stay, and you can remove them from the same list. The kit has no uninstaller. Choose **Switch to Windows desktop** to stop using Home. If you installed from the 1.1 kit, also run `C:\SwitcherOS\setup\Disable-SwitcherShell.ps1` as administrator and sign out.

**Setup stopped or something is missing.** Restart once, because a driver may need it. Then look in `C:\SwitcherOS\setup.log`, which lists every step.

**My controller does nothing.** Unplug it and plug it back in. If it isn't a Steam Controller, check that **Controller settings > App > Other controllers** is on, then restart the switcher. If you have an older version, install 1.3. You can open the menu with Ctrl+Alt+Home on a keyboard in the meantime. If that doesn't help, turn off **Controller settings > App > Cut Steam off from the controller**, then unplug the controller and plug it back in. Games may see two controllers while that's off.

<a name="controller-help"></a>**It still doesn't work right.** Open **Fix controller** from the Start menu or **Controller settings > App > Controller problems**. It works with a keyboard or mouse too. Try one fix at a time and press a button to see if it helped.

**None of the fixes helped.** Open **Report a problem** from the same places.

1. Pick what's wrong, and press a few buttons on the controller while it makes the report.
2. Choose **See everything in it** to read the whole report.
3. Choose **Send it**, or **Delete it** if you'd rather not. You can send up to three a day.

If we can make a fix, it arrives in **Fix controller**. You try it for 30 seconds, and it goes back by itself unless you keep it.

**What's in a report?** The problem, your controller's model, how it's connected, the driver status, recent controller log lines, your controller settings, the fixes you tried, what you pressed when asked, your Windows and Switcher OS versions, and a random number used to limit how many are sent. It never holds your Windows user name, PC name, serial numbers, Steam name, games or files.

**What happens to it?** Reports are read with help from an AI. They're deleted from our mailbox within 90 days, or sooner if you take one back from **Fix controller**. Backups can last another 7 days. Our private working notes may keep what a report said, and we keep a short record of the controller, the problem and what helped.

![The Fix controller menu, with quick fixes and fixes sent to you](docs/fix-controller.jpg)

**How do I stop automatic updates?** Turn them off in **Controller settings > App > Updates**. You can also check for an update or install one from there.

**The keyboard keeps popping up.** Turn off **Controller settings > App > Keyboard > Keyboard pops up by itself**. You can still open it from the controller menu.

**A game sees two controllers.** Unplug yours and plug it back in.

**A game ignores my controller.** Switch to Xbox mode, or to Keyboard & mouse if the game has no controller support.

**The menu doesn't show over my game.** Set the game to borderless or windowed full screen.

**A Windows permission prompt ignores the controller.** Windows blocks controllers there on purpose. Press Alt+Y on a keyboard to allow it.

**Something else is wrong.** For controllers, use **Report a problem** in the app. For anything else, [write a report on GitHub](https://github.com/Lymphocytes/switcher-os/issues/new?template=test-report.yml). Those are public, so leave out anything private.

## Included software

ViGEmBus (its makers retired it in 2023; this is the last release), HidHide and the Breeze cursor. Licences and source links are in `THIRD-PARTY-NOTICES.txt` inside the kit.

Switcher OS is a personal project. It isn't made or endorsed by Microsoft, Valve, Sony or Nintendo.

Screens and videos are made from Switcher OS's own preview images, with a sample player name. Game names and art belong to their owners.
