# Help

This is for the Windows version, unless it says Linux.

**How do I get to Home?** Open the **Game mode** shortcut on the desktop or in the Start menu, or press Ctrl+Alt+Home on a keyboard. The PC starts on the normal desktop unless you turned on "Start in game mode" in Setup, or set the PC up from the USB stick.

**I want the normal desktop back.** Choose **Switch to Windows desktop** in the Power menu. Switcher OS remembers, and starts where you left it.

**Switcher OS won't start, or the screen is blank.** Press Ctrl+Alt+Del, open Task Manager, choose Run new task and type `explorer`. If Switcher OS itself has stopped, the desktop comes back by itself, usually within half a minute.

**I want to uninstall it.** If you used Setup, go to Settings > Apps > Switcher OS. ViGEmBus and HidHide stay, and you can remove them from the same list. The kit has no uninstaller. Choose **Switch to Windows desktop** to stop using Home. If you installed from the 1.1 kit, also run `C:\SwitcherOS\setup\Disable-SwitcherShell.ps1` as administrator and sign out.

**Setup stopped or something is missing.** Restart once, because a driver may need it. Then look in `C:\SwitcherOS\setup.log`, which lists every step.

**My controller does nothing.** Unplug it and plug it back in. If it isn't a Steam Controller, check that **Controller layout > Settings > Switcher OS settings > Other controllers** is on, then restart the switcher. If you have an older version, install the [newest one](https://github.com/Lymphocytes/switcher-os/releases). You can open the menu with Ctrl+Alt+Home on a keyboard in the meantime. If that doesn't help, turn off **Controller layout > Settings > Switcher OS settings > Cut Steam off from the controller**, then unplug the controller and plug it back in. Games may see two controllers while that's off.

<a name="controller-help"></a>**It still doesn't work right.** Open **Fix controller** from the Start menu or **Controller layout > Settings > Switcher OS settings > Controller problems**. It works with a keyboard or mouse too. Try one fix at a time and press a button to see if it helped.

**None of the fixes helped.** Open **Report a problem** from **Controller layout > Settings > Switcher OS settings > Controller problems**. In the Start menu it's called **Report a controller problem**.

1. Pick what's wrong, and press a few buttons on the controller while it makes the report.
2. Choose **See everything in it** to read the whole report.
3. Choose **Send it**, or **Delete it** if you'd rather not. You can send up to three a day.

If we can make a fix, it arrives in **Fix controller**. You try it for 30 seconds, and it goes back by itself unless you keep it.

**What's in a report?** The problem, your controller's model, how it's connected, the driver status, whether controllers are hidden from Steam, the fixes you tried, what you pressed while it was being made, your Windows and Switcher OS versions, and a random number used to limit how many are sent. It never holds your Windows user name, PC name, serial numbers, Steam name, games or files.

**What happens to it?** Reports are read with help from an AI. They're deleted from our mailbox within 90 days, or sooner if you take one back from **Fix controller**. Backups can last another 7 days. Our private working notes may keep what a report said, and we keep a short record of the controller, the problem and what helped.

![The Fix controller menu, with quick fixes and fixes sent to you](help-fix-controller.jpg)

**Something's missing after an update, or the menu opens at every sign-in.** An update to 2.0.1 or older may have stopped halfway, most likely on a slow or busy PC. Download [the newest Setup](https://github.com/Lymphocytes/switcher-os/releases/download/v2.2.0/SwitcherOS-Setup.exe) and run it once. It finishes the update. Do the same if a PC with a very slow disk stays on an older version.

**How do I stop automatic updates?** Turn them off in **Controller layout > Settings > Switcher OS settings > Updates**. You can also check for an update or install one from there.

**The keyboard keeps popping up.** Turn off **Controller layout > Settings > Switcher OS settings > Keyboard > Keyboard pops up by itself**. You can still open it from the controller menu.

**A game sees two controllers.** Unplug yours and plug it back in.

**A game ignores my controller.** Switch to Xbox mode, or to Keyboard & mouse if the game has no controller support.

**Can I change what the buttons do, or which button opens the menu?** Yes, both are in **Controller layout** in the controller menu. [Controller layouts](controller-layouts.md) shows how.

**The menu doesn't show over my game.** Set the game to borderless or windowed full screen.

**A Windows permission prompt ignores the controller.** Windows blocks controllers there on purpose. Press Alt+Y on a keyboard to allow it.

**Something else is wrong.** For controllers, use **Report a problem** in the app. For anything else, [write a report on GitHub](https://github.com/Lymphocytes/switcher-os/issues/new?template=test-report.yml). Those are public, so leave out anything private.

**Some Windows parts are missing in game mode.** Game mode can close the parts of Windows that Switcher OS replaces, such as the taskbar, search and widgets. They come back when you leave game mode. To keep them open, turn it off in **Settings > Personalisation > Windows in game mode**. On a PC set up from the install drive, it's on from the start.

## Link to Switch

Link your Android phone (Android 10 or newer) to the PC. Both have to be on the same network. There's no iPhone app.

1. On the PC, open the controller menu, go to the **Phone** section and choose **Add a phone**.
2. The first time, choose **First let phones in** and say yes to Windows. A code appears.
3. Point the phone's camera at the code. The PC offers the app itself. Download it, allow the install when Android asks, and tap **Pair** on the same page.
4. Allow what you want the PC to see. Each kind has its own switch.

**Android says "Restricted setting".** Open the app's page in Android's settings, tap the three dots, choose **Allow restricted settings**, and try again.

**The phone can't find the PC.** Check that both are on the same Wi-Fi, and turn off any VPN.

**I use Phone Link.** You keep it. The Phone section has a row to switch.

**What it can't do.** Call sound stays on the phone. RCS chats only show up as notifications, while SMS and MMS can be read and answered. Android asks every time before the screen is shared.

**How does it update?** The PC side comes with Switcher OS. The phone app looks for updates once a day on Wi-Fi, and Android asks you the first time.

**Something is wrong with it.** Use **Report a problem** in the phone app. It shows the whole report, then opens a filled-in GitHub issue. Those are public, and you need a GitHub account.

## More help

**I need to print, or use an app that isn't in game mode.** Choose **Switch to Windows desktop** in the Power menu.

**The install drive doesn't list my disk.** Put the disk controller's driver, a folder with an .inf file in it, into `SwitcherOS\pe\drivers` on the stick, and start again.

**My controller doesn't work on the install pages.** Use a wired one. Bluetooth controllers don't work until Windows is installed, and Xbox controllers don't work there yet. A keyboard always works.

## Linux

**The PC won't start from the stick.** Turn Secure Boot off in the PC's BIOS, then pick the stick in the start menu, usually F12, F11 or Esc right after switching on.

**How do I get back to Windows?** If it's on another drive, choose **Restart to Windows** in the Power menu. If you installed over it, it's gone.

**How do I get a desktop?** Add it in **Settings > Apps**. It's about 1 GB. Hold Home for a second to come back to Switch Mode.

**A Windows program doesn't open.** In **Settings > Apps > Windows programs**, switch it between Proton and Wine, or add the Microsoft extras it needs.

**The clock is wrong.** It starts on UTC. Choose **Set the time zone** on Home. That doesn't change the clock of a PC that also has Windows.

**How do I update it?** There's no update for Switcher OS itself yet. Everything else gets its updates from CachyOS.
