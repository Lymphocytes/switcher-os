# Help

**How do I get to Home?** Open the **Game mode** shortcut on the desktop or in the Start menu, or press Ctrl+Alt+Home on a keyboard. The PC starts on the normal desktop unless you turned on "Start in game mode" in Setup, or set the PC up from the USB stick.

**I want the normal desktop back.** Choose **Switch to Windows desktop** in the Power menu. Switcher OS remembers, and starts where you left it.

**Switcher OS won't start, or the screen is blank.** Press Ctrl+Alt+Del, open Task Manager, choose Run new task and type `explorer`. If Switcher OS itself has stopped, the desktop comes back by itself, usually within half a minute.

**I want to uninstall it.** If you used Setup, go to Settings > Apps > Switcher OS. ViGEmBus and HidHide stay, and you can remove them from the same list. The kit has no uninstaller. Choose **Switch to Windows desktop** to stop using Home. If you installed from the 1.1 kit, also run `C:\SwitcherOS\setup\Disable-SwitcherShell.ps1` as administrator and sign out.

**Setup stopped or something is missing.** Restart once, because a driver may need it. Then look in `C:\SwitcherOS\setup.log`, which lists every step.

**My controller does nothing.** Unplug it and plug it back in. If it isn't a Steam Controller, check that **Controller settings > App > Other controllers** is on, then restart the switcher. If you have an older version, install 2.0. You can open the menu with Ctrl+Alt+Home on a keyboard in the meantime. If that doesn't help, turn off **Controller settings > App > Cut Steam off from the controller**, then unplug the controller and plug it back in. Games may see two controllers while that's off.

<a name="controller-help"></a>**It still doesn't work right.** Open **Fix controller** from the Start menu or **Controller settings > App > Controller problems**. It works with a keyboard or mouse too. Try one fix at a time and press a button to see if it helped.

**None of the fixes helped.** Open **Report a problem** from the same places.

1. Pick what's wrong, and press a few buttons on the controller while it makes the report.
2. Choose **See everything in it** to read the whole report.
3. Choose **Send it**, or **Delete it** if you'd rather not. You can send up to three a day.

If we can make a fix, it arrives in **Fix controller**. You try it for 30 seconds, and it goes back by itself unless you keep it.

**What's in a report?** The problem, your controller's model, how it's connected, the driver status, recent controller log lines, your controller settings, the fixes you tried, what you pressed when asked, your Windows and Switcher OS versions, and a random number used to limit how many are sent. It never holds your Windows user name, PC name, serial numbers, Steam name, games or files.

**What happens to it?** Reports are read with help from an AI. They're deleted from our mailbox within 90 days, or sooner if you take one back from **Fix controller**. Backups can last another 7 days. Our private working notes may keep what a report said, and we keep a short record of the controller, the problem and what helped.

![The Fix controller menu, with quick fixes and fixes sent to you](help-fix-controller.jpg)

**How do I stop automatic updates?** Turn them off in **Controller settings > App > Updates**. You can also check for an update or install one from there.

**The keyboard keeps popping up.** Turn off **Controller settings > App > Keyboard > Keyboard pops up by itself**. You can still open it from the controller menu.

**A game sees two controllers.** Unplug yours and plug it back in.

**A game ignores my controller.** Switch to Xbox mode, or to Keyboard & mouse if the game has no controller support.

**The menu doesn't show over my game.** Set the game to borderless or windowed full screen.

**A Windows permission prompt ignores the controller.** Windows blocks controllers there on purpose. Press Alt+Y on a keyboard to allow it.

**Something else is wrong.** For controllers, use **Report a problem** in the app. For anything else, [write a report on GitHub](https://github.com/Lymphocytes/switcher-os/issues/new?template=test-report.yml). Those are public, so leave out anything private.

**Some Windows parts are missing in game mode.** Game mode can close the parts of Windows that Switcher OS replaces, such as the taskbar, search and widgets. They come back when you leave game mode. To keep them open, turn it off in **Settings > Personalisation > Windows in game mode**. On a PC set up from the install drive, it's on from the start.

**I need to print, or use an app that isn't in game mode.** Choose **Switch to Windows desktop** in the Power menu.

**The install drive doesn't list my disk.** Put the disk controller's driver, a folder with an .inf file in it, into `SwitcherOS\pe\drivers` on the stick, and start again.

**My controller doesn't work on the install pages.** Use a wired one. Bluetooth controllers don't work until Windows is installed, and Xbox controllers don't work there yet. A keyboard always works.

