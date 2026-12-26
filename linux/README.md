# Switcher OS for Linux

CachyOS with **Switch Mode** in place of Gaming Mode: the Switcher OS Home screen, controller menu, themes and controller modes, run by a controller from start-up to shut-down.

| Folder | What's in it |
|---|---|
| `daemon/` | `switcherd`, the controller service: reads the Steam Controller (2026) and other controllers, hides them, and shows games an Xbox pad, a DualSense, or a keyboard and mouse |
| `shell/` | everything on screen (C++, SDL3) |
| `win/` | opens Windows programs (.exe, .msi, .bat, .msix, .lnk) with Proton or Wine, makes tiles for them, installs extras |
| `bc250/` | the separate AMD BC-250 program. `up/` holds community code with its licences |
| `im/` | tells the shell when a text box is clicked, so the on-screen keyboard can open |
| `session/` | starts Switch Mode (gamescope, or `cage` when the graphics card can't), system jobs, the installer, and `hardware`, which installs the BC-250 program when `is-bc250` says yes |
| `pkg/` | the pacman package (`switcher-os`) |
| `iso/` | the USB image. `iso/build.sh <output folder>` as root on CachyOS with `archiso`; `LEVEL=3` is quicker for tests, `PKGONLY=1` makes only the packages |
| `test/` | pretend controller, pretend service and virtual PC (`BOARD=BC-250` makes it a pretend BC-250) |

The image build needs the graphics governor compiled first: `cargo build --release` in `third-party/cyan-skillfish-governor` (from github.com/filippor/cyan-skillfish-governor, branch `smu`), then point `GOVERNOR_BIN` at `cyan-skillfish-governor-smu`.

On an existing CachyOS PC: install the package, then `sudo switch-mode-setup enable <user>`. `sudo switch-mode-setup disable` puts the old login screen or Gaming Mode back.

## Status

It has only run in virtual PCs, never on a real PC, graphics card or BC-250. Installing the image erases the whole drive that is picked. The BC-250 program's speed and voltage settings are off until someone turns them on, and are at their own risk.

The image also contains packages from CachyOS and Arch Linux, unchanged. `iso/software-list.py` lists them with their licences and where their sources are.

## Licence

Copyright (C) 2026 the Switcher OS contributors. Switcher OS for Linux is free software: you can pass it on and change it under the terms of the GNU General Public License, version 3 or (at your option) any later version. It comes without any warranty. The text is in `LICENSE`.

That covers the code made for Switcher OS. Other people's work keeps its own licence:

- `fonts/`: SIL Open Font License 1.1 and MIT, see `fonts/LICENSES.txt`
- `bc250/up/`: MIT, except the fan driver in `nct6687d/`, which is GPL version 2. Each has its text next to it
- cyan-skillfish-governor (MIT), in `third-party/`, built from commit `34cea69cdf617d1ad05edc71c4c61df501a13c8e`
