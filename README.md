# Switcher OS

A controller-first Home screen for Windows 11, built around the 2026 Steam Controller. It replaces the taskbar and Start menu with a full-screen Home for your games, apps, browser, files and settings.

**This is a preview.** Neither download has been through a complete real install yet. Back up your PC first.

## Downloads

Both files are on the [Releases page](https://github.com/Lymphocytes/switcher-os/releases).

| File | What it does |
|---|---|
| `SwitcherOS-Setup.exe` (104 MB) | Adds Switcher OS to a PC that already runs Windows 11. It keeps your files and apps, and you can remove it in Settings > Apps > Switcher OS. |
| `SwitcherOS-kit.iso` (78 MB) | A kit for a fresh Windows 11 IoT Enterprise LTSC 2024 install. It doesn't contain Windows, so you need your own Windows image and licence. **Installing erases the drive you choose.** Steps are in the README inside. |

Windows may warn you about `SwitcherOS-Setup.exe`, because it isn't code-signed. You can check that your download is the original:

```
SwitcherOS-Setup.exe  SHA-256  3ed7ab87c4e7060e2f077758b2cd2b495335215684683894edbfcc9b2348cb11
SwitcherOS-kit.iso    SHA-256  4fa3b7822603589c277340e61a8d5e50b8a1b0b0ea58295ea25e768410ab8a71
```

In PowerShell: `Get-FileHash .\SwitcherOS-Setup.exe`

## Getting back to the normal desktop

Choose **Switch to Windows desktop** in the Power menu. If Switcher OS doesn't start, press Ctrl+Alt+Del, open Task Manager, choose Run new task and type `explorer`.

## Included software

ViGEmBus (its makers retired it in 2023; this is the last release), HidHide, Magpie and the Breeze cursor. Licences and source links are in `THIRD-PARTY-NOTICES.txt` inside the kit.

Switcher OS is a personal project. It isn't made or endorsed by Microsoft, Valve or Sony.
