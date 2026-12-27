# Switcher OS for Windows

| Folder | What's in it |
|---|---|
| `SC2Switcher/` | the switcher: Home, the Home button menu, controllers and their modes, settings, themes |
| `SwitcherBrowser/` | the web browser made for a controller (WebView2) |
| `SwitcherSignal/` | a small helper: passes shortcuts to the switcher, and stands in for the Windows desktop at sign-in in game mode |
| `Setup/` | `SwitcherOS-Setup.exe`. `Setup/pe/` is the installer that runs from a USB install drive |
| `kit/` | what setup puts on the PC besides the programs: the uninstaller, the cursor scripts, licences |
| `ShakeCursor/` | builds the helper that makes the pointer grow when you shake the mouse |
| `Tests/` | checks of the rules that can be tested without Windows |
| `EngineTests/` | runs the real controller engine against a pretend Windows and controllers: modes, stuck keys, menus |

Written in C# with .NET 8 and Windows Forms. The install drive's program is C.

## Build it

You need Microsoft's [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). On Linux, take Microsoft's own packages: the ones from Ubuntu can't build Windows programs.

```
dotnet run --project Tests          # the checks
dotnet run --project EngineTests    # the controller checks
dotnet build SC2Switcher            # one program
./build.sh programs                 # all programs, in dist/kit/SC2Switcher
./build.sh                          # SwitcherOS-Setup.exe, in dist/
```

The whole setup also needs `curl`, `zip`, `unzip` and mingw-w64, and downloads about 40 MB of drivers and cursors from their makers. `build.sh` lists the settings.

To run the switcher by itself you need [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) and [HidHide](https://github.com/nefarius/HidHide/releases). It asks for administrator rights, because it hides the real controller from games.

## How your build differs from the release

- **Problem reports** are saved on the PC but not sent, because the source doesn't have the address they go to. Set your own with `REPORT_MAILBOX`.
- **Controller fixes** that arrive for a report are only accepted with this project's signature. The key in `SignedFix.cs` is the public half, which can check signatures but not make them.
- **Updates:** a build installed in `C:\SwitcherOS` updates itself to newer releases from this repository. If you pass on your own version, change `Repo` in `SC2Switcher/Updater.cs`, `Setup/Online.cs` and Link to Switch's `Releases` files.

## Try it without a controller

Build with `-p:TestHook=true` and make the folder `Documents\SwitcherOS\sim`. Lines in a file called `cmd.txt` there are played as controller input. `SC2Switcher/Simulator.cs` lists the commands.
