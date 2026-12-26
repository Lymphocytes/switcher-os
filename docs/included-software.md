# Included software

Our own code, for Windows, Linux and Link to Switch, is under [GPL-3.0-or-later](../LICENSE), and [its source is here](../README.md#source-code). Each part below keeps its own licence. Windows isn't included.

## Link to Switch

| Software | Licence | Source |
|---|---|---|
| Nefarius.ViGEm.Client 1.21.256 | MIT | https://github.com/nefarius/ViGEm.NET |
| QRCoder 1.6.0 | MIT | https://github.com/codebude/QRCoder |
| Bouncy Castle for C# 2.6.2 | MIT | https://github.com/bcgit/bc-csharp |
| .NET 8 libraries | MIT | https://github.com/dotnet/runtime |
| AndroidX, Jetpack Compose and CameraX | Apache-2.0 | https://github.com/androidx/androidx |
| ZXing core 3.5.4 | Apache-2.0 | https://github.com/zxing/zxing |
| Kotlin, kotlinx.coroutines, kotlinx.serialization | Apache-2.0 | https://github.com/JetBrains/kotlin |
| Guava (ListenableFuture), JSpecify | Apache-2.0 | https://github.com/google/guava |

The fonts are the same as in the Windows version. The licence texts are in `NOTICES.txt`, in the Link to Switch folder.

## Windows version

| Software | Licence | Source |
|---|---|---|
| ViGEmBus 1.22.0 (retired by its makers; this is the last release) | BSD-3-Clause | https://github.com/nefarius/ViGEmBus |
| HidHide 1.5.230 | MIT | https://github.com/nefarius/HidHide |
| BreezeX Black cursor 2.0.1 | GPL-3.0 | https://github.com/ful1e5/BreezeX_Cursor |
| .NET 8 | MIT | https://github.com/dotnet/runtime |
| WebView2 loader | WebView2 SDK licence | https://www.nuget.org/packages/Microsoft.Web.WebView2 |
| Fonts: Inter, Noto Sans, Figtree, BIZ UDPGothic | SIL OFL 1.1 | Texts in `Fonts\LICENSES.txt` |
| Fonts: Selawik, and Phosphor Icons | MIT | Texts in `Fonts\LICENSES.txt` |

## Linux version

The USB image is put together from packages by [CachyOS](https://cachyos.org) and [Arch Linux](https://archlinux.org), plus our own two. The packages are unchanged, except that manuals, developer files and firmware for routers and servers are left out. Their licence texts are on the image in `/usr/share/licenses`. The licences below are the ones each package states for itself; "its own licence" means its text is only there.

A few to know about:

- **Steam** belongs to Valve and comes under the Steam Subscriber Agreement. The image only carries its small installer. Steam downloads the rest itself.
- **Firmware and processor updates** (the linux-firmware, amd-ucode and intel-ucode packages) are closed files from the hardware makers, who allow passing them on unchanged.
- **Microsoft extras** (Visual C++, .NET, DirectX parts) and the Proton for games with anti-cheat aren't on the image. They're downloaded from their makers when someone picks them.

### In our own packages

| Software | Licence | Source |
|---|---|---|
| Switcher OS for Linux and its BC-250 program | GPL-3.0-or-later | The source archive next to the image |
| cyan-skillfish-governor-smu, core unlock, memory set-up, fan driver and start-up tables for the BC-250 | Each its own, texts next to the files | `bc250/up/` in our source |
| Fonts: Inter, Noto Sans, Figtree, BIZ UDPGothic, Selawik | SIL OFL 1.1 | Texts in `fonts/LICENSES.txt` |
| Phosphor Icons | MIT | Texts in `fonts/LICENSES.txt` |

### Packages from CachyOS and Arch Linux

| Software | Version | Licence | Project | Package source |
|---|---|---|---|---|
| abseil-cpp | 20260817.0-2 | Apache-2.0 | https://abseil.io | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/abseil-cpp) |
| acl | 2.4.0-1 | LGPL-2.1-or-later AND GPL-2.0-or-later | https://savannah.nongnu.org/projects/acl | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/acl) |
| adwaita-fonts | 51.0-2 | OFL-1.1 | https://gitlab.gnome.org/GNOME/adwaita-fonts | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/adwaita-fonts) |
| adwaita-cursors, adwaita-icon-theme | 51.0-1 | CC-BY-SA-3.0 OR LGPL-3.0-only | https://gitlab.gnome.org/GNOME/adwaita-icon-theme | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/adwaita-icon-theme) |
| adwaita-icon-theme-legacy | 46.2-4 | CC-BY-SA-3.0 OR LGPL-3.0-only | https://gitlab.gnome.org/GNOME/adwaita-icon-theme-legacy | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/adwaita-icon-theme-legacy) |
| alsa-lib | 1.2.16.1-1 | LGPL-2.1-or-later | https://www.alsa-project.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/alsa-lib) |
| alsa-plugins | 1:1.2.12-6 | GPL-2.0-or-later, LGPL-2.1-or-later | https://www.alsa-project.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/alsa-plugins) |
| alsa-topology-conf | 1.2.5.1-4 | BSD | https://alsa-project.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/alsa-topology-conf) |
| alsa-ucm-conf | 1.2.16.1-1 | BSD-3-Clause | https://alsa-project.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/alsa-ucm-conf) |
| alsa-utils | 1.2.16-1 | GPL-2.0-or-later | https://www.alsa-project.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/alsa-utils) |
| ananicy-cpp | 1.2.0-1 | GPL-3.0-or-later | https://gitlab.com/ananicy-cpp/ananicy-cpp | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/ananicy-cpp) |
| aom | 3.15.3-1 | BSD-3-Clause | https://aomedia.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/aom) |
| arch-install-scripts | 32-1 | GPL-2.0-only | https://gitlab.archlinux.org/archlinux/arch-install-scripts | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/arch-install-scripts) |
| archlinux-keyring | 1:20261204-1 | GPL-3.0-or-later | https://gitlab.archlinux.org/archlinux/archlinux-keyring/ | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| at-spi2-core | 2.62.2-1 | LGPL-2.1-or-later | https://gitlab.gnome.org/GNOME/at-spi2-core | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/at-spi2-core) |
| attr | 2.6.0-1 | LGPL-2.1-or-later AND GPL-2.0-or-later | https://savannah.nongnu.org/projects/attr | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/attr) |
| audit | 4.2.2-1 | GPL-2.0-or-later, LGPL-2.0-or-later | https://github.com/linux-audit/audit-userspace | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/audit) |
| avahi | 1:0.9rc5-2 | LGPL-2.1-or-later | https://github.com/avahi/avahi | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/avahi) |
| base | 3-4 | GPL | https://www.archlinux.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/base) |
| bash | 5.3.20-1 | GPL-3.0-or-later | https://www.gnu.org/software/bash/bash.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/bash) |
| binutils | 2.47-4 | GPL-2.0-or-later, GPL-3.0-or-later, LGPL-2.0-or-later, LGPL-3.0-or-later, GFDL-1.3, FSFAP | https://www.gnu.org/software/binutils/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/binutils) |
| bluez, bluez-libs, bluez-utils | 5.88-1 | GPL-2.0-only, LGPL-2.1-only | http://www.bluez.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/bluez) |
| brotli | 1.2.1-1 | MIT | https://github.com/google/brotli | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/brotli) |
| btrfs-progs | 7.3-1 | GPL-2.0-only | https://btrfs.readthedocs.io | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/btrfs-progs) |
| bubblewrap | 0.13.1-1 | LGPL-2.1-or-later | https://github.com/containers/bubblewrap | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/bubblewrap) |
| bzip2 | 1.0.8-6 | BSD | https://sourceware.org/bzip2/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/bzip2) |
| ca-certificates, ca-certificates-utils | 20240618-1 | GPL-2.0-or-later | https://src.fedoraproject.org/rpms/ca-certificates | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/ca-certificates) |
| cabextract | 1.12-1 | GPL-2.0-or-later | https://www.cabextract.org.uk/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/cabextract) |
| cachyos-ananicy-rules | 1:1.1.50-1 | GPL-3.0-or-later | https://github.com/CachyOS/ananicy-rules | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| cachyos-keyring | 20240331-1 | GPL-3.0-or-later | https://cachyos.org | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| cachyos-mirrorlist | 27-1 | GPL-3.0-or-later | https://github.com/CachyOS/CachyOS-PKGBUILDS | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| cachyos-settings | 1:1.4.9-1 | GPL-1.0-only | https://github.com/CachyOS/CachyOS-Settings | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| cage | 0.3.1-1 | MIT | https://www.hjdskes.nl/projects/cage/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/cage) |
| cairo | 1.18.6-1 | LGPL-2.1-only OR MPL-1.1 | https://cairographics.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/cairo) |
| cjson | 1.7.19-1 | MIT | https://github.com/DaveGamble/cJSON | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/cjson) |
| libcolord | 1.4.8-2 | GPL-2.0-or-later | https://www.freedesktop.org/software/colord/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/colord) |
| coreutils | 9.12-3 | GPL-3.0-or-later, GFDL-1.3-or-later | https://www.gnu.org/software/coreutils/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/coreutils) |
| cryptsetup | 2.8.9-1 | GPL-2.0-or-later | https://gitlab.com/cryptsetup/cryptsetup/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/cryptsetup) |
| libcups | 2:2.4.21-1 | Apache-2.0 WITH LLVM-exception AND BSD-3-Clause AND Zlib AND BSD-2-Clause | https://openprinting.github.io/cups/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/cups) |
| curl | 8.24.0-1 | curl | https://curl.se/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/curl) |
| dav1d | 1.5.5-1 | BSD-2-Clause | https://code.videolan.org/videolan/dav1d | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/dav1d) |
| db5.3 | 5.3.28-7 | Sleepycat | https://www.oracle.com/technology/software/products/berkeley-db/index.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/db5.3) |
| dbus | 1.16.6-1 | AFL-2.1 OR GPL-2.0-or-later | https://www.freedesktop.org/wiki/Software/dbus/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/dbus) |
| dbus-broker, dbus-broker-units, dbus-units | 37-3 | Apache-2.0, CC0-1.0 | https://github.com/bus1/dbus-broker/wiki | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/dbus-broker) |
| dbus-glib | 0.116-1 | AFL-2.1 OR GPL-2.0-or-later | https://www.freedesktop.org/wiki/Software/dbus/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/dbus-glib) |
| dconf | 51.0-1 | LGPL-2.1-or-later | https://gitlab.gnome.org/GNOME/dconf | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/dconf) |
| default-cursors | 3-1 | CC0-1.0 | https://archlinux.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/default-cursors) |
| desktop-file-utils | 0.29-1 | GPL-2.0-or-later | https://www.freedesktop.org/wiki/Software/desktop-file-utils | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/desktop-file-utils) |
| diffutils | 3.12-2 | GPL-3.0-or-later | https://www.gnu.org/software/diffutils | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/diffutils) |
| dosfstools | 4.2-5 | GPL-3.0-or-later | https://github.com/dosfstools/dosfstools | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/dosfstools) |
| duktape | 2.7.0-7 | MIT | https://duktape.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/duktape) |
| e2fsprogs | 1.47.4-1 | GPL, LGPL, MIT | http://e2fsprogs.sourceforge.net | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/e2fsprogs) |
| efibootmgr | 18-4 | GPL-2.0-or-later | https://github.com/rhboot/efibootmgr | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/efibootmgr) |
| efivar | 39-2 | LGPL-2.1-or-later | https://github.com/rhboot/efivar | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/efivar) |
| libelf | 0.197-1 | GPL-2.0-or-later OR LGPL-3.0-or-later | https://sourceware.org/elfutils/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/elfutils) |
| exfatprogs | 1.4.5-1 | GPL-2.0-or-later | https://github.com/exfatprogs/exfatprogs | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/exfatprogs) |
| expat | 2.11.0-1 | MIT | https://libexpat.github.io/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/expat) |
| ffmpeg | 2:9.1-4 | GPL-3.0-only | https://ffmpeg.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/ffmpeg) |
| fftw | 3.3.11-1 | GPL-2.0-or-later | http://www.fftw.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/fftw) |
| file | 5.48-1 | BSD-2-Clause-Darwin | https://www.darwinsys.com/file/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/file) |
| filesystem | 2025.10.12-1 | 0BSD | https://archlinux.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/filesystem) |
| findutils | 4.11.0-1 | GPL-3.0-or-later | https://www.gnu.org/software/findutils/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/findutils) |
| flac | 1.5.0-2 | BSD-3-Clause, GPL-2.0-or-later | https://xiph.org/flac/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/flac) |
| fmt | 12.2.1-1 | MIT | https://fmt.dev | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/fmt) |
| fontconfig | 2:2.18.4-1 | HPND AND Unicode-DFS-2016 | https://www.freedesktop.org/wiki/Software/fontconfig/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/fontconfig) |
| freeglut | 3.8.0-1 | X11 | https://freeglut.sourceforge.net/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/freeglut) |
| freetype2 | 2.15.0-1 | FTL OR GPL-2.0-or-later | https://www.freetype.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/freetype2) |
| fribidi | 1.0.18-1 | LGPL-2.1-or-later | https://github.com/fribidi/fribidi | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/fribidi) |
| fuse2 | 2.9.9-6 | GPL-2.0-only, LGPL-2.1-only | https://github.com/libfuse/libfuse | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/fuse2) |
| fuse-common, fuse3 | 3.18.3-1 | GPL-2.0-only, LGPL-2.1-only | https://github.com/libfuse/libfuse | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/fuse3) |
| gamescope | 3.17.4-2 | BSD-2-Clause, BSD-3-Clause, Reshade | https://github.com/ValveSoftware/gamescope | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| gawk | 5.4.2-1 | GPL-3.0-or-later | https://www.gnu.org/software/gawk/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gawk) |
| gcc (6 packages) | 16.2.1+r23+gd564253eb6c8-1 | GPL-3.0-or-later WITH GCC-exception-3.1, GFDL-1.3-or-later | https://gcc.gnu.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gcc) |
| gdbm | 1.26-2 | GPL-3.0-or-later | https://www.gnu.org/software/gdbm/gdbm.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gdbm) |
| gdk-pixbuf2 | 2.44.8-1 | LGPL-2.0-or-later | https://gitlab.gnome.org/GNOME/gdk-pixbuf | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gdk-pixbuf2) |
| gettext | 1.0-2 | GFDL-1.2-only, GPL-2.0-only, GPL-2.0-or-later, LGPL-2.0-only | https://www.gnu.org/software/gettext/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gettext) |
| giflib | 6.1.3-2 | MIT | https://giflib.sourceforge.net/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/giflib) |
| glew | 2.3.1-1 | glew | https://github.com/nigels-com/glew | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/glew) |
| glfw | 1:3.5.1-1 | ZLIB | https://www.glfw.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/glfw) |
| glib-networking | 1:2.90.1-1 | LGPL-2.1-or-later | https://gitlab.gnome.org/GNOME/glib-networking | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/glib-networking) |
| glib2 | 2.90.3-1 | LGPL-2.1-or-later | https://gitlab.gnome.org/GNOME/glib | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/glib2) |
| glibc, lib32-glibc | 2.44+r95+ga19add984c22-1 | GPL-2.0-or-later, LGPL-2.1-or-later | https://www.gnu.org/software/libc | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/glibc) |
| glslang | 1:1.4.370.0-1 | BSD-3-Clause | https://github.com/KhronosGroup/glslang | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/glslang) |
| glu | 9.0.3-3 | SGI-B-2.0, MIT | https://gitlab.freedesktop.org/mesa/glu | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/glu) |
| glycin | 2.2.6-2 | MPL-2.0 OR LGPL-2.1-or-later | https://gnome.pages.gitlab.gnome.org/glycin/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/glycin) |
| gmp | 6.3.0-3 | GPL-2.0-or-later, LGPL-3.0-or-later | https://gmplib.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gmp) |
| gnulib-l10n | 20241231-1 | LGPL-2.0-or-later | https://www.gnu.org/software/gnulib/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gnulib-l10n) |
| gnupg | 2.4.9-4 | BSD-2-Clause, BSD-3-Clause, BSD-4-Clause, CC0-1.0, GPL-2.0-or-later, GPL-3.0-or-later, LGPL-2.1-or-later, LGPL-3.0-or-later OR GPL-2.0-or-later, MIT, Unicode-TOU | https://www.gnupg.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gnupg) |
| gnutls | 3.8.14-1 | GPL-3.0-or-later AND LGPL-2.1-or-later | https://www.gnutls.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gnutls) |
| gperftools | 2.19.3-1 | BSD-3-Clause | https://github.com/gperftools/gperftools | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gperftools) |
| gpgme | 2.3.1-1 | GPL-2.0-or-later, LGPL-2.0-or-later, LGPL-2.1-or-later, MIT | https://www.gnupg.org/related_software/gpgme/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gpgme) |
| gpm | 1.20.7.r38.ge82d1a6-7 | GPL | https://www.nico.schottelius.org/software/gpm/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gpm) |
| gpu-screen-recorder | 6.2.4-1 | GPL-3.0-only | https://git.dec05eba.com/gpu-screen-recorder | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gpu-screen-recorder) |
| graphene | 1.10.8-2 | MIT | https://ebassi.github.io/graphene/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/graphene) |
| graphite | 1:1.3.15-1 | LGPL-2.1-or-later OR MPL-2.0 OR GPL-2.0-or-later | https://graphite.sil.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/graphite) |
| grep | 3.12-2 | GPL3 | https://www.gnu.org/software/grep/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/grep) |
| gsettings-desktop-schemas, gsettings-system-schemas | 51.0-1 | LGPL-2.1-or-later | https://gitlab.gnome.org/GNOME/gsettings-desktop-schemas | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gsettings-desktop-schemas) |
| gsm | 1.0.24-1 | its own licence | https://www.quut.com/gsm/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gsm) |
| gssdp | 1.6.6-1 | LGPL-2.1-or-later | https://wiki.gnome.org/Projects/GUPnP | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gssdp) |
| gst-plugins-bad-libs, gst-plugins-base-libs, gstreamer | 1.28.10-2 | LGPL-2.1-or-later | https://gstreamer.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gstreamer) |
| gtest | 1.18.0-1 | BSD-3-Clause | https://github.com/google/googletest | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gtest) |
| gtk3 | 1:3.24.52-2 | LGPL-2.1-or-later | https://www.gtk.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gtk3) |
| gtk-update-icon-cache, gtk4 | 1:4.24.2-1 | LGPL-2.1-or-later | https://www.gtk.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gtk4) |
| gupnp | 1:1.6.10-1 | LGPL-2.1-or-later | https://wiki.gnome.org/Projects/GUPnP | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gupnp) |
| gupnp-igd | 1.6.0-2 | LGPL-2.1-or-later | https://wiki.gnome.org/Projects/GUPnP | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gupnp-igd) |
| gzip | 1.15-1 | GPL-3.0-or-later | https://www.gnu.org/software/gzip/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/gzip) |
| harfbuzz | 15.2.0-1 | MIT | https://harfbuzz.github.io/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/harfbuzz) |
| hicolor-icon-theme | 0.18-1 | GPL-2.0-or-later | https://gitlab.freedesktop.org/xdg/default-icon-theme | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/hicolor-icon-theme) |
| hidapi | 0.15.0-1 | GPL3, BSD, its own licence | https://github.com/libusb/hidapi | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/hidapi) |
| highway | 1.4.0-1 | Apache-2.0 OR BSD-3-Clause | https://github.com/google/highway/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/highway) |
| hwdata | 0.414-1 | GPL-2.0-or-later | https://github.com/vcrhonek/hwdata | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/hwdata) |
| iana-etc | 20260617-1 | its own licence | https://www.iana.org/protocols | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/iana-etc) |
| libibus | 1.5.35-1 | LGPL-2.1-or-later | https://github.com/ibus/ibus/wiki | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/ibus) |
| icu | 78.3-1 | Unicode-3.0, BSD-2-Clause, BSD-3-Clause, NAIST-2003 | https://icu.unicode.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/icu) |
| imlib2 | 1.13.0-2 | BSD | https://sourceforge.net/projects/enlightenment/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/imlib2) |
| intel-ucode | 20261110-1 | its own licence | https://github.com/intel/Intel-Linux-Processor-Microcode-Data-Files | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/intel-ucode) |
| inxi | 3.3.41.1-2 | GPL-3.0-or-later | https://smxi.org/docs/inxi.htm | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/inxi) |
| iproute2 | 7.4.0-1 | GPL-2.0-or-later | https://git.kernel.org/pub/scm/network/iproute2/iproute2.git | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/iproute2) |
| iptables | 1:1.8.13-1 | GPL-2.0-only | https://www.netfilter.org/projects/iptables/index.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/iptables) |
| iputils | 20250605-1 | BSD-3-Clause, GPL-2.0-or-later | https://github.com/iputils/iputils | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/iputils) |
| iso-codes | 4.20.1-1 | LGPL-2.1-only | https://salsa.debian.org/iso-codes-team/iso-codes | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/iso-codes) |
| iw | 6.17-1 | GPL | https://wireless.wiki.kernel.org/en/users/documentation/iw | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/iw) |
| jack2 | 1.9.22-2 | GPL-2.0-or-later, LGPL2.1 | https://github.com/jackaudio/jack2 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/jack2) |
| jansson | 2.15.1-1 | MIT | https://www.digip.org/jansson/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/jansson) |
| jbigkit | 2.2-1 | GPL-2.0-or-later | https://www.cl.cam.ac.uk/~mgk25/jbigkit/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/jbigkit) |
| jq | 1.8.2-1 | MIT | https://jqlang.github.io/jq/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/jq) |
| json-c | 0.19-1 | MIT | https://github.com/json-c/json-c/wiki | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/json-c) |
| json-glib | 1.10.8-1 | LGPL-2.1-or-later | https://gnome.pages.gitlab.gnome.org/json-glib/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/json-glib) |
| kbd | 2.10.0-1 | GPL-2.0-or-later | http://www.kbd-project.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/kbd) |
| keyutils | 1.6.3-4 | GPL-2.0-or-later, LGPL-2.1-or-later | https://www.kernel.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/keyutils) |
| kmod | 34.4-1 | LGPL-2.1-or-later, GPL-2.0-or-later | https://git.kernel.org/pub/scm/utils/kernel/kmod/kmod.git | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/kmod) |
| krb5 | 1.22.5-1 | its own licence | https://web.mit.edu/kerberos/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/krb5) |
| l-smash | 2.14.5-4 | its own licence | https://github.com/l-smash/l-smash | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/l-smash) |
| lame | 4.0-1 | LGPL-2.0-only | http://lame.sourceforge.net/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lame) |
| blas, cblas, lapack | 3.12.1-3 | its own licence | https://www.netlib.org/lapack | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lapack) |
| lcms2 | 2.20-1 | MIT | http://www.littlecms.com/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lcms2) |
| leancrypto | 1.9.1-1 | GPL-2.0-or-later, BSDvariant, leancrypto | https://leancrypto.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/leancrypto) |
| lib32-alsa-lib | 1.2.16.1-1 | LGPL-2.1-or-later | https://www.alsa-project.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-alsa-lib) |
| lib32-alsa-plugins | 1.2.12-1 | GPL-2.0-or-later, LGPL-2.1-or-later | https://www.alsa-project.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-alsa-plugins) |
| lib32-brotli | 1.2.1-1 | MIT | https://github.com/google/brotli | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-brotli) |
| lib32-bzip2 | 1.0.8-4 | its own licence | https://sourceware.org/bzip2/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-bzip2) |
| lib32-curl | 8.24.0-1 | curl | https://curl.se/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-curl) |
| lib32-dbus | 1.16.6-1 | AFL-2.1 OR GPL-2.0-or-later | https://www.freedesktop.org/wiki/Software/dbus/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-dbus) |
| lib32-e2fsprogs | 1.47.4-1 | GPL, LGPL, MIT | http://e2fsprogs.sourceforge.net | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-e2fsprogs) |
| lib32-expat | 2.11.0-1 | MIT | https://libexpat.github.io/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-expat) |
| lib32-flac | 1.5.0-1 | BSD-3-Clause, GPL-2.0-or-later | https://xiph.org/flac/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-flac) |
| lib32-fontconfig | 2:2.18.4-1 | HPND AND Unicode-DFS-2016 | https://www.freedesktop.org/wiki/Software/fontconfig/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-fontconfig) |
| lib32-freetype2 | 2.15.0-1 | FTL OR GPL-2.0-or-later | https://www.freetype.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-freetype2) |
| lib32-glew | 2.3.1-1 | lib32-glew | https://github.com/nigels-com/glew | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-glew) |
| lib32-glib2 | 2.90.3-1 | LGPL-2.1-or-later | https://gitlab.gnome.org/GNOME/glib | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-glib2) |
| lib32-glu | 9.0.3-2 | LGPL | https://gitlab.freedesktop.org/mesa/glu | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-glu) |
| lib32-gmp | 6.3.0-2 | LGPL3, GPL | https://gmplib.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-gmp) |
| lib32-gnutls | 3.8.14-1 | GPL-3.0-or-later AND LGPL-2.1-or-later | https://gnutls.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-gnutls) |
| lib32-icu | 78.3-1 | Unicode-3.0, BSD-2-Clause, BSD-3-Clause, NAIST-2003 | https://icu.unicode.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-icu) |
| lib32-json-c | 0.19-1 | MIT | https://github.com/json-c/json-c/wiki | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-json-c) |
| lib32-keyutils | 1.6.3-4 | GPL-2.0-or-later, LGPL-2.1-or-later | https://www.kernel.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-keyutils) |
| lib32-krb5 | 1.22.5-1 | its own licence | https://web.mit.edu/kerberos/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-krb5) |
| lib32-libasyncns | 1:0.8+r3+g68cd5af-3 | LGPL | https://0pointer.net/lennart/projects/libasyncns/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libasyncns) |
| lib32-libdisplay-info | 0.4.0-3 | MIT | https://gitlab.freedesktop.org/emersion/libdisplay-info | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libdisplay-info) |
| lib32-libdrm | 2.4.134-1 | MIT | https://dri.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libdrm) |
| lib32-libelf | 0.197-1 | GPL-2.0-or-later OR LGPL-3.0-or-later | https://sourceware.org/elfutils/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libelf) |
| lib32-libffi | 3.8.3-1 | MIT | https://sourceware.org/libffi/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libffi) |
| lib32-libgcrypt | 1.12.5-1 | BSD-3-Clause, BSD-3-Clause OR GPL-2.0-only, GPL-2.0-or-later, LGPL-2.0-or-later, LGPL-2.1-or-later, X11, scancode-public-domain, OCB1 | https://www.gnupg.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libgcrypt) |
| lib32-libglvnd | 1.7.1-1 | BSD-like | https://gitlab.freedesktop.org/glvnd/libglvnd | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libglvnd) |
| lib32-libgpg-error | 1.62-1 | LGPL-2.1-or-later, BSD-3-Clause OR LGPL-2.1-or-later, FSFULLR, GPL-2.0-or-later | https://www.gnupg.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libgpg-error) |
| lib32-libice | 1.1.2-1 | its own licence | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libice) |
| lib32-libidn2 | 2.3.8-1 | GPL2, LGPL3 | https://www.gnu.org/software/libidn/#libidn2 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libidn2) |
| lib32-libldap | 2.7.2-2 | OpenLDAP | https://www.openldap.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libldap) |
| lib32-libnghttp2 | 1.72.0-1 | MIT | https://nghttp2.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libnghttp2) |
| lib32-libnghttp3 | 1.20.0-1 | MIT | https://github.com/ngtcp2/nghttp3 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libnghttp3) |
| lib32-libngtcp2 | 1.27.0-1 | MIT | https://github.com/ngtcp2/ngtcp2 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libngtcp2) |
| lib32-libnm | 1.58.1-2 | LGPL-2.1-or-later | https://networkmanager.dev/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libnm) |
| lib32-libogg | 1.3.6-1 | BSD | https://www.xiph.org/ogg/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libogg) |
| lib32-libpciaccess | 0.19.1-1 | its own licence | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libpciaccess) |
| lib32-libpng | 1.6.59-1 | libpng-2.0 | http://www.libpng.org/pub/png/libpng.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libpng) |
| lib32-libpsl | 0.21.5-1 | MIT | https://github.com/rockdaboot/libpsl | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libpsl) |
| lib32-libpulse | 17.0+r98+gb096704c0-1 | LGPL-2.1-or-later | https://www.freedesktop.org/wiki/Software/PulseAudio/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libpulse) |
| lib32-libsm | 1.2.6-1 | its own licence | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libsm) |
| lib32-libsndfile | 1.2.2-3 | LGPL-2.1-or-later | https://libsndfile.github.io/libsndfile/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libsndfile) |
| lib32-libssh2 | 1.11.1-6 | BSD-3-Clause | https://www.libssh2.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libssh2) |
| lib32-libtasn1 | 4.21.0-1 | GPL-3.0-or-later AND LGPL-2.1-or-later | https://www.gnu.org/software/libtasn1/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libtasn1) |
| lib32-libunistring | 1.5-1 | GPL-2.0-or-later, LGPL-3.0-or-later | https://www.gnu.org/software/libunistring/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libunistring) |
| lib32-libva | 2.24.1-1 | MIT | https://intel.github.io/libva/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libva) |
| lib32-libvorbis | 1.3.7-4 | BSD-3-Clause | https://www.xiph.org/vorbis/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libvorbis) |
| lib32-libx11 | 1.8.14-1 | MIT, X11 | https://gitlab.freedesktop.org/xorg/lib/libx11 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libx11) |
| lib32-libxau | 1.0.12-1 | its own licence | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxau) |
| lib32-libxcb | 1.17.0-1 | its own licence | https://xcb.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxcb) |
| lib32-libxcrypt, lib32-libxcrypt-compat | 4.5.2-1 | LGPL | https://github.com/besser82/libxcrypt/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxcrypt) |
| lib32-libxdmcp | 1.1.5-1 | its own licence | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxdmcp) |
| lib32-libxext | 1.3.7-1 | libxext | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxext) |
| lib32-libxfixes | 6.0.2-1 | its own licence | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxfixes) |
| lib32-libxi | 1.8.3-1 | its own licence | https://xorg.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxi) |
| lib32-libxinerama | 1.1.6-1 | MIT | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxinerama) |
| lib32-libxkbcommon | 1.13.3-1 | MIT | https://xkbcommon.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxkbcommon) |
| lib32-libxml2 | 2.15.4-1 | MIT | https://gitlab.gnome.org/GNOME/libxml2/-/wikis/home | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxml2) |
| lib32-libxmu | 1.3.1-1 | MIT-open-group AND SMLNJ AND X11 AND ISC | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxmu) |
| lib32-libxshmfence | 1.3.3-1 | GPL | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxshmfence) |
| lib32-libxss | 1.2.5-1 | X11 | https://gitlab.freedesktop.org/xorg/lib/libxscrnsaver | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxss) |
| lib32-libxt | 1.3.1-1 | its own licence | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxt) |
| lib32-libxxf86vm | 1.1.7-1 | its own licence | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-libxxf86vm) |
| lib32-llvm-libs | 1:23.1.7-1 | Apache-2.0 WITH LLVM-exception | https://llvm.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-llvm) |
| lib32-lm_sensors | 1:3.6.2-2 | GPL-2.0-only OR LGPL-2.1-only | http://www.lm-sensors.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-lm_sensors) |
| lib32-mangohud | 0.8.4-1 | MIT | https://github.com/flightlessmango/MangoHud | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-mangohud) |
| lib32-mesa, lib32-vulkan-intel, lib32-vulkan-mesa-implicit-layers, lib32-vulkan-radeon | 3:26.3.1-1 | MIT AND BSD-3-Clause AND SGI-B-2.0 | https://www.mesa3d.org/ | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| lib32-ncurses | 6.6-2 | MIT-open-group | https://invisible-island.net/ncurses/ncurses.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-ncurses) |
| lib32-nettle | 4.0-2 | LGPL-3.0-or-later OR GPL-2.0-or-later | https://www.lysator.liu.se/~nisse/nettle/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-nettle) |
| lib32-nspr | 4.41-1 | MPL-2.0 | https://developer.mozilla.org/en-US/docs/Mozilla/Projects/NSPR | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-nspr) |
| lib32-nss | 3.135-1 | MPL-2.0 | https://firefox-source-docs.mozilla.org/security/nss/index.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-nss) |
| lib32-openssl | 1:4.1.1-1 | Apache-2.0 | https://www.openssl.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-openssl) |
| lib32-opus | 1.6.1-1 | BSD-3-Clause | https://www.opus-codec.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-opus) |
| lib32-p11-kit | 0.26.6-1 | BSD-3-Clause | https://p11-glue.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-p11-kit) |
| lib32-pcre2 | 10.50-1 | BSD-2-Clause, BSD-3-Clause WITH PCRE2-exception | https://github.com/PCRE2Project/pcre2 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-pcre2) |
| lib32-libpipewire, lib32-pipewire | 1:1.6.12-1 | MIT | https://pipewire.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-pipewire) |
| lib32-spirv-tools | 1:1.4.370.0-1 | Apache-2.0 | https://www.khronos.org/spirv/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-spirv-tools) |
| lib32-sqlite | 3.55.0-1 | Sqlite | https://www.sqlite.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-sqlite) |
| lib32-systemd | 263-1 | LGPL-2.1-or-later | https://www.github.com/systemd/systemd | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-systemd) |
| lib32-util-linux | 2.42.4-1 | BSD-2-Clause, BSD-3-Clause, BSD-4-Clause-UC, GPL-2.0-only, GPL-2.0-or-later, GPL-3.0-or-later, ISC, LGPL-2.1-or-later, PublicDomain | https://github.com/util-linux/util-linux | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-util-linux) |
| lib32-vulkan-icd-loader | 1.4.370.0-1 | Apache-2.0 | https://www.vulkan.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-vulkan-icd-loader) |
| lib32-wayland | 1.26.0-1 | MIT | https://wayland.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-wayland) |
| lib32-xcb-util-keysyms | 0.4.1-2 | its own licence | https://xcb.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-xcb-util-keysyms) |
| lib32-xz | 5.8.5-1 | GPL-2.0-or-later AND 0BSD AND Public-Domain AND LGPL-2.1-or-later | https://tukaani.org/xz/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-xz) |
| lib32-zlib | 1.4-1 | Zlib | https://www.zlib.net/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-zlib) |
| lib32-zstd | 1.6.0-1 | BSD-3-Clause, GPL-2.0-only | https://facebook.github.io/zstd/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lib32-zstd) |
| libadwaita | 1:1.10.0-1 | LGPL-2.1-or-later | https://gnome.pages.gitlab.gnome.org/libadwaita/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libadwaita) |
| libarchive | 3.8.12-2 | BSD-2-Clause, BSD-4-Clause-UC, Apache-2.0 OR CC0-1.0 OR OpenSSL | https://libarchive.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libarchive) |
| libass | 0.17.5-1 | BSD | https://github.com/libass/libass/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libass) |
| libassuan | 3.0.0-1 | FSFULLR, GPL-2.0-or-later, LGPL-2.1-or-later | https://www.gnupg.org/related_software/libassuan/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libassuan) |
| libasyncns | 1:0.8+r3+g68cd5af-3 | LGPL | https://0pointer.net/lennart/projects/libasyncns/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libasyncns) |
| libatasmart | 0.19-8 | LGPL-2.1-or-later | https://0pointer.de/blog/projects/being-smart.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libatasmart) |
| libavc1394 | 0.5.4-7 | GPL-2.0-or-later AND LGPL-2.1-or-later | https://sourceforge.net/projects/libavc1394/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libavc1394) |
| libavif | 1.4.2-1 | libavif | https://github.com/AOMediaCodec/libavif | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libavif) |
| libblockdev (9 packages) | 3.6.0-1 | LGPL-2.1-or-later | https://github.com/storaged-project/libblockdev | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libblockdev) |
| libbluray | 1.5.1-1 | LGPL-2.1-only | https://www.videolan.org/developers/libbluray.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libbluray) |
| libbpf | 1.8.0-1 | LGPL-2.1-only OR BSD-2-Clause | https://github.com/libbpf/libbpf | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libbpf) |
| libbs2b | 3.1.0-11 | MIT | http://bs2b.sourceforge.net | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libbs2b) |
| libbsd | 0.12.2-2 | its own licence | https://libbsd.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libbsd) |
| libbytesize | 2.12-3 | LGPL-2.1-or-later | https://github.com/storaged-project/libbytesize | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libbytesize) |
| libcaca | 0.99.beta20-7 | WTFPL | http://caca.zoy.org/wiki/libcaca | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libcaca) |
| libcanberra | 1:0.30+r2+gc0620e4-6 | LGPL-2.1-or-later | https://0pointer.net/lennart/projects/libcanberra/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libcanberra) |
| libcap | 2.78-1 | BSD-3-Clause OR GPL-2.0-only | https://sites.google.com/site/fullycapable/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libcap) |
| libcap-ng | 1.0-1 | GPL-2.0-or-later, LGPL-2.1-or-later | https://people.redhat.com/sgrubb/libcap-ng/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libcap-ng) |
| libcdio | 2.4.0-1 | GPL-3.0-or-later | https://www.gnu.org/software/libcdio/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libcdio) |
| libcdio-paranoia | 10.2+2.0.2-3 | GPL-3.0-or-later | https://www.gnu.org/software/libcdio/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libcdio-paranoia) |
| libcloudproviders | 0.4.2-1 | LGPL-3.0-or-later | https://gitlab.gnome.org/GNOME/libcloudproviders | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libcloudproviders) |
| libdaemon | 0.14-6 | LGPL | http://0pointer.de/lennart/projects/libdaemon/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libdaemon) |
| libdatrie | 0.2.14-1 | LGPL-2.1-or-later | https://linux.thai.net/projects/datrie | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libdatrie) |
| libdecor | 0.2.5-1 | MIT | https://gitlab.freedesktop.org/libdecor/libdecor | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libdecor) |
| libdeflate | 1.26-1 | MIT | https://github.com/ebiggers/libdeflate | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libdeflate) |
| libdisplay-info | 0.4.0-1 | MIT | https://gitlab.freedesktop.org/emersion/libdisplay-info | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libdisplay-info) |
| libdovi | 3.4.0-1 | MIT | https://github.com/quietvoid/dovi_tool/tree/main/dolby_vision | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libdovi) |
| libdrm | 2.4.134-1 | MIT | https://dri.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libdrm) |
| libdvdnav | 7.0.0-1 | GPL-2.0-or-later | https://www.videolan.org/developers/libdvdnav.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libdvdnav) |
| libdvdread | 7.1.1-1 | GPL-2.0-or-later | https://www.videolan.org/developers/libdvdnav.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libdvdread) |
| libebur128 | 1.2.6-2 | MIT | https://github.com/jiixyj/libebur128 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libebur128) |
| libedit | 20260512_3.1-1 | BSD-3-Clause | https://thrysoee.dk/editline/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libedit) |
| libei | 1.6.0-2 | MIT | https://libinput.pages.freedesktop.org/libei/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libei) |
| libepoxy | 1.5.10-3 | MIT | https://github.com/anholt/libepoxy | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libepoxy) |
| libevdev | 1.14.0-1 | MIT | https://www.freedesktop.org/wiki/Software/libevdev/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libevdev) |
| libevent | 2.1.13-3 | BSD-3-Clause-Modification | https://libevent.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libevent) |
| libfdk-aac | 3.0.0-1 | Fraunhofer | https://sourceforge.net/projects/opencore-amr/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libfdk-aac) |
| libffi | 3.8.3-1 | MIT | https://sourceware.org/libffi/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libffi) |
| libfontenc | 1.1.10-1 | MIT | https://gitlab.freedesktop.org/xorg/lib/libfontenc | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libfontenc) |
| libfreeaptx | 0.2.2-1 | LGPL-2.1-or-later | https://github.com/regularhunter/libfreeaptx | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libfreeaptx) |
| libgcrypt | 1.12.5-1 | BSD-3-Clause, BSD-3-Clause OR GPL-2.0-only, GPL-2.0-or-later, LGPL-2.0-or-later, LGPL-2.1-or-later, X11, scancode-public-domain, OCB1 | https://www.gnupg.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libgcrypt) |
| libglvnd | 1.7.1-1 | BSD-like | https://gitlab.freedesktop.org/glvnd/libglvnd | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libglvnd) |
| libgpg-error | 1.62-1 | LGPL-2.1-or-later, BSD-3-Clause OR LGPL-2.1-or-later, FSFULLR, GPL-2.0-or-later | https://www.gnupg.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libgpg-error) |
| libgudev | 238-4 | LGPL-2.1-or-later | https://gitlab.gnome.org/GNOME/libgudev | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libgudev) |
| libice | 1.1.2-1 | MIT-open-group | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libice) |
| libidn2 | 2.3.8-1 | GPL2, LGPL3 | https://www.gnu.org/software/libidn/#libidn2 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libidn2) |
| libiec61883 | 1.2.0-9 | LGPL | https://www.kernel.org/pub/linux/libs/ieee1394/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libiec61883) |
| libimagequant | 4.4.1-2 | GPL-3.0-or-later, ISC, BSD-2-Clause | https://pngquant.org/lib/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libimagequant) |
| libimobiledevice | 1.4.0-3 | LGPL-2.1-or-later | https://libimobiledevice.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libimobiledevice) |
| libimobiledevice-glue | 1.3.2-1 | LGPL-2.1-or-later | https://libimobiledevice.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libimobiledevice-glue) |
| libinput | 1.33.1-1 | MIT | https://wayland.freedesktop.org/libinput/doc/latest/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libinput) |
| libjpeg-turbo | 3.2.2-1 | BSD-3-Clause, IJG | https://libjpeg-turbo.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libjpeg-turbo) |
| libjxl | 0.13.0-1 | BSD-3-Clause | https://jpeg.org/jpegxl/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libjxl) |
| libksba | 1.8.1-1 | GPL-2.0-only, GPL-3.0-only, LGPL-3.0-only | https://www.gnupg.org/related_software/libksba/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libksba) |
| liblc3 | 1.1.3-2 | Apache-2.0 | https://github.com/google/liblc3 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/liblc3) |
| libldac | 2.0.2.6-1 | Apache-2.0 | https://github.com/EHfive/ldacBT | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libldac) |
| libliftoff | 0.5.0-1 | MIT | https://gitlab.freedesktop.org/emersion/libliftoff | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libliftoff) |
| libmakepkg-dropins | 20-2 | GPL-2.0-or-later | https://gitlab.archlinux.org/pacman/libmakepkg-dropins | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libmakepkg-dropins) |
| libmd | 1.3.0-1 | BSD-3-Clause AND BSD-2-Clause AND ISC AND Beerware AND CC-PDM-1.0 | https://www.hadrons.org/software/libmd/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libmd) |
| libmicrohttpd | 1.0.11-1 | LGPL-2.1-or-later | https://www.gnu.org/software/libmicrohttpd/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libmicrohttpd) |
| libmnl | 1.0.5-2 | LGPL2.1 | https://www.netfilter.org/projects/libmnl/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libmnl) |
| libmodplug | 0.8.9.2-1 | PublicDomain | https://github.com/Konstanty/libmodplug | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libmodplug) |
| libmysofa | 1.3.5-1 | BSD-3-Clause | https://github.com/hoene/libmysofa/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libmysofa) |
| libndp | 1.9-1 | LGPL-2.1-or-later | http://libndp.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libndp) |
| libnetfilter_conntrack | 1.1.1-1 | GPL-2.0-or-later | https://www.netfilter.org/projects/libnetfilter_conntrack/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libnetfilter_conntrack) |
| libnewt | 0.52.25-2 | GPL-2.0-only | https://pagure.io/newt | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libnewt) |
| libnfnetlink | 1.0.2-2 | GPL | https://www.netfilter.org/projects/libnfnetlink/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libnfnetlink) |
| libnftnl | 1.3.2-1 | GPL-2.0-or-later | https://netfilter.org/projects/libnftnl/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libnftnl) |
| libnghttp2 | 1.72.0-1 | MIT | https://nghttp2.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libnghttp2) |
| libnghttp3 | 1.20.0-1 | MIT | https://github.com/ngtcp2/nghttp3 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libnghttp3) |
| libngtcp2 | 1.27.0-1 | MIT | https://github.com/ngtcp2/ngtcp2 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libngtcp2) |
| libnice | 0.1.24-1 | MPL-1.1 OR LGPL-2.1-only | https://libnice.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libnice) |
| libnl | 3.12.0-2 | LGPL-2.1-only | https://github.com/thom311/libnl/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libnl) |
| libnsl | 2.0.1-2 | LGPL-2.1-only | https://github.com/thkukuk/libnsl | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libnsl) |
| libnvme | 1.17-1 | LGPL-2.1-only | https://github.com/linux-nvme/libnvme | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libnvme) |
| libogg | 1.3.6-1 | BSD | https://www.xiph.org/ogg/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libogg) |
| libopenmpt | 0.8.11-1 | BSD-3-Clause | https://lib.openmpt.org/libopenmpt/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libopenmpt) |
| libpcap | 1.11.1-1 | BSD-3-Clause | https://www.tcpdump.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libpcap) |
| libpciaccess | 0.19.1-1 | libpciaccess | https://gitlab.freedesktop.org/xorg/lib/libpciaccess | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libpciaccess) |
| libpgm | 5.3.128-4 | LGPL-2.1-or-later | https://github.com/steve-o/openpgm | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libpgm) |
| libplacebo | 7.387.0-2 | LGPL-2.1-or-later | https://github.com/haasn/libplacebo | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libplacebo) |
| libplist | 2.7.0-3 | LGPL-2.1-or-later | https://libimobiledevice.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libplist) |
| libpng | 1.6.59-1 | libpng-2.0 | http://www.libpng.org/pub/png/libpng.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libpng) |
| libproxy | 0.5.12-2 | LGPL-2.1-or-later | https://libproxy.github.io/libproxy/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libproxy) |
| libpsl | 0.21.5-2 | MIT | https://github.com/rockdaboot/libpsl | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libpsl) |
| libraqm | 0.11.0-1 | MIT | https://github.com/HOST-Oman/libraqm/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libraqm) |
| libraw1394 | 2.1.2-4 | LGPL-2.1-only | https://ieee1394.wiki.kernel.org/index.php/Main_Page | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libraw1394) |
| librist | 0.2.21-1 | BSD-2-Clause | https://code.videolan.org/rist/librist/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/librist) |
| librsvg | 2:2.63.5-1 | LGPL-2.1-or-later | https://gitlab.gnome.org/GNOME/librsvg | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/librsvg) |
| libsamplerate | 0.2.2-3 | BSD | https://libsndfile.github.io/libsamplerate/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libsamplerate) |
| libsasl | 2.1.28-6 | BSD-3-Clause-Attribution | https://www.cyrusimap.org/sasl/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libsasl) |
| libseccomp | 2.6.2-1 | LGPL-2.1-only | https://github.com/seccomp/libseccomp | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libseccomp) |
| libsecret | 0.21.8.2-1 | LGPL-2.1-or-later | https://gnome.pages.gitlab.gnome.org/libsecret/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libsecret) |
| libsixel | 1.10.5-1 | MIT | https://github.com/libsixel/libsixel | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libsixel) |
| libsm | 1.2.6-1 | MIT, MIT-open-group | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libsm) |
| libsndfile | 1.2.2-4 | LGPL-2.1-or-later | https://libsndfile.github.io/libsndfile/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libsndfile) |
| libsodium | 1.0.22-1 | ISC | https://github.com/jedisct1/libsodium | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libsodium) |
| libsoup3 | 3.8.2-1 | LGPL-2.0-or-later | https://libsoup.gnome.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libsoup3) |
| libsoxr | 0.1.3-5 | LGPL-2.1-only, soxr | https://sourceforge.net/p/soxr/wiki/Home/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libsoxr) |
| libssh | 0.12.2-2 | LGPL-2.1-or-later | https://www.libssh.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libssh) |
| libssh2 | 1.11.1-8 | BSD-3-Clause | https://www.libssh2.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libssh2) |
| libtasn1 | 4.21.0-1 | GPL-3.0-or-later, LGPL-2.1-or-later, GFDL-1.3-or-later | https://www.gnu.org/software/libtasn1/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libtasn1) |
| libtatsu | 1.0.5-1 | LGPL-2.1-or-later | https://libimobiledevice.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libtatsu) |
| libteam | 1.32-3 | LGPL-2.1-or-later | https://libteam.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libteam) |
| libthai | 0.1.30-1 | LGPL-2.1-or-later | https://linux.thai.net/projects/libthai | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libthai) |
| libtheora | 1.2.0-1 | BSD-3-Clause | https://www.theora.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libtheora) |
| libtiff | 4.7.2-2 | libtiff | http://www.simplesystems.org/libtiff/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libtiff) |
| libtirpc | 1.3.8-1 | SISSL, BSD-3-Clause | http://git.linux-nfs.org/?p=steved/libtirpc.git;a=summary | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libtirpc) |
| libtool | 2.6.2-5 | LGPL-2.0-or-later WITH Libtool-exception | https://www.gnu.org/software/libtool | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libtool) |
| libunibreak | 7.0-1 | zlib/libpng | https://github.com/adah1972/libunibreak/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libunibreak) |
| libunistring | 1.5-1 | GPL-2.0-or-later, LGPL-3.0-or-later | https://www.gnu.org/software/libunistring/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libunistring) |
| libunwind | 1.8.3-1 | MIT | https://www.nongnu.org/libunwind/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libunwind) |
| liburing | 2.15-1 | GPL-2.0-only WITH Linux-syscall-note OR MIT, LGPL-2.0-or-later, MIT | https://github.com/axboe/liburing | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/liburing) |
| libusb | 1.0.30-1 | LGPL-2.1-or-later | https://libusb.info/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libusb) |
| libusbmuxd | 2.1.1-2 | GPL-2.0-or-later AND LGPL-2.1-or-later | https://libimobiledevice.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libusbmuxd) |
| libva | 2.24.1-1 | MIT | https://intel.github.io/libva/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libva) |
| libvdpau | 1.5-4 | MIT | https://www.freedesktop.org/wiki/Software/VDPAU/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libvdpau) |
| libverto | 0.3.2-6 | MIT | https://github.com/latchset/libverto | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libverto) |
| libvorbis | 1.3.7-4 | BSD-3-Clause | https://www.xiph.org/vorbis/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libvorbis) |
| libvpl | 2.18.0-1 | MIT | https://intel.github.io/libvpl/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libvpl) |
| libvpx | 1.17.0-1 | BSD | https://www.webmproject.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libvpx) |
| libwacom | 2.20.1-1 | MIT | https://github.com/linuxwacom/libwacom/wiki | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libwacom) |
| libwebp | 1.6.0-2 | BSD-3-Clause | https://developers.google.com/speed/webp/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libwebp) |
| libx11 | 1.8.14-1 | MIT AND X11 | https://gitlab.freedesktop.org/xorg/lib/libx11 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libx11) |
| libxau | 1.0.12-1 | MIT-open-group | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxau) |
| libxcb | 1.17.0-1 | X11 | https://gitlab.freedesktop.org/xorg/lib/libxcb | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxcb) |
| libxcomposite | 0.4.7-1 | MIT, HPND-sell-variant | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxcomposite) |
| libxcrypt, libxcrypt-compat | 4.5.2-1 | LGPL | https://github.com/besser82/libxcrypt/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxcrypt) |
| libxcursor | 1.2.3-1 | HPND-sell-variant | https://gitlab.freedesktop.org/xorg/lib/libxcursor | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxcursor) |
| libxcvt | 0.1.3-1 | MIT, HPND-sell-variant | https://gitlab.freedesktop.org/xorg/lib/libxcvt | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxcvt) |
| libxdamage | 1.1.7-1 | HPND-sell-variant | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxdamage) |
| libxdmcp | 1.1.5-2 | MIT-open-group | https://gitlab.freedesktop.org/xorg/lib/libxdmcp | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxdmcp) |
| libxext | 1.3.7-1 | libxext | https://gitlab.freedesktop.org/xorg/lib/libxext | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxext) |
| libxfixes | 6.0.2-1 | MIT, HPND-sell-variant | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxfixes) |
| libxfont2 | 2.0.10-1 | BSD-2-Clause, BSD-4-Clause-UC, HPND-sell-variant, MIT-open-group, SMLNJ, X11 | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxfont2) |
| libxft | 2.3.9-1 | HPND-sell-variant | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxft) |
| libxi | 1.8.4-1 | MIT-open-group, SMLNJ, MIT | https://xorg.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxi) |
| libxinerama | 1.1.6-1 | MIT, MIT-open-group, X11 | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxinerama) |
| libxkbcommon, libxkbcommon-x11 | 1.13.3-1 | MIT | https://xkbcommon.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxkbcommon) |
| libxkbfile | 1.2.0-1 | libxkbfile | https://gitlab.freedesktop.org/xorg/lib/libxkbfile | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxkbfile) |
| libxml2 | 2.15.4-1 | MIT | https://gitlab.gnome.org/GNOME/libxml2/-/wikis/home | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxml2) |
| libxmu | 1.3.1-1 | MIT-open-group AND SMLNJ AND X11 AND ISC | https://gitlab.freedesktop.org/xorg/lib/libxmu | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxmu) |
| libxpresent | 1.0.2-1 | MIT | https://gitlab.freedesktop.org/xorg/lib/libxpresent | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxpresent) |
| libxrandr | 1.5.5-1 | HPND-sell-variant | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxrandr) |
| libxrender | 0.9.13-1 | HPND-sell-variant | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxrender) |
| libxres | 1.2.3-1 | X11 | https://xorg.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxres) |
| libxshmfence | 1.3.3-1 | HPND-sell-variant | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxshmfence) |
| libxss | 1.2.5-1 | X11 | https://gitlab.freedesktop.org/xorg/lib/libxscrnsaver | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxss) |
| libxt | 1.3.1-1 | MIT, HPND-sell-variant, SMLNJ, MIT-open-group, X11 | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxt) |
| libxtst | 1.2.6-1 | MIT-open-group, HPND-sell-variant, X11, HPND-doc, HPND-doc-sell | https://gitlab.freedesktop.org/xorg/lib/libxtst | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxtst) |
| libxv | 1.0.13-1 | SMLNJ, HPND-sell-variant | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxv) |
| libxxf86vm | 1.1.7-1 | X11-distribute-modifications-variant | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libxxf86vm) |
| libyuv | r2921+644251f25-1 | its own licence | https://chromium.googlesource.com/libyuv/libyuv/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/libyuv) |
| licenses | 20240728-1 | its own licence | https://www.archlinux.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/licenses) |
| lilv | 0.28.0-1 | 0BSD OR ISC, ISC | https://gitlab.com/lv2/lilv | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lilv) |
| linux-api-headers | 1:6.18-1 | GPL-2.0-only | https://www.gnu.org/software/libc | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| linux-cachyos | 7.3.9-1 | GPL-2.0-only | https://github.com/CachyOS/linux-cachyos | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| linux-firmware (12 packages) | 1:20261124-1 | amd-ucode, WHENCE, amdgpu, MIT, GPL-2.0-only, atheros, broadcom, cirrus, Apache-2.0, intel, mediatek, radeon, realtek, GPL-2.0-or-later, ti | https://gitlab.com/kernel-firmware/linux-firmware | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| llvm-libs | 23.1.7-4 | Apache-2.0 WITH LLVM-exception | https://llvm.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/llvm) |
| lm_sensors | 1:3.6.2-1 | GPL-2.0-only OR LGPL-2.1-only | https://hwmon.wiki.kernel.org/lm_sensors | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lm_sensors) |
| lmdb | 0.9.35-1 | OpenLDAP | https://symas.com/lmdb | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lmdb) |
| lsb-release | 2.0.r55.a25a4fc-1 | GPL-2.0-or-later | https://refspecs.linuxfoundation.org/lsb.shtml | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lsb-release) |
| lsof | 4.99.7-1 | its own licence | https://github.com/lsof-org/lsof | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lsof) |
| lua | 5.5.1-1 | MIT | https://www.lua.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lua) |
| luajit | 2.1.1795877850+b82d612-1 | MIT | https://luajit.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/luajit) |
| lv2 | 1.18.10-2 | ISC | https://lv2plug.in/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lv2) |
| device-mapper | 2.03.44-1 | GPL-2.0-only, LGPL-2.1-only | http://sourceware.org/dm/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lvm2) |
| lz4 | 1:1.11.1-1 | GPL-2.0-or-later | https://lz4.github.io/lz4/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lz4) |
| lzo | 2.10-5 | GPL | https://www.oberhumer.com/opensource/lzo | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/lzo) |
| mangohud | 0.8.4-1 | MIT | https://github.com/flightlessmango/MangoHud | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mangohud) |
| mbedtls3 | 3.6.8-1 | Apache-2.0 | https://tls.mbed.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mbedtls3) |
| mdadm | 4.6-2 | GPL-2.0-or-later | https://git.kernel.org/pub/scm/utils/mdadm | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mdadm) |
| mesa, vulkan-intel, vulkan-mesa-implicit-layers, vulkan-radeon | 3:26.3.2-3 | MIT AND BSD-3-Clause AND SGI-B-2.0 | https://www.mesa3d.org/ | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| ministream | 0.99.1-1 | LGPL-2.1-only | https://gitlab.gnome.org/GNOME/ministream | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/ministream) |
| mkinitcpio | 42.2-1 | GPL-2.0-only | https://gitlab.archlinux.org/archlinux/mkinitcpio/mkinitcpio | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mkinitcpio) |
| mkinitcpio-archiso | 73-1 | GPL-3.0-or-later | https://gitlab.archlinux.org/archlinux/mkinitcpio/mkinitcpio-archiso | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mkinitcpio-archiso) |
| mkinitcpio-busybox | 1.36.1-1 | GPL | https://www.busybox.net/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mkinitcpio-busybox) |
| mobile-broadband-provider-info | 20261111-1 | CC-PDDC | https://gitlab.gnome.org/GNOME/mobile-broadband-provider-info | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mobile-broadband-provider-info) |
| libmm-glib | 1.24.2-2 | LGPL-2.1-or-later | https://www.freedesktop.org/wiki/Software/ModemManager/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/modemmanager) |
| mpdecimal | 4.0.1-3 | BSD-2-Clause | https://www.bytereef.org/mpdecimal/index.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mpdecimal) |
| mpfr | 4.2.2-1 | GPL-3.0-or-later, LGPL-3.0-or-later | https://www.mpfr.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mpfr) |
| mpg123 | 1.34.1-1 | LGPL-2.1-only | https://mpg123.de/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mpg123) |
| mpv | 1:0.42.0-4 | GPL-2.0-or-later AND LGPL-2.1-or-later | https://mpv.io/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mpv) |
| mtdev | 1.1.7-1 | MIT | https://bitmath.org/code/mtdev/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mtdev) |
| mujs | 1.3.11-1 | ISC | https://mujs.com/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/mujs) |
| ncurses | 6.6-2 | MIT-open-group | https://invisible-island.net/ncurses/ncurses.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/ncurses) |
| nettle | 4.0-1 | LGPL-3.0-or-later OR GPL-2.0-or-later | https://www.lysator.liu.se/~nisse/nettle | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/nettle) |
| libnm, networkmanager | 1.58.1-3 | LGPL-2.1-or-later, GPL-2.0-or-later | https://networkmanager.dev/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/networkmanager) |
| nftables | 1:1.1.7-3 | GPL-2.0-only | https://netfilter.org/projects/nftables/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/nftables) |
| npth | 1.8-1 | LGPL-2.1-or-later | https://www.gnupg.org/software/npth/index.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/npth) |
| nspr | 4.41-1 | MPL-2.0 | https://developer.mozilla.org/en-US/docs/Mozilla/Projects/NSPR | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/nspr) |
| ca-certificates-mozilla, nss | 3.135-1 | MPL-2.0 | https://firefox-source-docs.mozilla.org/security/nss/index.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/nss) |
| libntfs-3g, ntfs-3g | 2026.11.30-1 | GPL-2.0-or-later | https://www.tuxera.com/community/open-source-ntfs-3g/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/ntfs-3g) |
| ntsync-autoload | 1-1 | 0BSD | https://www.archlinux.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/ntsync-autoload) |
| numactl | 2.0.19-1 | GPL-2.0-only, LGPL-2.1-only | https://github.com/numactl/numactl | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/numactl) |
| ocl-icd | 2.3.5-1 | BSD-2-Clause | https://github.com/OCL-dev/ocl-icd | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/ocl-icd) |
| oniguruma | 6.9.10-3 | BSD-2-Clause | https://github.com/kkos/oniguruma | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/oniguruma) |
| openal | 1.25.2-2 | LGPL-2.0-or-later | https://github.com/kcat/openal-soft | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/openal) |
| opencore-amr | 0.1.6-2 | Apache | https://sourceforge.net/projects/opencore-amr/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/opencore-amr) |
| openjpeg2 | 2.5.4-1 | BSD-2-Clause, MIT | https://github.com/uclouvain/openjpeg | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/openjpeg2) |
| libldap | 2.7.2-3 | OLDAP-2.8 | https://www.openldap.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/openldap) |
| openssl | 4.1.1-1 | Apache-2.0 | https://www.openssl.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/openssl) |
| openssl-3 | 3.5.10-1 | Apache-2.0 | https://www.openssl.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/openssl-3) |
| opus | 1.6.1-1 | BSD-3-Clause | https://www.opus-codec.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/opus) |
| orc | 0.4.44-1 | BSD-3-Clause | https://gstreamer.freedesktop.org/modules/orc.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/orc) |
| libp11-kit, p11-kit | 0.26.6-1 | BSD-3-Clause | https://p11-glue.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/p11-kit) |
| pacman | 7.1.0.r9.g54d9411-6 | GPL-2.0-or-later | https://www.archlinux.org/pacman/ | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| pacman-mirrorlist | 20260610-1 | GPL-2.0-or-later | https://www.archlinux.org/mirrorlist/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/pacman-mirrorlist) |
| pam | 1.7.4-1 | GPL-2.0-only | http://linux-pam.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/pam) |
| pambase | 20260616-1 | GPL-3.0-or-later | https://www.archlinux.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/pambase) |
| pango | 1:1.59.0-1 | LGPL-2.0-or-later | https://www.pango.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/pango) |
| parted | 3.8-1 | GPL-3.0-or-later | https://www.gnu.org/software/parted/parted.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/parted) |
| pciutils | 3.15.0-1 | GPL-2.0-only | https://mj.ucw.cz/sw/pciutils/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/pciutils) |
| pcre | 8.45-5 | BSD | https://www.pcre.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/pcre) |
| pcre2 | 10.50-1 | BSD-2-Clause, BSD-3-Clause WITH PCRE2-exception | https://github.com/PCRE2Project/pcre2 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/pcre2) |
| pcsclite | 2.5.5-1 | BSD-3-Clause, GPL-3.0-or-later, BSD-2-Clause, 0BSD | https://pcsclite.apdu.fr/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/pcsclite) |
| perl | 5.44.0-1 | Artistic-1.0-Perl, GPL-1.0-or-later | https://www.perl.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/perl) |
| pinentry | 1.3.3-1 | GPL | https://gnupg.org/related_software/pinentry/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/pinentry) |
| pipewire (6 packages) | 1:1.6.12-1 | LGPL-2.1-or-later, MIT | https://pipewire.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/pipewire) |
| pixman | 0.46.4-1 | MIT | https://gitlab.freedesktop.org/pixman/pixman | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/pixman) |
| playerctl | 2.4.1-5 | LGPL-3.0-only | https://github.com/altdesktop/playerctl | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/playerctl) |
| polkit | 128-2 | LGPL-2.0-or-later | https://github.com/polkit-org/polkit | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/polkit) |
| popt | 1.19-2 | its own licence | https://github.com/rpm-software-management/popt | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/popt) |
| portaudio | 1:19.7.0-4 | MIT | https://github.com/portaudio/portaudio/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/portaudio) |
| power-profiles-daemon | 0.30-4 | GPL-3.0-only | https://gitlab.freedesktop.org/upower/power-profiles-daemon | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| procps-ng | 4.0.8-1 | GPL, LGPL | https://gitlab.com/procps-ng/procps | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/procps-ng) |
| proton-cachyos-native | 1:11.0.20261204-1 | its own licence | https://github.com/CachyOS/proton-cachyos | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| psmisc | 23.7-2 | GPL | https://gitlab.com/psmisc/psmisc | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/psmisc) |
| libpulse | 17.0+r134+g77d25a1e6-2 | LGPL-2.1-or-later | https://www.freedesktop.org/wiki/Software/PulseAudio/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/pulseaudio) |
| python | 3.14.10-3 | PSF-2.0 | https://www.python.org/ | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| python-cbor2 | 6.3.0-1 | MIT | https://github.com/agronholm/cbor2 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-cbor2) |
| python-contourpy | 1.4.0-1 | BSD-3-Clause | https://github.com/contourpy/contourpy | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-contourpy) |
| python-cycler | 0.12.1-4 | BSD | https://github.com/matplotlib/cycler | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-cycler) |
| python-dateutil | 4.0.0-1 | BSD-3-Clause, Apache-2.0 | https://github.com/dateutil/dateutil | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-dateutil) |
| python-fonttools | 4.69.1-1 | MIT | https://github.com/fonttools/fonttools | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-fonttools) |
| python-kiwisolver | 1.5.1-1 | BSD-3-Clause | https://github.com/nucleic/kiwi | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-kiwisolver) |
| python-matplotlib | 3.11.2-1 | PSF-2.0, MIT, CC0-1.0, OFL-1.1, Bitstream-Vera, Public-Domain | https://matplotlib.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-matplotlib) |
| python-numpy | 2.5.5-1 | its own licence | https://www.numpy.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-numpy) |
| python-packaging | 26.4-1 | Apache-2.0 OR BSD-2-Clause | https://github.com/pypa/packaging | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-packaging) |
| python-pillow | 13.0.0-1 | MIT-CMU | https://pillow.readthedocs.io | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-pillow) |
| python-pyparsing | 3.3.4-1 | MIT | https://github.com/pyparsing/pyparsing/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-pyparsing) |
| python-pyzstd | 0.20.1-1 | BSD-3-Clause | https://pypi.org/project/pyzstd | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-pyzstd) |
| python-six | 1.17.0-3 | MIT | https://pypi.python.org/pypi/six/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-six) |
| python-urllib3 | 2.8.0-1 | MIT | https://github.com/urllib3/urllib3 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-urllib3) |
| python-xlib | 0.33-7 | LGPL-2.1-or-later | https://github.com/python-xlib/python-xlib | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-xlib) |
| python-xxhash | 4.1.0-1 | BSD-2-Clause | https://github.com/ifduyue/python-xxhash | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/python-xxhash) |
| qhull | 2020.2-6 | qhull | http://www.qhull.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/qhull) |
| rav1e | 0.8.1-3 | BSD-2-Clause | https://github.com/xiph/rav1e/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/rav1e) |
| readline | 8.3.6-1 | GPL-3.0-or-later | https://tiswww.case.edu/php/chet/readline/rltop.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/readline) |
| rsync | 3.5.2-3 | GPL-3.0-or-later | https://rsync.samba.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/rsync) |
| rtkit | 0.14-2 | GPL-3.0-or-later AND MIT | https://gitlab.freedesktop.org/pipewire/rtkit | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/rtkit) |
| rubberband | 4.0.0-2 | GPL-2.0-or-later | https://www.breakfastquay.com/rubberband/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/rubberband) |
| sbc | 2.2-1 | GPL-2.0-or-later, LGPL-2.1-or-later | https://git.kernel.org/pub/scm/bluetooth/sbc.git | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sbc) |
| sdl2-compat | 2.32.76-1 | Zlib | https://github.com/libsdl-org/sdl2-compat | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sdl2-compat) |
| sdl3 | 3.4.22-1 | Zlib | https://www.libsdl.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sdl3) |
| sdl3_image | 3.4.10-1 | Zlib | https://github.com/libsdl-org/SDL_image | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sdl3_image) |
| sdl3_ttf | 3.2.2-3 | Zlib | https://github.com/libsdl-org/SDL_ttf | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sdl3_ttf) |
| seatd | 0.9.3-1 | MIT | https://sr.ht/~kennylevinsen/seatd/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/seatd) |
| sed | 4.10-2 | GPL-3.0-or-later | https://www.gnu.org/software/sed/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sed) |
| serd | 0.32.10-1 | 0BSD OR ISC, BSD-3-Clause, ISC | https://drobilla.net/software/serd.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/serd) |
| shaderc | 2026.5-1 | Apache-2.0 | https://github.com/google/shaderc | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/shaderc) |
| shadow | 4.20.5.arch1-1 | 0BSD, BSD-3-Clause | https://github.com/shadow-maint/shadow | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/shadow) |
| shared-mime-info | 2.5.1-2 | GPL-2.0-or-later | https://www.freedesktop.org/wiki/Specifications/shared-mime-info-spec/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/shared-mime-info) |
| slang | 2.3.3-4 | GPL-2.0-or-later | https://www.jedsoft.org/slang/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/slang) |
| snappy | 1.3.1-1 | BSD-3-Clause | https://github.com/google/snappy | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/snappy) |
| sndio | 1.11.0-1 | ISC | https://sndio.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sndio) |
| libstemmer | 3.2.1-1 | BSD-3-Clause | https://snowballstem.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/snowball) |
| sof-firmware | 2026.09.2-1 | BSD-3-Clause AND ISC | https://www.sofproject.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sof-bin) |
| sord | 0.16.22-1 | ISC | https://drobilla.net/software/sord.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sord) |
| sound-theme-freedesktop | 0.8-6 | GPL-2.0-only, GPL-2.0-or-later, LGPL-2.0-or-later, CC-BY-SA-3.0, CC-BY-3.0, CC-BY-4.0 | https://freedesktop.org/wiki/Specifications/sound-theme-spec | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sound-theme-freedesktop) |
| spandsp | 3.1.2-1 | LGPL-2.1-only | https://github.com/freeswitch/spandsp | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/spandsp) |
| spdlog | 1.17.0-2 | MIT | https://github.com/gabime/spdlog | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/spdlog) |
| speex | 1.2.1-3 | BSD-3-Clause | https://www.speex.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/speex) |
| speexdsp | 1.2.1-3 | BSD-3-Clause | https://www.speex.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/speexdsp) |
| spirv-tools | 1:1.4.370.0-1 | Apache-2.0 | https://www.khronos.org/spirv/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/spirv-tools) |
| sqlite | 3.55.0-1 | Sqlite | https://www.sqlite.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sqlite) |
| squashfs-tools | 4.7.5-1 | GPL-2.0-or-later | https://github.com/plougher/squashfs-tools | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/squashfs-tools) |
| sratom | 0.6.22-1 | ISC | https://drobilla.net/software/sratom.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sratom) |
| srt | 1.5.7-3 | MPL-2.0 | https://www.srtalliance.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/srt) |
| steam, steam-devices | 1.0.0.87-3 | steam-subscriber-agreement, MIT | https://steampowered.com/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/steam) |
| sudo | 1.9.17.p2-7 | its own licence | https://www.sudo.ws/sudo/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sudo) |
| svt-av1 | 4.3.0-1 | BSD-3-Clause, AOMPL-1.0 | https://gitlab.com/AOMediaCodec/SVT-AV1 | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/svt-av1) |
| libsysprof-capture | 51.0-1 | BSD-2-Clause-Patent | https://apps.gnome.org/Sysprof/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/sysprof) |
| systemd, systemd-libs, systemd-sysvcompat | 263-1 | LGPL-2.1-or-later, CC0-1.0, GPL-2.0-or-later, MIT-0, GPL-2.0-or-later WITH Linux-syscall-note | https://www.github.com/systemd/systemd | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/systemd) |
| tar | 1.35-5 | GPL-3.0-or-later | https://www.gnu.org/software/tar/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/tar) |
| tdb | 1.4.16-1 | GPL-3.0-or-later | https://tdb.samba.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/tdb) |
| tinysparql | 3.12.0-1 | GPL-2.0-or-later | https://tinysparql.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/tinysparql) |
| tpm2-tss | 4.2.2s-2 | BSD-2-Clause | https://github.com/tpm2-software/tpm2-tss | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/tpm2-tss) |
| ttf-dejavu | 2.37+18+g9b5d1b2f-8 | its own licence | https://dejavu-fonts.github.io | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/ttf-dejavu) |
| ttf-liberation | 2.1.5-2 | OFL | https://github.com/liberationfonts/liberation-fonts | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/ttf-liberation) |
| tzdata | 2026f-1 | tz | https://www.iana.org/time-zones | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/tzdata) |
| uchardet | 0.0.8-4 | MPL-1.1 | https://www.freedesktop.org/wiki/Software/uchardet | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/uchardet) |
| udisks2 | 2.12.1-1 | GPL-2.0-or-later, LGPL-2.0-or-later | https://www.freedesktop.org/wiki/Software/udisks/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/udisks2) |
| umu-launcher | 1.4.4-2 | GPL-3.0-only | https://github.com/Open-Wine-Components/umu-launcher | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| unzip | 6.0-23 | its own licence | http://infozip.sourceforge.net/UnZip.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/unzip) |
| upower | 1.91.6-1 | GPL-2.0-or-later | https://upower.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/upower) |
| usbutils | 020-1 | GPL-2.0-only, GPL-2.0-or-later, GPL-3.0-only, LGPL-2.1-or-later, MIT | https://git.kernel.org/pub/scm/linux/kernel/git/gregkh/usbutils.git/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/usbutils) |
| util-linux, util-linux-libs | 2.42.4-1 | BSD-2-Clause, BSD-3-Clause, BSD-4-Clause-UC, GPL-2.0-only, GPL-2.0-or-later, GPL-3.0-or-later, ISC, LGPL-2.1-or-later, PublicDomain | https://github.com/util-linux/util-linux | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/util-linux) |
| v4l-utils | 1.32.0-2 | LGPL | https://linuxtv.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/v4l-utils) |
| vapoursynth | 81-1 | LGPL-2.1-or-later, OFL-1.1 | http://www.vapoursynth.com/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/vapoursynth) |
| vid.stab | 1.1.2-1 | GPL-2.0-or-later | http://public.hronopik.de/vid.stab | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/vid.stab) |
| vmaf | 3.2.1-1 | BSD-2-Clause-Patent | https://github.com/Netflix/vmaf/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/vmaf) |
| volume_key | 0.3.12-12 | GPL2 | https://pagure.io/volume_key | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/volume_key) |
| vulkan-icd-loader | 1.4.370.0-1 | Apache-2.0 | https://www.vulkan.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/vulkan-icd-loader) |
| wayland | 1.26.0-1 | MIT | https://wayland.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/wayland) |
| wayland-protocols | 1.50-1 | MIT | https://wayland.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/wayland-protocols) |
| webrtc-audio-processing-1 | 1.3-6 | BSD-3-Clause | https://freedesktop.org/software/pulseaudio/webrtc-audio-processing/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/webrtc-audio-processing-1) |
| wine-mono | 11.3.0-1 | GPL-2.0-or-later, LGPL-2.1-only, MPL-1.1 | https://gitlab.winehq.org/wine/wine/-/wikis/Wine-Mono | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/wine-mono) |
| wine-staging | 11.23-1 | LGPL-2.1-or-later | https://www.wine-staging.com | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/wine-staging) |
| winetricks | 20260125-2 | LGPL-2.1-or-later | https://wiki.winehq.org/winetricks | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/winetricks) |
| wireless-regdb | 2026.09.03-1 | its own licence | https://wireless.wiki.kernel.org/en/developers/regulatory/wireless-regdb | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/wireless-regdb) |
| libwireplumber, wireplumber | 0.5.21-1 | MIT | https://pipewire.pages.freedesktop.org/wireplumber/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/wireplumber) |
| wlroots0.20 | 0.20.3-2 | MIT | https://gitlab.freedesktop.org/wlroots/wlroots | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/wlroots0.20) |
| wpa_supplicant | 2:2.12.2-1 | BSD-3-Clause | https://w1.fi/wpa_supplicant/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/wpa_supplicant) |
| x264 | 3:0.165.r3222.b35605a-2 | GPL-2.0-only | https://www.videolan.org/developers/x264.html | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/x264) |
| x265 | 4.4-1 | GPL-2.0-or-later | https://www.x265.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/x265) |
| xcb-proto | 1.17.0-4 | X11-distribute-modifications-variant | https://xcb.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xcb-proto) |
| xcb-util-errors | 1.0.1-2 | MIT | https://cgit.freedesktop.org/xcb/util-errors/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xcb-util-errors) |
| xcb-util-keysyms | 0.4.1-5 | X11-distribute-modifications-variant | https://xcb.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xcb-util-keysyms) |
| xcb-util-renderutil | 0.3.10-2 | X11-distribute-modifications-variant, HPND-sell-variant | https://xcb.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xcb-util-renderutil) |
| xcb-util-wm | 0.4.2-2 | X11-distribute-modifications-variant | https://xcb.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xcb-util-wm) |
| xdg-desktop-portal | 1.22.2-1 | LGPL-2.1-or-later | https://flatpak.github.io/xdg-desktop-portal/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xdg-desktop-portal) |
| xdg-desktop-portal-gtk | 1.15.3-2 | LGPL-2.0-or-later | https://github.com/flatpak/xdg-desktop-portal-gtk | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xdg-desktop-portal-gtk) |
| xdg-user-dirs | 0.20-1 | GPL-2.0-or-later | https://www.freedesktop.org/wiki/Software/xdg-user-dirs | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xdg-user-dirs) |
| xdg-utils | 1.2.1-2 | MIT | https://gitlab.freedesktop.org/xdg/xdg-utils | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xdg-utils) |
| xkeyboard-config | 2.49-1 | xkeyboard-config | https://gitlab.freedesktop.org/xkeyboard-config/xkeyboard-config | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xkeyboard-config) |
| xorg-fonts-encodings | 1.1.0-2 | xorg-fonts-encodings | https://gitlab.freedesktop.org/xorg/font/encodings | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xorg-fonts-encodings) |
| xorg-server-common | 26.1.0-4 | Adobe-Display-PostScript, BSD-3-Clause, DEC-3-Clause, HPND, HPND-sell-MIT-disclaimer-xserver, HPND-sell-variant, ICU, ISC, MIT, MIT-open-group, NTP, SGI-B-2.0, SMLNJ, X11, X11-distribute-modifications-variant | https://xorg.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xorg-server) |
| xorg-setxkbmap | 1.3.5-1 | HPND | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xorg-setxkbmap) |
| xorg-xkbcomp | 1.5.0-1 | xkbcomp | https://gitlab.freedesktop.org/xorg/app/xkbcomp | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xorg-xkbcomp) |
| xorg-xprop | 1.2.8-1 | MIT-open-group | https://gitlab.freedesktop.org/xorg/app/xprop | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xorg-xprop) |
| xorg-xrandr | 1.5.4-1 | HPND-sell-variant | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xorg-xrandr) |
| xorg-xwayland | 26.1.0-1 | Adobe-Display-PostScript, BSD-3-Clause, DEC-3-Clause, HPND, HPND-sell-MIT-disclaimer-xserver, HPND-sell-variant, ICU, ISC, MIT, MIT-open-group, NTP, SGI-B-2.0, SMLNJ, X11, X11-distribute-modifications-variant | https://xorg.freedesktop.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xorg-xwayland) |
| xorgproto | 2026.1-1 | BSD-2-Clause, HPND, HPND-sell-variant, ICU, MIT, MIT-open-group, SGI-B-2.0, SMLNJ, X11, X11-distribute-modifications-variant | https://xorg.freedesktop.org/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xorgproto) |
| xvidcore | 1.3.7-4 | GPL-2.0-only | https://www.xvid.com/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xvidcore) |
| xxhash | 0.8.4-1 | GPL2, BSD | https://cyan4973.github.io/xxHash/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/xxhash) |
| xz | 5.8.5-2 | GPL, LGPL, its own licence | https://tukaani.org/xz/ | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |
| zenity | 4.2.2-1 | LGPL-2.1-or-later | https://gitlab.gnome.org/GNOME/zenity | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/zenity) |
| zeromq | 4.3.5-3 | MPL-2.0 | http://www.zeromq.org | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/zeromq) |
| zimg | 3.0.6-2 | WTFPL | https://github.com/sekrit-twc/zimg | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/zimg) |
| zix | 0.8.2-1 | 0BSD OR ISC | https://gitlab.com/drobilla/zix | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/zix) |
| zlib | 1:1.4-1 | Zlib | https://www.zlib.net/ | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/zlib) |
| zram-generator | 1.2.1-1 | MIT | https://github.com/systemd/zram-generator | [Arch](https://gitlab.archlinux.org/archlinux/packaging/packages/zram-generator) |
| zstd | 1.6.0-2 | BSD-3-Clause, GPL-2.0-only | https://facebook.github.io/zstd/ | [CachyOS](https://github.com/CachyOS/CachyOS-PKGBUILDS) |

This list is made from the finished image with `iso/software-list.py`.
